namespace ApiGateway.BFF.Notificaciones;

// Resultado de pedir una notificación: aceptada (con su id) o rechazada (con el código HTTP que corresponde).
public record ResultadoNotificacion(string? EventId, int CodigoHttp, string? Detalle)
{
    public bool EsAceptada => EventId is not null;

    public static ResultadoNotificacion Aceptada(string eventId) => new(eventId, StatusCodes.Status202Accepted, null);

    public static ResultadoNotificacion Rechazada(int codigoHttp, string detalle) => new(null, codigoHttp, detalle);
}
