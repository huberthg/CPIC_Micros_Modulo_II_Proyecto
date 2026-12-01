namespace ApiGateway.BFF.Notificaciones;

public record Destinatario(int Id, string Email, string Nombre, bool Activo);

public interface IDirectorioUsuarios
{
    // Devuelve null si el usuario no existe. Si Usuarios no responde, la excepción sube tal cual (503).
    Task<Destinatario?> BuscarAsync(int usuarioId, CancellationToken ct);
}
