namespace TemplateService.gRPC.Plantillas;

public interface ICatalogoPlantillas
{
    // Devuelve null si no existe plantilla para esa combinación de tipo y canal.
    Plantilla? Buscar(string tipo, string canal);
}
