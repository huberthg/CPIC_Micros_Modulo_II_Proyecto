namespace TemplateService.gRPC.Plantillas;

public class ParametrosFaltantesException(IReadOnlyList<string> faltantes)
    : Exception($"Faltan parámetros: {string.Join(", ", faltantes)}.")
{
    public IReadOnlyList<string> Faltantes { get; } = faltantes;
}
