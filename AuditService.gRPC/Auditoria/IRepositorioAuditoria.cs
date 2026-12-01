namespace AuditService.gRPC.Auditoria;

public interface IRepositorioAuditoria
{
    // Idempotente por EventId: si ya hay un registro con ese EventId devuelve el existente y no crea otro.
    ResultadoRegistro Registrar(RegistroAuditoria nuevo);

    // EventId vacío o nulo lista todos, en orden de llegada.
    IReadOnlyList<RegistroAuditoria> Listar(string? eventId);
}
