using System.Text.Json;
using Amazon.SQS;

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
        var respuesta = await sqs.SendMessageAsync(url, JsonSerializer.Serialize(evento), ct);
        log.LogInformation("Notificación {EventId} en la cola (MessageId SQS {MessageId})",
            evento.EventId, respuesta.MessageId);
    }

    // La URL se pide una vez y se guarda. Si la cola todavía no existe, no se guarda nada y se reintenta.
    private async Task<string> UrlDeLaColaAsync(CancellationToken ct) =>
        _urlCola ??= (await sqs.GetQueueUrlAsync(config["Mensajeria:ColaNotificaciones"]!, ct)).QueueUrl;
}
