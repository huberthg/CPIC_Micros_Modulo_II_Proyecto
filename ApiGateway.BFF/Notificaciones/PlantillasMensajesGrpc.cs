using ECommerceGRPC.Templates;
using Grpc.Core;

namespace ApiGateway.BFF.Notificaciones;

public class PlantillasMensajesGrpc(TemplateService.TemplateServiceClient cliente) : IPlantillasMensajes
{
    public async Task<TextoMensaje> ArmarAsync(
        string tipo, string canal, IReadOnlyDictionary<string, string> parametros, CancellationToken ct)
    {
        var request = new RenderTemplateRequest { Type = tipo, Channel = canal };
        foreach (var (nombre, valor) in parametros)
            request.Parameters[nombre] = valor;

        try
        {
            var reply = await cliente.RenderTemplateAsync(request, cancellationToken: ct);
            return new TextoMensaje(reply.Subject, reply.Body);
        }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.NotFound or StatusCode.InvalidArgument)
        {
            throw new PlantillaInvalidaException(ex.Status.Detail);
        }
    }
}
