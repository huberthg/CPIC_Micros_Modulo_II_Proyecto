extern alias Gateway;

using Gateway::ApiGateway.BFF.Mensajeria;
using Gateway::ApiGateway.BFF.Modelos;
using Gateway::ApiGateway.BFF.Notificaciones;
using Microsoft.Extensions.Logging.Abstractions;

namespace Notificaciones.Tests.Gateway;

public class ServicioNotificacionesTests
{
    private readonly DirectorioFalso _usuarios = new();
    private readonly PlantillasFalsas _plantillas = new();
    private readonly PublicadorFalso _publicador = new();
    private readonly ServicioNotificaciones _servicio;

    public ServicioNotificacionesTests() =>
        _servicio = new ServicioNotificaciones(
            _usuarios, _plantillas, _publicador, TimeProvider.System, NullLogger<ServicioNotificaciones>.Instance);

    private static NotificacionDto Solicitud(
        int usuarioId = 2, string tipo = "order_shipped", string canal = "email",
        Dictionary<string, string>? parametros = null) =>
        new(usuarioId, tipo, canal, parametros ?? new() { ["order_id"] = "1001" });

    [Fact]
    public async Task Acepta_y_publica_el_mensaje_con_el_texto_armado()
    {
        var resultado = await _servicio.SolicitarAsync(Solicitud(), CancellationToken.None);

        Assert.True(resultado.EsAceptada);
        Assert.Equal(202, resultado.CodigoHttp);
        var evento = Assert.Single(_publicador.Publicados);
        Assert.Equal(resultado.EventId, evento.EventId);
        Assert.Equal(2, evento.UserId);
        Assert.Equal("ana@example.com", evento.Email);
        Assert.Equal("ORDER_SHIPPED", evento.Type);   // se normaliza a mayúsculas
        Assert.Equal("EMAIL", evento.Channel);
        Assert.Equal("Asunto para Ana", evento.Subject);
        Assert.Equal("Cuerpo 1001 para Ana", evento.Body);
    }

    [Fact]
    public async Task Cada_solicitud_recibe_un_id_distinto()
    {
        var a = await _servicio.SolicitarAsync(Solicitud(), CancellationToken.None);
        var b = await _servicio.SolicitarAsync(Solicitud(), CancellationToken.None);

        Assert.NotEqual(a.EventId, b.EventId);
    }

    [Fact]
    public async Task El_nombre_sale_del_usuario_si_el_cliente_no_lo_manda()
    {
        await _servicio.SolicitarAsync(Solicitud(), CancellationToken.None);

        Assert.Equal("Ana", _plantillas.ParametrosRecibidos["name"]);
        Assert.Equal("1001", _plantillas.ParametrosRecibidos["order_id"]);
    }

    [Fact]
    public async Task Si_el_cliente_manda_el_nombre_se_respeta()
    {
        var dto = Solicitud(parametros: new() { ["order_id"] = "1", ["name"] = "Otro" });

        await _servicio.SolicitarAsync(dto, CancellationToken.None);

        Assert.Equal("Otro", _plantillas.ParametrosRecibidos["name"]);
    }

    [Fact]
    public async Task Un_destinatario_inexistente_es_404_y_no_publica()
    {
        _usuarios.Destinatario = null;

        var resultado = await _servicio.SolicitarAsync(Solicitud(), CancellationToken.None);

        Assert.Equal(404, resultado.CodigoHttp);
        Assert.Empty(_publicador.Publicados);
    }

    [Fact]
    public async Task Un_destinatario_inactivo_es_409_y_no_publica()
    {
        _usuarios.Destinatario = new Destinatario(2, "ana@example.com", "Ana", Activo: false);

        var resultado = await _servicio.SolicitarAsync(Solicitud(), CancellationToken.None);

        Assert.Equal(409, resultado.CodigoHttp);
        Assert.Empty(_publicador.Publicados);
    }

    [Fact]
    public async Task Una_plantilla_invalida_es_400_y_no_publica()
    {
        _plantillas.Falla = new PlantillaInvalidaException("No existe plantilla para X por EMAIL.");

        var resultado = await _servicio.SolicitarAsync(Solicitud(tipo: "X"), CancellationToken.None);

        Assert.Equal(400, resultado.CodigoHttp);
        Assert.Equal("No existe plantilla para X por EMAIL.", resultado.Detalle);
        Assert.Empty(_publicador.Publicados);
    }

    [Fact]
    public async Task Si_Plantillas_no_responde_la_excepcion_sube_para_que_el_gateway_responda_503()
    {
        _plantillas.Falla = new InvalidOperationException("Plantillas apagado");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _servicio.SolicitarAsync(Solicitud(), CancellationToken.None));
        Assert.Empty(_publicador.Publicados);
    }

    private sealed class DirectorioFalso : IDirectorioUsuarios
    {
        public Destinatario? Destinatario { get; set; } = new(2, "ana@example.com", "Ana", Activo: true);

        public Task<Destinatario?> BuscarAsync(int usuarioId, CancellationToken ct) => Task.FromResult(Destinatario);
    }

    private sealed class PlantillasFalsas : IPlantillasMensajes
    {
        public Exception? Falla { get; set; }
        public IReadOnlyDictionary<string, string> ParametrosRecibidos { get; private set; } = new Dictionary<string, string>();

        public Task<TextoMensaje> ArmarAsync(
            string tipo, string canal, IReadOnlyDictionary<string, string> parametros, CancellationToken ct)
        {
            if (Falla is not null) throw Falla;
            ParametrosRecibidos = parametros;
            return Task.FromResult(new TextoMensaje($"Asunto para {parametros["name"]}",
                $"Cuerpo {parametros["order_id"]} para {parametros["name"]}"));
        }
    }

    private sealed class PublicadorFalso : IPublicadorNotificaciones
    {
        public List<NotificacionEnviar> Publicados { get; } = [];

        public Task PublicarAsync(NotificacionEnviar evento, CancellationToken ct)
        {
            Publicados.Add(evento);
            return Task.CompletedTask;
        }
    }
}
