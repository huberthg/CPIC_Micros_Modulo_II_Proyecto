using System.Diagnostics;
using Amazon.SQS.Model;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;

namespace ApiGateway.BFF.Observabilidad;

// Un mensaje de SQS no es una llamada: para que la traza cruce la cola hay que copiar el «traceparent»
// en los atributos del mensaje. NotificationService lo lee al consumir.
public static class PropagacionTraza
{
    public static Dictionary<string, MessageAttributeValue> AtributosCon(Activity? span)
    {
        var atributos = new Dictionary<string, MessageAttributeValue>();
        if (span is null) return atributos;

        Propagators.DefaultTextMapPropagator.Inject(new PropagationContext(span.Context, Baggage.Current), atributos,
            (destino, clave, valor) => destino[clave] = new MessageAttributeValue { DataType = "String", StringValue = valor });
        return atributos;
    }
}
