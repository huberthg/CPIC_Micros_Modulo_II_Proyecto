namespace ApiGateway.BFF.Notificaciones;

// Texto final del mensaje, sin marcadores pendientes. El asunto va vacío en los canales que no lo usan (SMS).
public record TextoMensaje(string Asunto, string Cuerpo);

// El tipo o el canal no tienen plantilla, o faltan parámetros: es un error del cliente (HTTP 400).
public class PlantillaInvalidaException(string detalle) : Exception(detalle);

public interface IPlantillasMensajes
{
    // Lanza PlantillaInvalidaException si la plantilla no existe o faltan parámetros.
    // Si el servicio de Plantillas no responde, la excepción sube tal cual (503).
    Task<TextoMensaje> ArmarAsync(string tipo, string canal, IReadOnlyDictionary<string, string> parametros, CancellationToken ct);
}
