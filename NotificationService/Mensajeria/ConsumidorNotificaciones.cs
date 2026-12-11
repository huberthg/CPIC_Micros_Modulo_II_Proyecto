using Amazon.SQS;
using Amazon.SQS.Model;
using NotificationService.Notificaciones;
using NotificationService.Observabilidad;

namespace NotificationService.Mensajeria;

// Consumidor de la cola «notificaciones-enviar» (la que llena el gateway con POST /api/v1/notificaciones).
// Solo hace la parte de SQS: recibir, entregar cada mensaje al ProcesadorNotificaciones y borrar si corresponde.
// Si un mensaje falla y no se borra, SQS lo vuelve a mostrar cuando vence el visibility timeout;
// tras maxReceiveCount recepciones, la redrive policy lo manda a la DLQ.
public class ConsumidorNotificaciones(
    IAmazonSQS sqs,
    IConfiguration config,
    ProcesadorNotificaciones procesador,
    ILogger<ConsumidorNotificaciones> log) : BackgroundService
{
    private const int PausaTrasErrorMs = 5000;

    // El mensaje recibido queda oculto este tiempo. Cubre los reintentos hacia Auditoría y, si está caída,
    // separa las 3 entregas: con los 5 s de la cola se agotaban en unos 15 s y el envío terminaba sin auditar.
    private const int SegundosOcultoAlRecibir = 30;

    // Si el que falla es el canal (R4), se vuelve a intentar pronto.
    private const int SegundosAntesDeReintentarCanal = 5;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        string url = await EsperarCola(config["Mensajeria:ColaEnviar"]!, ct);
        log.LogInformation("Escuchando la cola {Url}", url);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                foreach (var mensaje in await Recibir(url, ct))
                {
                    // El span cuelga de la solicitud REST original: el traceparent viaja en el mensaje.
                    using var span = PropagacionTraza.IniciarConsumo(
                        "Enviar notificaciones-enviar", mensaje, PropagacionTraza.Activa(config));
                    await Procesar(url, mensaje, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                log.LogError("No se pudo leer la cola: {Error}. Reintento en 5 s.", ex.Message);
                await Task.Delay(PausaTrasErrorMs, ct);
            }
        }
    }

    // Long polling: la llamada espera hasta 20 s a que llegue algo, en vez de responder vacía al instante.
    private async Task<List<Message>> Recibir(string url, CancellationToken ct)
    {
        var respuesta = await sqs.ReceiveMessageAsync(new ReceiveMessageRequest
        {
            QueueUrl = url,
            MaxNumberOfMessages = 10,
            WaitTimeSeconds = 20,
            VisibilityTimeout = SegundosOcultoAlRecibir,
            MessageSystemAttributeNames = ["ApproximateReceiveCount"],
            MessageAttributeNames = ["All"],
        }, ct);
        return respuesta.Messages ?? [];
    }

    private async Task Procesar(string url, Message mensaje, CancellationToken ct)
    {
        int intento = mensaje.Attributes is not null && mensaje.Attributes.TryGetValue("ApproximateReceiveCount", out var c)
            ? int.Parse(c) : 1;

        try
        {
            if (await procesador.ProcesarAsync(mensaje.Body, intento, ct))
                await sqs.DeleteMessageAsync(url, mensaje.ReceiptHandle, ct);
            else
                await sqs.ChangeMessageVisibilityAsync(url, mensaje.ReceiptHandle, SegundosAntesDeReintentarCanal, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Por ejemplo, Auditoría no responde: el mensaje no se borra y SQS lo reentrega. Un mensaje no frena a los demás.
            log.LogError("El mensaje {MessageId} falló (intento {Intento}): {Error}. No se borra.",
                mensaje.MessageId, intento, ex.Message);
        }
    }

    // LocalStack crea las colas al arrancar: si el servicio llega antes, espera.
    private async Task<string> EsperarCola(string nombre, CancellationToken ct)
    {
        while (true)
        {
            try { return (await sqs.GetQueueUrlAsync(nombre, ct)).QueueUrl; }
            catch (Exception ex) when (ex is QueueDoesNotExistException or HttpRequestException or Amazon.Runtime.AmazonServiceException)
            {
                log.LogWarning("La cola {Cola} todavía no existe o LocalStack no responde; reintento en 3 s.", nombre);
                await Task.Delay(3000, ct);
            }
        }
    }
}
