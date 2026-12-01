using NotificationService.Mensajeria;

namespace NotificationService.Notificaciones;

public interface IAuditoriaEnvios
{
    // Anota el resultado final de un envío. Idempotente por EventId: lo hace así el servicio de Auditoría.
    Task RegistrarAsync(NotificacionEnviar notificacion, bool fueEnviada, int intentos, string detalle, CancellationToken ct);
}
