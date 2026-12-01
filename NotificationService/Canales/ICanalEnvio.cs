using NotificationService.Mensajeria;

namespace NotificationService.Canales;

// Un canal por el que se puede entregar una notificación (EMAIL, SMS…).
// Agregar un canal nuevo es agregar una clase que implemente esta interfaz y registrarla.
public interface ICanalEnvio
{
    string Nombre { get; }

    // Lanza CanalNoDisponibleException si el canal no pudo entregar el mensaje.
    Task EnviarAsync(NotificacionEnviar notificacion, CancellationToken ct);
}

public class CanalNoDisponibleException(string canal, string motivo)
    : Exception($"El canal {canal} no está disponible: {motivo}");
