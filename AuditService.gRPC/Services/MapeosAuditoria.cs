using AuditService.gRPC.Auditoria;
using ECommerceGRPC.Audit;

namespace AuditService.gRPC.Services;

public static class MapeosAuditoria
{
    public static DeliveryReply ADelivery(this RegistroAuditoria r, bool yaExistia) => new()
    {
        AuditId = r.AuditId,
        EventId = r.EventId,
        UserId = r.UserId,
        Type = r.Type,
        Channel = r.Channel,
        Result = r.Result,
        Attempts = r.Attempts,
        Detail = r.Detail,
        RecordedAt = r.RecordedAt.ToString("O"),   // ISO 8601 UTC, como en user.proto
        AlreadyExisted = yaExistia,
    };
}
