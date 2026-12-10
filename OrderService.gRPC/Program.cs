// OrderService.gRPC · puerto 7003 (HTTP/2) · sin base de datos.
//   Clase 2: valida pedidos preguntándoles a UserService.gRPC (7002) y a ProductService.gRPC (7001).
//   Clase 3: crea pedidos y publica OrderCreated en SNS (LocalStack, puerto 4566).
using Amazon.Runtime;
using Amazon.SimpleNotificationService;
using ECommerceGRPC.Products;
using ECommerceGRPC.Users;
using OrderService.gRPC.Mensajeria;
using OrderService.gRPC.Resiliencia;
using OrderService.gRPC.Services;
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

// OrderService es servidor de su contrato y CLIENTE de Usuarios y Productos.
builder.Services.AddGrpcClient<UserService.UserServiceClient>(o =>
    o.Address = new Uri(config["GrpcServicios:Usuarios"]!))
    .AgregarResiliencia(config, "GetUser");
builder.Services.AddGrpcClient<ProductService.ProductServiceClient>(o =>
    o.Address = new Uri(config["GrpcServicios:Productos"]!))
    .AgregarResiliencia(config, "GetProduct");

// Cliente de SNS apuntando a LocalStack. Con AWS real se quita ServiceURL y se usan credenciales reales.
builder.Services.AddSingleton<IAmazonSimpleNotificationService>(_ =>
    new AmazonSimpleNotificationServiceClient(
        new BasicAWSCredentials("test", "test"),
        new AmazonSimpleNotificationServiceConfig
        {
            ServiceURL = config["AWS:ServiceURL"],          // http://localstack:4566
            AuthenticationRegion = config["AWS:Region"],     // us-east-1
        }));
builder.Services.AddSingleton<PublicadorPedidos>();

builder.Services.AddGrpc(options => options.EnableDetailedErrors = true);
builder.Services.AddGrpcReflection();

var app = builder.Build();

app.MapGrpcService<OrderGrpcService>();
app.MapGrpcReflectionService();

Log.Information("OrderService.gRPC escuchando en el puerto 7003 (HTTP/2) · publica en {Topico}", config["Mensajeria:TopicoPedidos"]);
app.Run();
