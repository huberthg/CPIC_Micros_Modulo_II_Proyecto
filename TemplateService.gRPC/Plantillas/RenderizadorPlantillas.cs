using System.Text.RegularExpressions;

namespace TemplateService.gRPC.Plantillas;

// Reemplaza los marcadores {nombre} por sus valores. Solo se exigen los parámetros que
// el molde usa: los que sobran se ignoran. Un valor vacío cuenta como faltante.
public static partial class RenderizadorPlantillas
{
    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Marcador();

    public static Plantilla Renderizar(Plantilla molde, IReadOnlyDictionary<string, string> parametros)
    {
        var faltantes = MarcadoresDe(molde)
            .Where(nombre => !parametros.TryGetValue(nombre, out var valor) || string.IsNullOrWhiteSpace(valor))
            .ToList();
        if (faltantes.Count > 0)
            throw new ParametrosFaltantesException(faltantes);

        return new Plantilla(Reemplazar(molde.Asunto, parametros), Reemplazar(molde.Cuerpo, parametros));
    }

    private static IEnumerable<string> MarcadoresDe(Plantilla molde) =>
        Marcador().Matches($"{molde.Asunto} {molde.Cuerpo}")
            .Select(m => m.Groups[1].Value)
            .Distinct();

    private static string Reemplazar(string texto, IReadOnlyDictionary<string, string> parametros) =>
        Marcador().Replace(texto, m => parametros[m.Groups[1].Value]);
}
