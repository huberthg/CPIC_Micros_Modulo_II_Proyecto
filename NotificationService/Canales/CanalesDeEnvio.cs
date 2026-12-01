namespace NotificationService.Canales;

// Busca el canal por nombre (sin distinguir mayúsculas).
public class CanalesDeEnvio(IEnumerable<ICanalEnvio> canales)
{
    private readonly Dictionary<string, ICanalEnvio> _porNombre =
        canales.ToDictionary(c => c.Nombre, StringComparer.OrdinalIgnoreCase);

    public ICanalEnvio? Buscar(string nombre) => _porNombre.GetValueOrDefault(nombre);

    // Enciende o apaga la simulación de «canal caído». Devuelve false si el canal no existe o no es simulado.
    public bool Simular(string nombre, bool caido)
    {
        if (Buscar(nombre) is not CanalSimulado simulado) return false;
        simulado.Caido = caido;
        return true;
    }
}
