extern alias Notif;
using Notif::NotificationService.Observabilidad;

namespace Notificaciones.Tests.Observabilidad;

// R7 en el tablero: la tasa de éxito por canal que se publica en cada ventana.
public class PruebasTasaDeExito
{
    [Fact]
    public void Calcula_el_porcentaje_de_cada_canal()
    {
        var ventana = new Dictionary<string, double>
        {
            [MetricasNotificacionesCloudWatch.EnviadasPor("email")] = 3,
            [MetricasNotificacionesCloudWatch.FallidasPor("EMAIL")] = 1,
            [MetricasNotificacionesCloudWatch.FallidasPor("SMS")] = 2,
        };

        var tasas = MetricasNotificacionesCloudWatch.TasasDeExito(ventana).ToDictionary(t => t.Canal, t => t.Porcentaje);

        Assert.Equal(75, tasas["EMAIL"]);
        Assert.Equal(0, tasas["SMS"]);
    }

    [Fact]
    public void Un_canal_sin_envios_no_publica_punto()
    {
        Assert.Empty(MetricasNotificacionesCloudWatch.TasasDeExito(new Dictionary<string, double>()));
    }
}
