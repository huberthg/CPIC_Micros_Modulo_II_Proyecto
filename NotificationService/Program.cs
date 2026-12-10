// NotificationService · puerto 5003 · Clase 3 + proyecto final.
//   Por dentro: dos consumidores (BackgroundService):
//     · ConsumidorPedidos        lee «pedidos-notificar» (clase 3: un correo por pedido creado)
//     · ConsumidorNotificaciones lee «notificaciones-enviar» (proyecto: lo que publica POST /api/v1/notificaciones),
//       envía por EMAIL o SMS (simulados) y registra cada envío en Auditoría.
//   Por fuera: unos endpoints REST de apoyo (no pasan por el gateway):
//     GET  /notificaciones                      → lo que ya se envió (pedidos, clase 3)
//     GET  /envios                              → lo que ya se envió por EMAIL y SMS (proyecto)
//     GET  /colas                               → mensajes en pedidos-notificar y en su DLQ
//     POST /simulacion/correo-caido?activo=true → cada envío de pedidos falla (reintentos y DLQ)
//     POST /simulacion/canal-caido?canal=EMAIL&activo=true → cada envío por ese canal falla (reintentos y DLQ)
//     GET  /metricas/notificaciones             → R7: enviadas y fallidas, latencia (P95) por tipo, tasa de éxito por canal
//     POST /metricas/notificaciones/reiniciar   → pone las métricas en cero (para medir una carga de prueba)
//     POST /dlq/reprocesar                      → devuelve los mensajes de la DLQ de pedidos a su cola
using Amazon.Runtime;
using Amazon.SQS;
using ECommerceGRPC.Audit;
using NotificationService.Canales;
using NotificationService.Mensajeria;
using NotificationService.Metricas;
using NotificationService.Notificaciones;
using NotificationService.Resiliencia;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("System.Net.Http", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("Polly", Serilog.Events.LogEventLevel.Warning)
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();
var config = builder.Configuration;

// Cliente de SQS apuntando a LocalStack. Con AWS real se quita ServiceURL y se usan credenciales reales.
builder.Services.AddSingleton<IAmazonSQS>(_ =>
    new AmazonSQSClient(
        new BasicAWSCredentials("test", "test"),
        new AmazonSQSConfig
        {
            ServiceURL = config["AWS:ServiceURL"],          // http://localstack:4566
            AuthenticationRegion = config["AWS:Region"],     // us-east-1
        }));
builder.Services.AddSingleton<ServicioCorreo>();
builder.Services.AddSingleton<ControlDuplicados>();
builder.Services.AddSingleton<ReprocesadorDlq>();
builder.Services.AddHostedService<ConsumidorPedidos>();

// ── Proyecto final: notificaciones por EMAIL y SMS con registro en Auditoría ──
builder.Services.AddGrpcClient<AuditService.AuditServiceClient>(o =>
    o.Address = new Uri(config["GrpcServicios:Auditoria"]!))
    .AgregarResiliencia(config, "RecordDelivery");   // idempotente por event_id
builder.Services.AddSingleton<IAuditoriaEnvios, AuditoriaEnviosGrpc>();
builder.Services.AddSingleton<RegistroEnvios>();
builder.Services.AddSingleton<ICanalEnvio>(sp => new CanalSimulado(
    "EMAIL", n => n.Email, sp.GetRequiredService<RegistroEnvios>(), sp.GetRequiredService<ILogger<CanalSimulado>>()));
builder.Services.AddSingleton<ICanalEnvio>(sp => new CanalSimulado(
    "SMS", n => $"usuario {n.UserId}", sp.GetRequiredService<RegistroEnvios>(), sp.GetRequiredService<ILogger<CanalSimulado>>()));
builder.Services.AddSingleton<CanalesDeEnvio>();
builder.Services.AddSingleton(new OpcionesEnvio(config.GetValue<int>("Mensajeria:MaxReceiveCount")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<MetricasNotificaciones>();
builder.Services.AddSingleton<IMetricasNotificaciones>(sp => sp.GetRequiredService<MetricasNotificaciones>());
builder.Services.AddSingleton<IConsultaMetricas>(sp => sp.GetRequiredService<MetricasNotificaciones>());
builder.Services.AddSingleton<ProcesadorNotificaciones>();
builder.Services.AddHostedService<ConsumidorNotificaciones>();

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { estado = "ok", servicio = "NotificationService" }));

app.MapGet("/notificaciones", (ServicioCorreo correo) => Results.Ok(correo.Enviadas));

app.MapGet("/colas", async (ReprocesadorDlq dlq, CancellationToken ct) => Results.Ok(await dlq.ContarAsync(ct)));

app.MapPost("/simulacion/correo-caido", (bool activo, ServicioCorreo correo, ILogger<Program> log) =>
{
    correo.CorreoCaido = activo;
    log.LogWarning("Simulación: correo {Estado}", activo ? "CAÍDO (cada envío falla)" : "funcionando");
    return Results.Ok(new { correoCaido = activo });
});

app.MapGet("/envios", (RegistroEnvios envios) => Results.Ok(envios.Todos()));

app.MapPost("/simulacion/canal-caido", (string canal, bool activo, CanalesDeEnvio canales, ILogger<Program> log) =>
{
    if (!canales.Simular(canal, activo))
        return Results.NotFound(new { error = $"No existe el canal simulado {canal}." });

    log.LogWarning("Simulación: canal {Canal} {Estado}", canal.ToUpperInvariant(),
        activo ? "CAÍDO (cada envío falla)" : "funcionando");
    return Results.Ok(new { canal = canal.ToUpperInvariant(), caido = activo });
});

app.MapGet("/metricas/notificaciones", (IConsultaMetricas metricas) => Results.Ok(metricas.Resumen()));

app.MapPost("/metricas/notificaciones/reiniciar", (IConsultaMetricas metricas, ILogger<Program> log) =>
{
    metricas.Reiniciar();
    log.LogWarning("Métricas de notificaciones reiniciadas en cero.");
    return Results.NoContent();
});

app.MapPost("/dlq/reprocesar", async (ReprocesadorDlq dlq, CancellationToken ct) =>
    Results.Ok(new { devueltos = await dlq.ReprocesarAsync(ct) }));

Log.Information("NotificationService escuchando en http://localhost:5003");
app.Run();
