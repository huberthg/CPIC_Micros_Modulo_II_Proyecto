using ECommerceGRPC.Audit;
using Grpc.Core;

namespace AuditService.gRPC.Services;

// Esqueleto: el contrato ya compila y se publica; la lógica llega en la fase 1.
public class AuditGrpcService : ECommerceGRPC.Audit.AuditService.AuditServiceBase
{
    public override Task<DeliveryReply> RecordDelivery(RecordDeliveryRequest request, ServerCallContext context) =>
        throw new RpcException(new Status(StatusCode.Unimplemented, "RecordDelivery todavía no está implementado."));

    public override Task ListDeliveries(ListDeliveriesRequest request, IServerStreamWriter<DeliveryReply> responseStream, ServerCallContext context) =>
        throw new RpcException(new Status(StatusCode.Unimplemented, "ListDeliveries todavía no está implementado."));
}
