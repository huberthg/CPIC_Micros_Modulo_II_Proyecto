using ECommerceGRPC.Users;
using Grpc.Core;

namespace ApiGateway.BFF.Notificaciones;

public class DirectorioUsuariosGrpc(UserService.UserServiceClient cliente) : IDirectorioUsuarios
{
    public async Task<Destinatario?> BuscarAsync(int usuarioId, CancellationToken ct)
    {
        try
        {
            var usuario = await cliente.GetUserAsync(new GetUserRequest { Id = usuarioId }, cancellationToken: ct);
            return new Destinatario(usuario.Id, usuario.Email, usuario.Name, usuario.IsActive);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
    }
}
