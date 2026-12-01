using ECommerceGRPC.Audit;
using NotificationService.Mensajeria;

namespace NotificationService.Notificaciones;

public class AuditoriaEnviosGrpc(AuditService.AuditServiceClient cliente) : IAuditoriaEnvios
{
    public async Task RegistrarAsync(
        NotificacionEnviar notificacion, bool fueEnviada, int intentos, string detalle, CancellationToken ct)
    {
        await cliente.RecordDeliveryAsync(new RecordDeliveryRequest
        {
            EventId = notificacion.EventId,
            UserId = notificacion.UserId,
            Type = notificacion.Type,
            Channel = notificacion.Channel,
            Result = fueEnviada ? DeliveryResult.Sent : DeliveryResult.Failed,
            Attempts = intentos,
            Detail = detalle,
        }, cancellationToken: ct);
    }
}
