extern alias Notif;

using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Notif::NotificationService.Canales;
using Notif::NotificationService.Mensajeria;
using Notif::NotificationService.Metricas;
using Notif::NotificationService.Notificaciones;

namespace Notificaciones.Tests.Consumidor;

public class ProcesadorNotificacionesTests
{
    private const int MaxReceiveCount = 3;

    private static readonly DateTime Ahora = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private const int MsDeEspera = 250;   // el mensaje esperó 250 ms entre que el gateway lo aceptó y que se envió

    private readonly RegistroEnvios _envios = new();
    private readonly AuditoriaFalsa _auditoria = new();
    private readonly MetricasNotificaciones _metricas = new();
    private readonly CanalSimulado _email;
    private readonly CanalSimulado _sms;
    private readonly ProcesadorNotificaciones _procesador;

    public ProcesadorNotificacionesTests()
    {
        _email = new CanalSimulado("EMAIL", n => n.Email, _envios, NullLogger<CanalSimulado>.Instance);
        _sms = new CanalSimulado("SMS", n => $"usuario {n.UserId}", _envios, NullLogger<CanalSimulado>.Instance);
        _procesador = new ProcesadorNotificaciones(
            new CanalesDeEnvio([_email, _sms]), new ControlDuplicados(), _auditoria, _metricas,
            new OpcionesEnvio(MaxReceiveCount), new RelojFijo(Ahora.AddMilliseconds(MsDeEspera)),
            NullLogger<ProcesadorNotificaciones>.Instance);
    }

    private static string Mensaje(string eventId = "evt-1", string canal = "EMAIL") =>
        JsonSerializer.Serialize(new NotificacionEnviar(
            eventId, UserId: 2, Email: "ana@example.com", Type: "ORDER_SHIPPED", Channel: canal,
            Subject: "Asunto", Body: "Cuerpo", CreatedAt: Ahora));

    private sealed class RelojFijo(DateTime ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(ahora);
    }

    [Fact]
    public async Task Un_envio_exitoso_suma_una_enviada_con_su_latencia_de_punta_a_punta()
    {
        await _procesador.ProcesarAsync(Mensaje(), 1, CancellationToken.None);

        var resumen = _metricas.Resumen();
        Assert.Equal(1, resumen.Totales.Enviadas);
        Assert.Equal(0, resumen.Totales.Fallidas);
        Assert.Equal(MsDeEspera, Assert.Single(resumen.PorTipo).Latencia.P95);
    }

    [Fact]
    public async Task Los_fallos_intermedios_son_reintentos_y_solo_el_ultimo_cuenta_como_fallida()
    {
        _email.Caido = true;

        for (int intento = 1; intento <= MaxReceiveCount; intento++)
            await _procesador.ProcesarAsync(Mensaje(), intento, CancellationToken.None);

        var totales = _metricas.Resumen().Totales;
        Assert.Equal(MaxReceiveCount - 1, totales.Reintentos);
        Assert.Equal(1, totales.Fallidas);
        Assert.Equal(0, totales.Enviadas);
    }

    [Fact]
    public async Task Un_duplicado_suma_una_duplicada_y_no_cuenta_como_enviada()
    {
        await _procesador.ProcesarAsync(Mensaje(), 1, CancellationToken.None);
        await _procesador.ProcesarAsync(Mensaje(), 1, CancellationToken.None);

        var totales = _metricas.Resumen().Totales;
        Assert.Equal(1, totales.Enviadas);
        Assert.Equal(1, totales.Duplicadas);
    }

    [Theory]
    [InlineData("EMAIL")]
    [InlineData("SMS")]
    public async Task Envia_por_el_canal_audita_SENT_y_borra_el_mensaje(string canal)
    {
        var borrar = await _procesador.ProcesarAsync(Mensaje(canal: canal), intento: 1, CancellationToken.None);

        Assert.True(borrar);
        var envio = Assert.Single(_envios.Todos());
        Assert.Equal(canal, envio.Canal);
        var registro = Assert.Single(_auditoria.Registros);
        Assert.True(registro.FueEnviada);
        Assert.Equal("evt-1", registro.EventId);
        Assert.Equal(1, registro.Intentos);
    }

    [Fact]
    public async Task Un_duplicado_se_borra_sin_enviar_y_sin_auditar()
    {
        await _procesador.ProcesarAsync(Mensaje(), 1, CancellationToken.None);

        var borrar = await _procesador.ProcesarAsync(Mensaje(), 1, CancellationToken.None);

        Assert.True(borrar);
        Assert.Single(_envios.Todos());
        Assert.Single(_auditoria.Registros);
    }

    [Fact]
    public async Task Si_el_canal_falla_no_borra_y_no_audita_hasta_el_ultimo_intento()
    {
        _email.Caido = true;

        for (int intento = 1; intento < MaxReceiveCount; intento++)
            Assert.False(await _procesador.ProcesarAsync(Mensaje(), intento, CancellationToken.None));

        Assert.Empty(_auditoria.Registros);
        Assert.Empty(_envios.Todos());
    }

    [Fact]
    public async Task En_el_ultimo_intento_audita_FAILED_y_no_borra_para_que_SQS_lo_mande_a_la_DLQ()
    {
        _email.Caido = true;

        var borrar = await _procesador.ProcesarAsync(Mensaje(), MaxReceiveCount, CancellationToken.None);

        Assert.False(borrar);
        var registro = Assert.Single(_auditoria.Registros);
        Assert.False(registro.FueEnviada);
        Assert.Equal(MaxReceiveCount, registro.Intentos);
        Assert.Contains("EMAIL", registro.Detalle);
    }

    [Fact]
    public async Task Un_canal_no_soportado_sigue_el_mismo_camino_del_fallo()
    {
        var borrar = await _procesador.ProcesarAsync(Mensaje(canal: "FAX"), MaxReceiveCount, CancellationToken.None);

        Assert.False(borrar);
        Assert.Contains("no soportado", Assert.Single(_auditoria.Registros).Detalle);
    }

    [Theory]
    [InlineData("esto no es json")]
    [InlineData("{}")]
    public async Task Un_mensaje_ilegible_no_se_borra(string cuerpo)
    {
        var borrar = await _procesador.ProcesarAsync(cuerpo, 1, CancellationToken.None);

        Assert.False(borrar);
        Assert.Empty(_auditoria.Registros);
    }

    [Fact]
    public async Task Si_Auditoria_falla_tras_enviar_el_mensaje_no_se_borra_y_al_reintentar_no_se_reenvia()
    {
        _auditoria.Falla = true;
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _procesador.ProcesarAsync(Mensaje(), 1, CancellationToken.None));
        Assert.Single(_envios.Todos());

        _auditoria.Falla = false;
        var borrar = await _procesador.ProcesarAsync(Mensaje(), 2, CancellationToken.None);

        Assert.True(borrar);
        Assert.Single(_envios.Todos());                 // sigue siendo un solo envío
        Assert.Equal(2, Assert.Single(_auditoria.Registros).Intentos);
    }

    [Fact]
    public async Task Si_Auditoria_falla_al_registrar_el_fallo_final_no_se_rompe_el_procesamiento()
    {
        _email.Caido = true;
        _auditoria.Falla = true;

        var borrar = await _procesador.ProcesarAsync(Mensaje(), MaxReceiveCount, CancellationToken.None);

        Assert.False(borrar);
    }

    private sealed class AuditoriaFalsa : IAuditoriaEnvios
    {
        public bool Falla { get; set; }
        public List<RegistroFalso> Registros { get; } = [];

        public Task RegistrarAsync(
            NotificacionEnviar notificacion, bool fueEnviada, int intentos, string detalle, CancellationToken ct)
        {
            if (Falla) throw new InvalidOperationException("Auditoría no responde");
            Registros.Add(new RegistroFalso(notificacion.EventId, fueEnviada, intentos, detalle));
            return Task.CompletedTask;
        }
    }

    private record RegistroFalso(string EventId, bool FueEnviada, int Intentos, string Detalle);
}
