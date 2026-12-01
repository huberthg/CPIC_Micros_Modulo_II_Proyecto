extern alias Notif;

using Notif::NotificationService.Mensajeria;
using Notif::NotificationService.Metricas;

namespace Notificaciones.Tests.Consumidor;

public class MetricasNotificacionesTests
{
    private readonly MetricasNotificaciones _metricas = new();

    private static NotificacionEnviar Notificacion(string tipo = "ORDER_SHIPPED", string canal = "EMAIL") =>
        new("evt", 2, "ana@example.com", tipo, canal, "s", "b", DateTime.UtcNow);

    [Fact]
    public void Sin_datos_todo_es_cero()
    {
        var resumen = _metricas.Resumen();

        Assert.Equal(new TotalesMetricas(0, 0, 0, 0), resumen.Totales);
        Assert.Empty(resumen.PorTipo);
        Assert.Empty(resumen.PorCanal);
    }

    [Fact]
    public void Calcula_P95_por_rango_mas_cercano()
    {
        for (int ms = 1; ms <= 100; ms++)
            _metricas.Enviada(Notificacion(), ms);

        var latencia = Assert.Single(_metricas.Resumen().PorTipo).Latencia;

        Assert.Equal(95, latencia.P95);   // el 95 % de las muestras es ≤ 95 ms
        Assert.Equal(50, latencia.P50);
        Assert.Equal(100, latencia.Maximo);
        Assert.Equal(50.5, latencia.Promedio);
    }

    [Fact]
    public void Con_una_sola_muestra_todos_los_percentiles_son_esa_muestra()
    {
        _metricas.Enviada(Notificacion(), 42);

        var latencia = Assert.Single(_metricas.Resumen().PorTipo).Latencia;

        Assert.Equal(new LatenciaMs(42, 42, 42, 42), latencia);
    }

    [Fact]
    public void Separa_la_latencia_por_tipo()
    {
        _metricas.Enviada(Notificacion("ORDER_SHIPPED"), 10);
        _metricas.Enviada(Notificacion("ORDER_CANCELLED"), 500);

        var porTipo = _metricas.Resumen().PorTipo.ToDictionary(t => t.Tipo);

        Assert.Equal(10, porTipo["ORDER_SHIPPED"].Latencia.P95);
        Assert.Equal(500, porTipo["ORDER_CANCELLED"].Latencia.P95);
    }

    [Fact]
    public void La_tasa_de_exito_se_calcula_por_canal()
    {
        for (int i = 0; i < 3; i++) _metricas.Enviada(Notificacion(canal: "EMAIL"), 1);
        _metricas.Fallida(Notificacion(canal: "EMAIL"));
        _metricas.Enviada(Notificacion(canal: "SMS"), 1);

        var porCanal = _metricas.Resumen().PorCanal.ToDictionary(c => c.Canal);

        Assert.Equal(75.0, porCanal["EMAIL"].TasaExitoPct);
        Assert.Equal(100.0, porCanal["SMS"].TasaExitoPct);
    }

    [Fact]
    public void Un_canal_solo_con_fallos_tiene_tasa_cero_y_los_tipos_con_fallos_no_tienen_latencia()
    {
        _metricas.Fallida(Notificacion(canal: "SMS"));

        var resumen = _metricas.Resumen();

        Assert.Equal(0, Assert.Single(resumen.PorCanal).TasaExitoPct);
        Assert.Equal(new LatenciaMs(0, 0, 0, 0), Assert.Single(resumen.PorTipo).Latencia);
    }

    [Fact]
    public void Los_totales_suman_los_tipos_y_cuentan_reintentos_y_duplicadas()
    {
        _metricas.Enviada(Notificacion("A"), 1);
        _metricas.Enviada(Notificacion("B"), 1);
        _metricas.Fallida(Notificacion("B"));
        _metricas.Reintento(Notificacion());
        _metricas.Reintento(Notificacion());
        _metricas.Duplicada(Notificacion());

        Assert.Equal(new TotalesMetricas(Enviadas: 2, Fallidas: 1, Duplicadas: 1, Reintentos: 2), _metricas.Resumen().Totales);
    }

    [Fact]
    public void Reiniciar_pone_todo_en_cero()
    {
        _metricas.Enviada(Notificacion(), 5);
        _metricas.Duplicada(Notificacion());

        _metricas.Reiniciar();

        var resumen = _metricas.Resumen();
        Assert.Equal(new TotalesMetricas(0, 0, 0, 0), resumen.Totales);
        Assert.Empty(resumen.PorTipo);
    }

    [Fact]
    public async Task Soporta_escrituras_concurrentes_sin_perder_conteos()
    {
        await Task.WhenAll(Enumerable.Range(1, 200)
            .Select(i => Task.Run(() => _metricas.Enviada(Notificacion(), i))));

        Assert.Equal(200, _metricas.Resumen().Totales.Enviadas);
    }
}
