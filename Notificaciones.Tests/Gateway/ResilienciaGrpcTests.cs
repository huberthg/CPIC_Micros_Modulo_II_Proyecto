extern alias Gateway;

using System.Net;
using System.Net.Sockets;
using Gateway::ApiGateway.BFF.Resiliencia;
using Gateway::ECommerceGRPC.Templates;
using ClientePlantillas = Gateway::ECommerceGRPC.Templates.TemplateService.TemplateServiceClient;
using Grpc.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Notificaciones.Tests.Gateway;

// R5: reintentos, circuit breaker y timeout, con un servidor simulado en lugar de la red.
public class ResilienciaGrpcTests
{
    private const int Reintentos = 2;
    private const int IntentosPorLlamada = Reintentos + 1;
    private const string MetodoRepetible = "RenderTemplate";

    [Fact]
    public async Task Sin_conexion_reintenta_y_responde_Unavailable()
    {
        var servidor = new ServidorSimulado(SinConexion);
        var cliente = CrearCliente(servidor, minimoDeLlamadas: 100);

        var error = await Llamar(cliente);

        Assert.Equal(StatusCode.Unavailable, error.StatusCode);
        Assert.Equal(IntentosPorLlamada, servidor.Llamadas);
    }

    [Fact]
    public async Task Tras_varios_fallos_el_circuito_se_abre_y_ya_no_llama_al_servidor()
    {
        var servidor = new ServidorSimulado(SinConexion);
        var cliente = CrearCliente(servidor, minimoDeLlamadas: IntentosPorLlamada);
        await Llamar(cliente);

        var error = await Llamar(cliente);

        Assert.Equal(StatusCode.Unavailable, error.StatusCode);
        Assert.Contains("circuito abierto", error.Status.Detail);
        Assert.Equal(IntentosPorLlamada, servidor.Llamadas);
    }

    [Fact]
    public async Task Un_servidor_colgado_se_corta_por_timeout_y_se_reintenta_si_el_metodo_es_repetible()
    {
        var servidor = new ServidorSimulado(Colgado);
        var cliente = CrearCliente(servidor, minimoDeLlamadas: 100);

        var error = await Llamar(cliente);

        Assert.Equal(StatusCode.DeadlineExceeded, error.StatusCode);
        Assert.Equal(IntentosPorLlamada, servidor.Llamadas);
    }

    [Fact]
    public async Task Tras_un_timeout_no_repite_un_metodo_que_no_es_seguro_repetir()
    {
        var servidor = new ServidorSimulado(Colgado);
        var cliente = CrearCliente(servidor, minimoDeLlamadas: 100, metodosRepetibles: []);

        var error = await Llamar(cliente);

        Assert.Equal(StatusCode.DeadlineExceeded, error.StatusCode);
        Assert.Equal(1, servidor.Llamadas);
    }

    private static Task<HttpResponseMessage> SinConexion(CancellationToken ct) =>
        throw new HttpRequestException(
            HttpRequestError.ConnectionError, "No hay conexión.", new SocketException((int)SocketError.ConnectionRefused));

    private static async Task<HttpResponseMessage> Colgado(CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        return new HttpResponseMessage(HttpStatusCode.OK);
    }

    private static async Task<RpcException> Llamar(ClientePlantillas cliente) =>
        await Assert.ThrowsAsync<RpcException>(
            async () => await cliente.RenderTemplateAsync(new RenderTemplateRequest()));

    private static ClientePlantillas CrearCliente(
        ServidorSimulado servidor, int minimoDeLlamadas, string[]? metodosRepetibles = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Resiliencia:Reintentos"] = Reintentos.ToString(),
            ["Resiliencia:EsperaBaseSegundos"] = "0.01",
            ["Resiliencia:TimeoutPorIntentoSegundos"] = "0.1",
            ["Resiliencia:MinimoDeLlamadas"] = minimoDeLlamadas.ToString(),
        }).Build();

        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AddGrpcClient<ClientePlantillas>(o => o.Address = new Uri("http://plantillas"))
            .AgregarResiliencia(config, metodosRepetibles ?? [MetodoRepetible])
            .ConfigurePrimaryHttpMessageHandler(() => servidor);

        return servicios.BuildServiceProvider().GetRequiredService<ClientePlantillas>();
    }

    private sealed class ServidorSimulado(Func<CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        private int _llamadas;

        public int Llamadas => _llamadas;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken ct)
        {
            Interlocked.Increment(ref _llamadas);
            return responder(ct);
        }
    }
}
