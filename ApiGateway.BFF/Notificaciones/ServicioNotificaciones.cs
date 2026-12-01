using ApiGateway.BFF.Mensajeria;
using ApiGateway.BFF.Modelos;

namespace ApiGateway.BFF.Notificaciones;

// Caso de uso de R1: valida al destinatario, arma el texto con la plantilla y deja el envío en la cola.
// No espera a que se envíe: por eso el resultado feliz es «aceptada» (HTTP 202).
public class ServicioNotificaciones(
    IDirectorioUsuarios usuarios,
    IPlantillasMensajes plantillas,
    IPublicadorNotificaciones publicador,
    TimeProvider reloj,
    ILogger<ServicioNotificaciones> log)
{
    private const string ParametroNombre = "name";

    public async Task<ResultadoNotificacion> SolicitarAsync(NotificacionDto dto, CancellationToken ct)
    {
        var destinatario = await usuarios.BuscarAsync(dto.UsuarioId, ct);
        if (destinatario is null)
            return ResultadoNotificacion.Rechazada(StatusCodes.Status404NotFound,
                $"El destinatario {dto.UsuarioId} no existe.");
        if (!destinatario.Activo)
            return ResultadoNotificacion.Rechazada(StatusCodes.Status409Conflict,
                $"El destinatario {dto.UsuarioId} está inactivo.");

        var canal = dto.Canal.ToUpperInvariant();
        var tipo = dto.Tipo.ToUpperInvariant();

        TextoMensaje texto;
        try
        {
            texto = await plantillas.ArmarAsync(tipo, canal, ParametrosConNombre(dto, destinatario), ct);
        }
        catch (PlantillaInvalidaException ex)
        {
            return ResultadoNotificacion.Rechazada(StatusCodes.Status400BadRequest, ex.Message);
        }

        var evento = new NotificacionEnviar(
            EventId: Guid.NewGuid().ToString(),
            UserId: destinatario.Id,
            Email: destinatario.Email,
            Type: tipo,
            Channel: canal,
            Subject: texto.Asunto,
            Body: texto.Cuerpo,
            CreatedAt: reloj.GetUtcNow().UtcDateTime);

        await publicador.PublicarAsync(evento, ct);
        log.LogInformation("Notificación {EventId} aceptada: usuario {UserId}, {Tipo} por {Canal}",
            evento.EventId, evento.UserId, tipo, canal);
        return ResultadoNotificacion.Aceptada(evento.EventId);
    }

    // El nombre sale del usuario: el cliente solo manda los datos propios del aviso (p. ej. order_id).
    // Si el cliente lo manda, se respeta lo que mandó.
    private static Dictionary<string, string> ParametrosConNombre(NotificacionDto dto, Destinatario destinatario)
    {
        var parametros = new Dictionary<string, string>(dto.Parametros ?? [], StringComparer.Ordinal);
        parametros.TryAdd(ParametroNombre, destinatario.Nombre);
        return parametros;
    }
}
