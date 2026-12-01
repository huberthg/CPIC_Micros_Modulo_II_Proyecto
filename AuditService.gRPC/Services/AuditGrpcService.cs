using AuditService.gRPC.Auditoria;
using ECommerceGRPC.Audit;
using Grpc.Core;

namespace AuditService.gRPC.Services;

public class AuditGrpcService(IRepositorioAuditoria repositorio, TimeProvider reloj, ILogger<AuditGrpcService> log)
    : ECommerceGRPC.Audit.AuditService.AuditServiceBase
{
    public override Task<DeliveryReply> RecordDelivery(RecordDeliveryRequest request, ServerCallContext context)
    {
        Validar(request);

        var nuevo = new RegistroAuditoria(
            AuditId: Guid.NewGuid().ToString("N"),
            EventId: request.EventId,
            UserId: request.UserId,
            Type: request.Type,
            Channel: request.Channel,
            Result: request.Result,
            Attempts: request.Attempts,
            Detail: request.Detail,
            RecordedAt: reloj.GetUtcNow().UtcDateTime);

        var resultado = repositorio.Registrar(nuevo);
        log.LogInformation("Auditoría: evento {EventId} {Resultado} (ya existía: {YaExistia})",
            request.EventId, request.Result, resultado.YaExistia);
        return Task.FromResult(resultado.Registro.ADelivery(resultado.YaExistia));
    }

    public override async Task ListDeliveries(
        ListDeliveriesRequest request, IServerStreamWriter<DeliveryReply> responseStream, ServerCallContext context)
    {
        foreach (var registro in repositorio.Listar(request.EventId))
            await responseStream.WriteAsync(registro.ADelivery(yaExistia: false));
    }

    private static void Validar(RecordDeliveryRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.EventId))
            throw Invalido("event_id es obligatorio.");
        if (request.UserId <= 0)
            throw Invalido("user_id debe ser mayor que cero.");
        if (request.Result == DeliveryResult.Unspecified || !Enum.IsDefined(request.Result))
            throw Invalido("result es obligatorio y debe ser SENT o FAILED.");
    }

    private static RpcException Invalido(string mensaje) => new(new Status(StatusCode.InvalidArgument, mensaje));
}
