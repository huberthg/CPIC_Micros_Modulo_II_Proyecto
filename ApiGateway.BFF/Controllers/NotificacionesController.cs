using ApiGateway.BFF.Modelos;
using ApiGateway.BFF.Notificaciones;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ApiGateway.BFF.Controllers;

// Proyecto final (R1): recibe la solicitud por REST y la deja en la cola; el envío es asíncrono.
[ApiController]
[Route("api/v1/notificaciones")]
[Authorize]
public class NotificacionesController(ServicioNotificaciones notificaciones) : ControllerBase
{
    /// <summary>Pide el envío de una notificación a un usuario, por correo o SMS.</summary>
    /// <remarks>
    /// El gateway valida que el destinatario exista y esté activo, arma el texto con la plantilla del tipo
    /// y deja el envío en la cola. Responde 202 con un id sin esperar a que se envíe.
    /// Ejemplo: avisar al usuario 2, por correo, que su pedido 1001 salió:
    /// <c>{ "usuarioId": 2, "tipo": "ORDER_SHIPPED", "canal": "EMAIL", "parametros": { "order_id": "1001" } }</c>
    /// Tipos: ORDER_SHIPPED y ORDER_CANCELLED. Canales: EMAIL y SMS. El parámetro <c>name</c> sale del usuario.
    /// </remarks>
    [HttpPost]
    [EnableRateLimiting("notificaciones")]
    [ProducesResponseType<NotificacionAceptadaDto>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<NotificacionAceptadaDto>> Solicitar(NotificacionDto dto, CancellationToken ct)
    {
        var resultado = await notificaciones.SolicitarAsync(dto, ct);

        if (resultado.EsAceptada)
            return Accepted(new NotificacionAceptadaDto(resultado.EventId!, EstadoAceptada));

        return Problem(detail: resultado.Detalle, statusCode: resultado.CodigoHttp,
            title: "La notificación no se pudo aceptar.");
    }

    private const string EstadoAceptada = "ACEPTADA";
}
