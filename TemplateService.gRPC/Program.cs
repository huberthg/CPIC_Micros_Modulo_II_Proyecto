// TemplateService.gRPC · puerto 7004 (HTTP/2) · moldes en memoria (RenderTemplate).
using Serilog;
using TemplateService.gRPC.Observabilidad;
using TemplateService.gRPC.Plantillas;
using TemplateService.gRPC.Services;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();

builder.Services.AddSingleton<ICatalogoPlantillas, CatalogoPlantillasEnMemoria>();
builder.Services.AddGrpc(options => options.EnableDetailedErrors = true);
builder.Services.AddGrpcReflection();
// Salud estándar de gRPC (grpc.health.v1) y trazas hacia Jaeger.
builder.Services.AddGrpcHealthChecks(o => o.UseHealthChecksCache = false)
    .AddCheck("proceso", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy());
builder.Services.AgregarTelemetria(builder.Configuration, "plantillas");

var app = builder.Build();

app.MapGrpcService<TemplateGrpcService>();
app.MapGrpcReflectionService();
app.MapGrpcHealthChecksService();

Log.Information("TemplateService.gRPC escuchando en el puerto 7004 (HTTP/2)");
app.Run();
