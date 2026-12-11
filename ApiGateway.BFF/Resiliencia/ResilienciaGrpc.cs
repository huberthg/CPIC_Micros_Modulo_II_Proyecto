using System.Net;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace ApiGateway.BFF.Resiliencia;

// R5 · Resiliencia de las llamadas gRPC: reintentos con backoff exponencial, circuit breaker y timeout por intento.
// Este archivo está repetido en cada servicio que es cliente gRPC porque cada imagen se construye solo con su carpeta.
public class OpcionesResiliencia
{
    public double TimeoutPorIntentoSegundos { get; set; } = 2;
    public int Reintentos { get; set; } = 2;
    public double EsperaBaseSegundos { get; set; } = 0.5;

    // El circuito se abre si, dentro de la ventana, hubo al menos MinimoDeLlamadas y falló esa fracción.
    public int MinimoDeLlamadas { get; set; } = 3;
    public double FraccionDeFallos { get; set; } = 0.5;
    public double VentanaSegundos { get; set; } = 10;
    public double SegundosAbierto { get; set; } = 15;
}

public static class ResilienciaGrpc
{
    private const string Seccion = "Resiliencia";

    // metodosRepetibles: los que se pueden repetir aunque el servidor ya haya recibido la solicitud
    // (lecturas y operaciones idempotentes). Los demás solo se repiten si no se llegó a conectar.
    public static IHttpClientBuilder AgregarResiliencia(
        this IHttpClientBuilder cliente, IConfiguration config, params string[] metodosRepetibles)
    {
        var opciones = new OpcionesResiliencia();
        config.GetSection(Seccion).Bind(opciones);
        config.GetSection($"{Seccion}:{cliente.Name}").Bind(opciones);   // ajuste propio de un cliente

        // Con su manejador por defecto, el cliente gRPC abre la conexión por su cuenta y, si el servicio está
        // apagado, falla antes de llegar a estas políticas. Con HttpClientHandler el fallo pasa por ellas.
        cliente.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler());
        cliente.Services.TryAddSingleton<EventosResiliencia>();   // lo que muestra GET /metricas/resiliencia

        // El primero que se agrega queda por fuera: traduce lo que lanzan el circuito y el timeout.
        cliente.AddHttpMessageHandler(() => new ErroresDeResilienciaHandler());
        cliente.AddResilienceHandler("grpc", (pipeline, contexto) =>
        {
            var eventos = contexto.ServiceProvider.GetRequiredService<EventosResiliencia>();
            var log = contexto.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Resiliencia");
            pipeline
                .AddRetry(Reintentos(opciones, metodosRepetibles, cliente.Name, eventos, log))
                .AddCircuitBreaker(Circuito(opciones, cliente.Name, eventos, log))
                .AddTimeout(TimeSpan.FromSeconds(opciones.TimeoutPorIntentoSegundos));
        });
        // Va después de la resiliencia: cuenta cada intento que de verdad sale a la red.
        cliente.AddHttpMessageHandler(sp => new ContadorIntentos(sp.GetRequiredService<EventosResiliencia>(), cliente.Name));
        return cliente;
    }

    private static HttpRetryStrategyOptions Reintentos(
        OpcionesResiliencia opciones, string[] metodosRepetibles, string cliente,
        EventosResiliencia eventos, ILogger log) => new()
    {
        MaxRetryAttempts = opciones.Reintentos,
        Delay = TimeSpan.FromSeconds(opciones.EsperaBaseSegundos),
        BackoffType = DelayBackoffType.Exponential,
        UseJitter = true,
        ShouldHandle = args => ValueTask.FromResult(SePuedeRepetir(
            args.Outcome.Exception, args.Context.GetRequestMessage(), metodosRepetibles)),
        OnRetry = args =>
        {
            eventos.Reintento(cliente);
            log.LogWarning("{Cliente}: reintento {Numero} en {Espera:0} ms ({Motivo}).", cliente,
                args.AttemptNumber + 1, args.RetryDelay.TotalMilliseconds, args.Outcome.Exception?.GetType().Name);
            return default;
        },
    };

    private static HttpCircuitBreakerStrategyOptions Circuito(
        OpcionesResiliencia opciones, string cliente, EventosResiliencia eventos, ILogger log) => new()
    {
        MinimumThroughput = opciones.MinimoDeLlamadas,
        FailureRatio = opciones.FraccionDeFallos,
        SamplingDuration = TimeSpan.FromSeconds(opciones.VentanaSegundos),
        BreakDuration = TimeSpan.FromSeconds(opciones.SegundosAbierto),
        ShouldHandle = args => ValueTask.FromResult(
            args.Outcome.Exception is HttpRequestException or TimeoutRejectedException
            || args.Outcome.Result?.StatusCode >= HttpStatusCode.InternalServerError),
        OnOpened = args =>
        {
            eventos.Circuito(cliente, "abierto");
            log.LogError("{Cliente}: circuito ABIERTO por {Segundos} s.", cliente, args.BreakDuration.TotalSeconds);
            return default;
        },
        OnHalfOpened = _ =>
        {
            eventos.Circuito(cliente, "medio abierto");
            log.LogWarning("{Cliente}: circuito medio abierto, se prueba una llamada.", cliente);
            return default;
        },
        OnClosed = _ =>
        {
            eventos.Circuito(cliente, "cerrado");
            log.LogInformation("{Cliente}: circuito cerrado, el servicio respondió.", cliente);
            return default;
        },
    };

    private static bool SePuedeRepetir(Exception? error, HttpRequestMessage? solicitud, string[] metodosRepetibles)
    {
        if (error is HttpRequestException
            { HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError })
            return true;

        var metodo = solicitud?.RequestUri?.Segments[^1];
        return error is HttpRequestException or TimeoutRejectedException && metodosRepetibles.Contains(metodo);
    }
}

// El cliente gRPC reportaría estas dos excepciones como «Internal» (HTTP 500). Se responden como lo haría
// un servidor gRPC, con un estado y un mensaje claros.
internal sealed class ErroresDeResilienciaHandler : DelegatingHandler
{
    private const int DeadlineExceeded = 4;
    private const int Unavailable = 14;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken ct)
    {
        try
        {
            return await base.SendAsync(solicitud, ct);
        }
        catch (BrokenCircuitException)
        {
            return RespuestaGrpc(solicitud, Unavailable, "El servicio no está disponible (circuito abierto).");
        }
        catch (TimeoutRejectedException)
        {
            return RespuestaGrpc(solicitud, DeadlineExceeded, "El servicio no respondió a tiempo.");
        }
    }

    private static HttpResponseMessage RespuestaGrpc(HttpRequestMessage solicitud, int estado, string mensaje)
    {
        var respuesta = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Version = HttpVersion.Version20,
            RequestMessage = solicitud,
            Content = new ByteArrayContent([]),
        };
        respuesta.Content.Headers.ContentType = new("application/grpc");
        respuesta.Headers.Add("grpc-status", estado.ToString());
        respuesta.Headers.Add("grpc-message", Uri.EscapeDataString(mensaje));
        return respuesta;
    }
}
