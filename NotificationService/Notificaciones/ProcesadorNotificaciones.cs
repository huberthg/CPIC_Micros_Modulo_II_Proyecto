using System.Text.Json;
using NotificationService.Canales;
using NotificationService.Mensajeria;
using NotificationService.Metricas;

namespace NotificationService.Notificaciones;

// Cuántas veces SQS entrega un mensaje antes de mandarlo a la DLQ. Debe coincidir con el maxReceiveCount
// de la redrive policy de la cola (Infrastructure/init/crear-recursos.sh).
public record OpcionesEnvio(int MaxReceiveCount);

// Decide qué hacer con cada mensaje de la cola «notificaciones-enviar»:
//   ¿ilegible? → no se borra (a la DLQ tras agotar las entregas)
//   ¿duplicado? → se borra sin enviar y sin auditar
//   enviar por el canal → registrar SENT en Auditoría → marcar como procesado → borrar
//   si el canal falla → no se borra; en el último intento se registra FAILED y SQS lo manda a la DLQ
// Cada resultado se reporta a las métricas (R7). Separado del consumidor para poder probarlo sin SQS.
public class ProcesadorNotificaciones(
    CanalesDeEnvio canales,
    ControlDuplicados duplicados,
    IAuditoriaEnvios auditoria,
    IMetricasNotificaciones metricas,
    OpcionesEnvio opciones,
    TimeProvider reloj,
    ILogger<ProcesadorNotificaciones> log)
{
    // Devuelve true si el mensaje se debe borrar de la cola. Si lanza, el mensaje no se borra y SQS lo reentrega.
    public async Task<bool> ProcesarAsync(string cuerpo, int intento, CancellationToken ct)
    {
        var notificacion = Leer(cuerpo);
        if (notificacion is null)
        {
            log.LogError("Mensaje ilegible (intento {Intento}); no se borra: {Cuerpo}", intento, cuerpo);
            return false;
        }

        if (duplicados.YaProcesado(notificacion.EventId))
        {
            log.LogWarning("Duplicado: el evento {EventId} ya se procesó. Se borra sin enviar.", notificacion.EventId);
            metricas.Duplicada(notificacion);
            return true;
        }

        try
        {
            var canal = canales.Buscar(notificacion.Channel)
                ?? throw new CanalNoDisponibleException(notificacion.Channel, "canal no soportado");
            await canal.EnviarAsync(notificacion, ct);
        }
        catch (CanalNoDisponibleException ex)
        {
            await ManejarFalloAsync(notificacion, intento, ex.Message, ct);
            return false;
        }

        await auditoria.RegistrarAsync(notificacion, fueEnviada: true, intento, detalle: "", ct);
        duplicados.Marcar(notificacion.EventId);
        metricas.Enviada(notificacion, LatenciaMs(notificacion));
        return true;
    }

    private async Task ManejarFalloAsync(NotificacionEnviar notificacion, int intento, string motivo, CancellationToken ct)
    {
        bool ultimoIntento = intento >= opciones.MaxReceiveCount;
        log.LogError("Evento {EventId}: el intento {Intento} de {Max} falló ({Motivo}).{Siguiente}",
            notificacion.EventId, intento, opciones.MaxReceiveCount, motivo,
            ultimoIntento ? " Último intento: pasa a la DLQ." : " El mensaje NO se borra: vuelve a la cola.");

        if (!ultimoIntento)
        {
            metricas.Reintento(notificacion);
            return;
        }

        try
        {
            await auditoria.RegistrarAsync(notificacion, fueEnviada: false, intento, motivo, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError("No se pudo auditar el fallo del evento {EventId}: {Error}", notificacion.EventId, ex.Message);
        }
        metricas.Fallida(notificacion);
    }

    // Latencia de punta a punta: desde que el gateway aceptó la solicitud hasta que el canal la envió.
    private double LatenciaMs(NotificacionEnviar notificacion) =>
        Math.Max(0, (reloj.GetUtcNow().UtcDateTime - notificacion.CreatedAt).TotalMilliseconds);

    private static NotificacionEnviar? Leer(string cuerpo)
    {
        try
        {
            var notificacion = JsonSerializer.Deserialize<NotificacionEnviar>(cuerpo);
            return string.IsNullOrEmpty(notificacion?.EventId) ? null : notificacion;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
