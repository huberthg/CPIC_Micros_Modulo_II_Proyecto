using ECommerceGRPC.Templates;
using Grpc.Core;

namespace TemplateService.gRPC.Services;

// Esqueleto: el contrato ya compila y se publica; la lógica de RenderTemplate llega en la fase 1.
public class TemplateGrpcService : ECommerceGRPC.Templates.TemplateService.TemplateServiceBase
{
    public override Task<TemplateReply> RenderTemplate(RenderTemplateRequest request, ServerCallContext context) =>
        throw new RpcException(new Status(StatusCode.Unimplemented, "RenderTemplate todavía no está implementado."));
}
