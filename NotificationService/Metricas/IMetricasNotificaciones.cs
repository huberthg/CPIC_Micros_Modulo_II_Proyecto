using NotificationService.Mensajeria;

namespace NotificationService.Metricas;

// Lo que el procesador reporta de cada notificación (escritura).
public interface IMetricasNotificaciones
{
    // Salió por el canal y quedó auditada. latenciaMs = desde que el gateway la aceptó hasta que se envió.
    void Enviada(NotificacionEnviar notificacion, double latenciaMs);

    // Falló en el último intento: pasa a la DLQ.
    void Fallida(NotificacionEnviar notificacion);

    // Un intento falló pero todavía quedan intentos: el mensaje vuelve a la cola.
    void Reintento(NotificacionEnviar notificacion);

    // Llegó repetida y se descartó sin enviar.
    void Duplicada(NotificacionEnviar notificacion);
}

// Lo que consulta el endpoint (lectura).
public interface IConsultaMetricas
{
    ResumenMetricas Resumen();

    void Reiniciar();
}

public record ResumenMetricas(
    TotalesMetricas Totales,
    IReadOnlyList<MetricasPorTipo> PorTipo,
    IReadOnlyList<MetricasPorCanal> PorCanal);

public record TotalesMetricas(long Enviadas, long Fallidas, long Duplicadas, long Reintentos);

public record LatenciaMs(double Promedio, double P50, double P95, double Maximo);

public record MetricasPorTipo(string Tipo, long Enviadas, long Fallidas, LatenciaMs Latencia);

// TasaExitoPct = enviadas / (enviadas + fallidas) × 100. Un reintento que luego sale bien cuenta como enviada.
public record MetricasPorCanal(string Canal, long Enviadas, long Fallidas, double TasaExitoPct);
