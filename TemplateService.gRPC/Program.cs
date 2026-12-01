// TemplateService.gRPC · puerto 7004 (HTTP/2) · moldes en memoria (RenderTemplate).
using Serilog;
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

var app = builder.Build();

app.MapGrpcService<TemplateGrpcService>();
app.MapGrpcReflectionService();

Log.Information("TemplateService.gRPC escuchando en el puerto 7004 (HTTP/2)");
app.Run();
