namespace NotificationService.Mensajeria;

// Copia del contrato del mensaje que publica el gateway (el original está en ApiGateway.BFF/Mensajeria).
// Lo que se comparte entre los dos servicios es el JSON: los nombres de las propiedades deben coincidir.
public record NotificacionEnviar(
    string EventId,
    int UserId,
    string Email,
    string Type,
    string Channel,
    string Subject,
    string Body,
    DateTime CreatedAt);
