namespace ApiGateway.BFF.Mensajeria;

// Mensaje que el gateway deja en la cola «notificaciones-enviar» y que lee NotificationService.
// Lo que se comparte entre los dos servicios es el JSON: los nombres de las propiedades deben coincidir.
// El texto ya viene armado (Plantillas lo resolvió en el gateway); el consumidor solo lo envía.
public record NotificacionEnviar(
    string EventId,
    int UserId,
    string Email,
    string Type,
    string Channel,
    string Subject,
    string Body,
    DateTime CreatedAt);

public interface IPublicadorNotificaciones
{
    Task PublicarAsync(NotificacionEnviar evento, CancellationToken ct);
}
