using NotificationService.Mensajeria;

namespace NotificationService.Metricas;

// Contadores y latencias en memoria (mismo enfoque que MetricasProtocolo del gateway).
// Se pierden al reiniciar el servicio; POST /metricas/notificaciones/reiniciar los pone en cero
// para medir una carga de prueba desde cero.
public class MetricasNotificaciones : IMetricasNotificaciones, IConsultaMetricas
{
    private const double PercentilMediano = 50;
    private const double PercentilAlto = 95;

    private readonly Lock _candado = new();
    private readonly Dictionary<string, Acumulado> _porTipo = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Acumulado> _porCanal = new(StringComparer.OrdinalIgnoreCase);
    private long _duplicadas;
    private long _reintentos;

    public void Enviada(NotificacionEnviar notificacion, double latenciaMs)
    {
        lock (_candado)
        {
            var tipo = De(_porTipo, notificacion.Type);
            tipo.Enviadas++;
            tipo.Latencias.Add(latenciaMs);
            De(_porCanal, notificacion.Channel).Enviadas++;
        }
    }

    public void Fallida(NotificacionEnviar notificacion)
    {
        lock (_candado)
        {
            De(_porTipo, notificacion.Type).Fallidas++;
            De(_porCanal, notificacion.Channel).Fallidas++;
        }
    }

    public void Reintento(NotificacionEnviar notificacion)
    {
        lock (_candado) _reintentos++;
    }

    public void Duplicada(NotificacionEnviar notificacion)
    {
        lock (_candado) _duplicadas++;
    }

    public void Reiniciar()
    {
        lock (_candado)
        {
            _porTipo.Clear();
            _porCanal.Clear();
            _duplicadas = 0;
            _reintentos = 0;
        }
    }

    public ResumenMetricas Resumen()
    {
        lock (_candado)
        {
            var porTipo = _porTipo.OrderBy(t => t.Key)
                .Select(t => new MetricasPorTipo(t.Key, t.Value.Enviadas, t.Value.Fallidas, Latencia(t.Value.Latencias)))
                .ToList();
            var porCanal = _porCanal.OrderBy(c => c.Key)
                .Select(c => new MetricasPorCanal(c.Key, c.Value.Enviadas, c.Value.Fallidas, TasaExito(c.Value)))
                .ToList();
            var totales = new TotalesMetricas(
                porTipo.Sum(t => t.Enviadas), porTipo.Sum(t => t.Fallidas), _duplicadas, _reintentos);
            return new ResumenMetricas(totales, porTipo, porCanal);
        }
    }

    private static Acumulado De(Dictionary<string, Acumulado> grupo, string clave)
    {
        if (!grupo.TryGetValue(clave, out var acumulado))
            grupo[clave] = acumulado = new Acumulado();
        return acumulado;
    }

    private static double TasaExito(Acumulado a)
    {
        long total = a.Enviadas + a.Fallidas;
        return total == 0 ? 0 : Math.Round(100.0 * a.Enviadas / total, 1);
    }

    private static LatenciaMs Latencia(List<double> muestras)
    {
        if (muestras.Count == 0) return new LatenciaMs(0, 0, 0, 0);

        var ordenadas = muestras.Order().ToList();
        return new LatenciaMs(
            Promedio: Math.Round(ordenadas.Average(), 1),
            P50: Math.Round(Percentil(ordenadas, PercentilMediano), 1),
            P95: Math.Round(Percentil(ordenadas, PercentilAlto), 1),
            Maximo: Math.Round(ordenadas[^1], 1));
    }

    // Percentil por rango más cercano: el valor bajo el cual queda el p % de las muestras.
    private static double Percentil(List<double> ordenadas, double p) =>
        ordenadas[(int)Math.Ceiling(p / 100.0 * ordenadas.Count) - 1];

    private class Acumulado
    {
        public long Enviadas;
        public long Fallidas;
        public List<double> Latencias { get; } = [];
    }
}
