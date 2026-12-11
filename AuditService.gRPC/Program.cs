// AuditService.gRPC · puerto 7005 (HTTP/2) · registros en memoria (RecordDelivery, ListDeliveries).
using AuditService.gRPC.Auditoria;
using AuditService.gRPC.Services;
using Serilog;
using AuditService.gRPC.Observabilidad;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();

builder.Services.AddSingleton<IRepositorioAuditoria, RepositorioAuditoriaEnMemoria>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddGrpc(options => options.EnableDetailedErrors = true);
builder.Services.AddGrpcReflection();
// Salud estándar de gRPC (grpc.health.v1) y trazas hacia Jaeger.
builder.Services.AddGrpcHealthChecks(o => o.UseHealthChecksCache = false)
    .AddCheck("proceso", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy());
builder.Services.AgregarTelemetria(builder.Configuration, "auditoria");

var app = builder.Build();

app.MapGrpcService<AuditGrpcService>();
app.MapGrpcReflectionService();
app.MapGrpcHealthChecksService();

Log.Information("AuditService.gRPC escuchando en el puerto 7005 (HTTP/2)");
app.Run();
