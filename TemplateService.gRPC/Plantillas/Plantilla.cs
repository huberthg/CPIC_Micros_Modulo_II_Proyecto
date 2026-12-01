namespace TemplateService.gRPC.Plantillas;

// Molde de un mensaje: puede traer marcadores {nombre} que se reemplazan al renderizar.
// El asunto va vacío en los canales que no lo usan (SMS).
public record Plantilla(string Asunto, string Cuerpo);
