using System.Collections.Concurrent;

namespace AuditService.gRPC.Auditoria;

// Los registros viven en memoria y se pierden si el servicio se reinicia (mismo límite que
// ControlDuplicados de NotificationService). En producción irían en una tabla con EventId único.
public class RepositorioAuditoriaEnMemoria : IRepositorioAuditoria
{
    private readonly ConcurrentDictionary<string, RegistroAuditoria> _porEvento = new();
    private long _ultimaSecuencia;

    public ResultadoRegistro Registrar(RegistroAuditoria nuevo)
    {
        var candidato = nuevo with { Secuencia = Interlocked.Increment(ref _ultimaSecuencia) };
        var guardado = _porEvento.GetOrAdd(candidato.EventId, candidato);
        return new ResultadoRegistro(guardado, YaExistia: !ReferenceEquals(guardado, candidato));
    }

    public IReadOnlyList<RegistroAuditoria> Listar(string? eventId)
    {
        if (string.IsNullOrEmpty(eventId))
            return _porEvento.Values.OrderBy(r => r.Secuencia).ToList();

        return _porEvento.TryGetValue(eventId, out var registro) ? [registro] : [];
    }
}
