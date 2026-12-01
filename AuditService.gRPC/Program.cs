// AuditService.gRPC · puerto 7005 (HTTP/2) · esqueleto del Checkpoint 2: compila y responde Unimplemented.
using AuditService.gRPC.Services;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();

builder.Services.AddGrpc(options => options.EnableDetailedErrors = true);
builder.Services.AddGrpcReflection();

var app = builder.Build();

app.MapGrpcService<AuditGrpcService>();
app.MapGrpcReflectionService();

Log.Information("AuditService.gRPC escuchando en el puerto 7005 (HTTP/2)");
app.Run();
