using System.Diagnostics;
using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using ApiGateway.BFF.Observabilidad;

namespace ApiGateway.BFF.Mensajeria;

// Deja la notificación en la cola SQS «notificaciones-enviar». Responde en cuanto SQS la recibe:
// el envío real lo hace NotificationService después.
public class PublicadorNotificacionesSqs(
    IAmazonSQS sqs,
    IConfiguration config,
    ILogger<PublicadorNotificacionesSqs> log) : IPublicadorNotificaciones
{
    private string? _urlCola;

    public async Task PublicarAsync(NotificacionEnviar evento, CancellationToken ct)
    {
        var url = await UrlDeLaColaAsync(ct);
        using var span = Telemetria.Actividades.StartActivity("SQS publicar notificaciones-enviar", ActivityKind.Producer);
        span?.SetTag("messaging.system", "aws_sqs");
        span?.SetTag("notificacion.id", evento.EventId);
        var respuesta = await sqs.SendMessageAsync(new SendMessageRequest
        {
            QueueUrl = url,
            MessageBody = JsonSerializer.Serialize(evento),
            MessageAttributes = PropagacionTraza.AtributosCon(span),
        }, ct);
        log.LogInformation("Notificación {EventId} en la cola (MessageId SQS {MessageId})",
            evento.EventId, respuesta.MessageId);
    }

    // La URL se pide una vez y se guarda. Si la cola todavía no existe, no se guarda nada y se reintenta.
    private async Task<string> UrlDeLaColaAsync(CancellationToken ct) =>
        _urlCola ??= (await sqs.GetQueueUrlAsync(config["Mensajeria:ColaNotificaciones"]!, ct)).QueueUrl;
}
