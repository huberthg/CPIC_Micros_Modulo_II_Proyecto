using System.Collections.Concurrent;

namespace NotificationService.Canales;

public record EnvioRealizado(
    string EventId, int UserId, string Canal, string Destino, string Asunto, string Cuerpo, DateTime EnviadoEl);

// «Bandeja de salida» de los canales simulados, con una entrada por EventId.
// Sirve para ver qué se envió (GET /envios) y para no reenviar un mensaje que ya salió,
// por ejemplo si el envío funcionó pero falló el registro en Auditoría y SQS vuelve a entregar el mensaje.
// Vive en memoria y se pierde al reiniciar (mismo límite que ControlDuplicados).
public class RegistroEnvios
{
    private readonly ConcurrentDictionary<string, EnvioRealizado> _envios = new();

    // Devuelve false si ya había un envío con ese EventId.
    public bool Registrar(EnvioRealizado envio) => _envios.TryAdd(envio.EventId, envio);

    public IReadOnlyList<EnvioRealizado> Todos() => _envios.Values.OrderBy(e => e.EnviadoEl).ToList();
}
