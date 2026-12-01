using ECommerceGRPC.Audit;

namespace AuditService.gRPC.Auditoria;

// Una fila del «libro» de auditoría: el resultado final de un envío.
// Secuencia la asigna el repositorio y sirve para listar en orden de llegada.
public record RegistroAuditoria(
    string AuditId,
    string EventId,
    int UserId,
    string Type,
    string Channel,
    DeliveryResult Result,
    int Attempts,
    string Detail,
    DateTime RecordedAt,
    long Secuencia = 0);

public record ResultadoRegistro(RegistroAuditoria Registro, bool YaExistia);
