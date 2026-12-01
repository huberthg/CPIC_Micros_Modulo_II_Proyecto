namespace TemplateService.gRPC.Plantillas;

// Moldes guardados en memoria: para el curso no hace falta base de datos.
// Tipo y canal se comparan sin distinguir mayúsculas.
public class CatalogoPlantillasEnMemoria : ICatalogoPlantillas
{
    private readonly Dictionary<(string Tipo, string Canal), Plantilla> _plantillas =
        new(new ClaveSinMayusculas())
        {
            [("ORDER_SHIPPED", "EMAIL")] = new(
                "Tu pedido {order_id} va en camino",
                "Hola {name}, tu pedido {order_id} ya salió. Te avisaremos cuando llegue."),
            [("ORDER_SHIPPED", "SMS")] = new(
                "",
                "Pedido {order_id} en camino, {name}."),
            [("ORDER_CANCELLED", "EMAIL")] = new(
                "Pedido {order_id} cancelado",
                "Hola {name}, tu pedido {order_id} fue cancelado."),
            [("ORDER_CANCELLED", "SMS")] = new(
                "",
                "Pedido {order_id} cancelado."),
        };

    public Plantilla? Buscar(string tipo, string canal) =>
        _plantillas.GetValueOrDefault((tipo, canal));

    private sealed class ClaveSinMayusculas : IEqualityComparer<(string Tipo, string Canal)>
    {
        public bool Equals((string Tipo, string Canal) a, (string Tipo, string Canal) b) =>
            string.Equals(a.Tipo, b.Tipo, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.Canal, b.Canal, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Tipo, string Canal) clave) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(clave.Tipo),
                StringComparer.OrdinalIgnoreCase.GetHashCode(clave.Canal));
    }
}
