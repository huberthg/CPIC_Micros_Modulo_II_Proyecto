using ECommerceGRPC.Templates;
using Grpc.Core;
using TemplateService.gRPC.Plantillas;

namespace TemplateService.gRPC.Services;

public class TemplateGrpcService(ICatalogoPlantillas catalogo, ILogger<TemplateGrpcService> log)
    : ECommerceGRPC.Templates.TemplateService.TemplateServiceBase
{
    public override Task<TemplateReply> RenderTemplate(RenderTemplateRequest request, ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.Type) || string.IsNullOrWhiteSpace(request.Channel))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "type y channel son obligatorios."));

        var molde = catalogo.Buscar(request.Type, request.Channel)
            ?? throw new RpcException(new Status(StatusCode.NotFound,
                $"No existe plantilla para {request.Type} por {request.Channel}."));

        try
        {
            var texto = RenderizadorPlantillas.Renderizar(molde, request.Parameters);
            log.LogInformation("Plantilla {Tipo}/{Canal} armada.", request.Type, request.Channel);
            return Task.FromResult(new TemplateReply { Subject = texto.Asunto, Body = texto.Cuerpo });
        }
        catch (ParametrosFaltantesException ex)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, ex.Message));
        }
    }
}
