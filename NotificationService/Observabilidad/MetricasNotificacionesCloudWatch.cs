using NotificationService.Mensajeria;
using NotificationService.Metricas;

namespace NotificationService.Observabilidad;

// R7 en el tablero: además de contar en memoria (GET /metricas/notificaciones), cada resultado se publica
// en CloudWatch. Envuelve a las métricas locales, así que el procesador no cambia.
public class MetricasNotificacionesCloudWatch(
    IMetricasNotificaciones local,
    MetricasCloudWatch nube,
    double umbralLatenciaMs) : IMetricasNotificaciones
{
    public static readonly IReadOnlyList<string> Canales = ["EMAIL", "SMS"];

    private const string Enviadas = "NotificacionesEnviadas";
    private const string Fallidas = "NotificacionesFallidas";

    public static string EnviadasPor(string canal) => $"{Enviadas}_{canal.ToUpperInvariant()}";

    public static string FallidasPor(string canal) => $"{Fallidas}_{canal.ToUpperInvariant()}";

    // Porcentaje de éxito de cada canal en la ventana; un canal sin envíos no publica punto.
    public static IEnumerable<(string Canal, double Porcentaje)> TasasDeExito(IReadOnlyDictionary<string, double> ventana)
    {
        foreach (var canal in Canales)
        {
            double buenas = ventana.GetValueOrDefault(EnviadasPor(canal));
            double total = buenas + ventana.GetValueOrDefault(FallidasPor(canal));
            if (total > 0) yield return (canal, 100 * buenas / total);
        }
    }

    public void Enviada(NotificacionEnviar notificacion, double latenciaMs)
    {
        local.Enviada(notificacion, latenciaMs);
        nube.Contar(Enviadas);
        nube.Contar(EnviadasPor(notificacion.Channel));
        nube.Contar(latenciaMs <= umbralLatenciaMs ? "NotificacionesRapidas" : "NotificacionesLentas");
        nube.RegistrarLatencia("LatenciaNotificacion", latenciaMs);
        nube.RegistrarLatencia($"Latencia_{notificacion.Type.ToUpperInvariant()}_", latenciaMs);
    }

    public void Fallida(NotificacionEnviar notificacion)
    {
        local.Fallida(notificacion);
        nube.Contar(Fallidas);
        nube.Contar(FallidasPor(notificacion.Channel));
    }

    public void Reintento(NotificacionEnviar notificacion) => local.Reintento(notificacion);

    public void Duplicada(NotificacionEnviar notificacion) => local.Duplicada(notificacion);
}
