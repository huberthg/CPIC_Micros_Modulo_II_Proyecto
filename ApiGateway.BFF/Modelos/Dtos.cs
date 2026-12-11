using System.ComponentModel.DataAnnotations;

namespace ApiGateway.BFF.Modelos;

// Lo que ve el cliente REST. No es el mensaje gRPC: el gateway transforma uno en otro (Mapeos.cs).

public record LoginDto(string Email, string Clave);

public record TokenDto(string Token, DateTime ExpiraEn, string Rol);

public class ProductoDto
{
    public int Id { get; init; }
    public string Nombre { get; init; } = "";
    public string? Descripcion { get; init; }
    public decimal? Precio { get; init; }
    public string? Categoria { get; init; }
    public int? Stock { get; init; }
    public bool? Disponible { get; init; }
}

public record ActualizarStockDto(int Cantidad);

public record UsuarioDto(int Id, string Email, string NombreCompleto, bool Activo, DateTime CreadoEl);

public record LineaPedidoDto(int ProductoId, int Cantidad);

public record PedidoDto(List<LineaPedidoDto> Lineas);

public record ValidacionPedidoDto(bool Valido, List<string> Problemas, decimal Total);

// Clase 3: respuesta de POST /api/v1/pedidos. 202 = aceptado: la notificación llega después, por mensajería.
public record PedidoCreadoDto(int PedidoId, decimal Total, string EventoId, string Estado);

// Proyecto final (R1): lo que manda el cliente en POST /api/v1/notificaciones.
// Parametros trae solo los datos propios del aviso (p. ej. order_id); «name» sale del usuario.
public record NotificacionDto(
    [Range(1, int.MaxValue, ErrorMessage = "usuarioId debe ser mayor que cero.")] int UsuarioId,
    [Required(AllowEmptyStrings = false)] string Tipo,
    [Required, RegularExpression("(?i)^(EMAIL|SMS)$", ErrorMessage = "canal debe ser EMAIL o SMS.")] string Canal,
    Dictionary<string, string>? Parametros);

// 202 = aceptada: el envío ocurre después, por mensajería. El id sirve para buscarla en Auditoría.
public record NotificacionAceptadaDto(string Id, string Estado);

// Clase 4: respuesta de GET /api/v1/pedidos/{id}. Estado = PENDIENTE, CONFIRMADO o CANCELADO.
public record EstadoPedidoDto(int PedidoId, string Estado, decimal Total, List<string> Pasos);
