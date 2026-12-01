using NotificationService.Mensajeria;

namespace NotificationService.Canales;

// Canal que no entrega nada de verdad: anota el envío en el RegistroEnvios y lo deja en el log.
// «Caido» simula que el proveedor del canal no responde, para ver reintentos y DLQ.
public class CanalSimulado(
    string nombre,
    Func<NotificacionEnviar, string> destinoDe,
    RegistroEnvios envios,
    ILogger<CanalSimulado> log) : ICanalEnvio
{
    public string Nombre => nombre;

    public bool Caido { get; set; }

    public Task EnviarAsync(NotificacionEnviar notificacion, CancellationToken ct)
    {
        if (Caido)
            throw new CanalNoDisponibleException(nombre, "el proveedor no responde (simulación activa)");

        var destino = destinoDe(notificacion);
        var envio = new EnvioRealizado(notificacion.EventId, notificacion.UserId, nombre, destino,
            notificacion.Subject, notificacion.Body, DateTime.UtcNow);

        if (envios.Registrar(envio))
            log.LogInformation("{Canal} enviado a {Destino}: {Cuerpo}", nombre, destino, notificacion.Body);
        else
            log.LogInformation("{Canal}: el evento {EventId} ya había salido; no se reenvía.", nombre, notificacion.EventId);
        return Task.CompletedTask;
    }
}
