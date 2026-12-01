using AuditService.gRPC.Auditoria;
using AuditService.gRPC.Services;
using ECommerceGRPC.Audit;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace Notificaciones.Tests.Auditoria;

public class AuditGrpcServiceTests
{
    private readonly AuditGrpcService _servicio =
        new(new RepositorioAuditoriaEnMemoria(), TimeProvider.System, NullLogger<AuditGrpcService>.Instance);

    private static RecordDeliveryRequest Peticion(
        string eventId = "evt-1", int userId = 2, DeliveryResult resultado = DeliveryResult.Sent) => new()
    {
        EventId = eventId, UserId = userId, Type = "ORDER_SHIPPED", Channel = "EMAIL",
        Result = resultado, Attempts = 1,
    };

    private static async Task<StatusCode> CodigoDe(Func<Task> accion) =>
        (await Assert.ThrowsAsync<RpcException>(accion)).StatusCode;

    private async Task<List<DeliveryReply>> Listar(string eventId = "")
    {
        var escritor = new EscritorDePrueba();
        await _servicio.ListDeliveries(new ListDeliveriesRequest { EventId = eventId }, escritor, null!);
        return escritor.Mensajes;
    }

    [Fact]
    public async Task Registra_un_envio_nuevo()
    {
        var respuesta = await _servicio.RecordDelivery(Peticion(), null!);

        Assert.False(respuesta.AlreadyExisted);
        Assert.Equal("evt-1", respuesta.EventId);
        Assert.Equal(DeliveryResult.Sent, respuesta.Result);
        Assert.NotEmpty(respuesta.AuditId);
        Assert.True(DateTime.TryParse(respuesta.RecordedAt, out _));
    }

    [Fact]
    public async Task Es_idempotente_por_event_id()
    {
        var primera = await _servicio.RecordDelivery(Peticion(), null!);
        var segunda = await _servicio.RecordDelivery(Peticion(resultado: DeliveryResult.Failed), null!);

        Assert.True(segunda.AlreadyExisted);
        Assert.Equal(primera.AuditId, segunda.AuditId);
        Assert.Equal(DeliveryResult.Sent, segunda.Result);   // gana el primer registro
    }

    [Theory]
    [InlineData("", 2, DeliveryResult.Sent)]
    [InlineData("evt-1", 0, DeliveryResult.Sent)]
    [InlineData("evt-1", -5, DeliveryResult.Sent)]
    [InlineData("evt-1", 2, DeliveryResult.Unspecified)]
    [InlineData("evt-1", 2, (DeliveryResult)3)]   // el valor 3 (DUPLICATE) ya no existe
    public async Task Rechaza_peticiones_invalidas(string eventId, int userId, DeliveryResult resultado) =>
        Assert.Equal(StatusCode.InvalidArgument,
            await CodigoDe(() => _servicio.RecordDelivery(Peticion(eventId, userId, resultado), null!)));

    [Fact]
    public async Task Lista_todo_en_orden_de_llegada()
    {
        foreach (var id in new[] { "a", "b", "c" })
            await _servicio.RecordDelivery(Peticion(eventId: id), null!);

        Assert.Equal(["a", "b", "c"], (await Listar()).Select(m => m.EventId));
    }

    [Fact]
    public async Task Filtra_por_event_id()
    {
        await _servicio.RecordDelivery(Peticion(eventId: "a"), null!);
        await _servicio.RecordDelivery(Peticion(eventId: "b"), null!);

        Assert.Equal(["b"], (await Listar("b")).Select(m => m.EventId));
    }

    [Fact]
    public async Task Cien_registros_concurrentes_quedan_todos_auditados()
    {
        await Task.WhenAll(Enumerable.Range(1, 100)
            .Select(i => Task.Run(() => _servicio.RecordDelivery(Peticion(eventId: $"evt-{i}"), null!))));

        Assert.Equal(100, (await Listar()).Count);
    }

    private sealed class EscritorDePrueba : IServerStreamWriter<DeliveryReply>
    {
        public List<DeliveryReply> Mensajes { get; } = [];
        public WriteOptions? WriteOptions { get; set; }

        public Task WriteAsync(DeliveryReply mensaje)
        {
            Mensajes.Add(mensaje);
            return Task.CompletedTask;
        }
    }
}
