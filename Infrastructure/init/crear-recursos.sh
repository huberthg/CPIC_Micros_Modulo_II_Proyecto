#!/bin/bash
# ECommerceGRPC · Clase 3 · se ejecuta solo cuando LocalStack termina de arrancar.
# Crea el tópico SNS, las colas SQS, sus DLQ y las suscripciones (fan-out).
#
#   pedidos-creados (SNS) ──┬──> pedidos-procesar  (SQS) ──(3 fallos)──> pedidos-procesar-dlq
#                           └──> pedidos-notificar (SQS) ──(3 fallos)──> pedidos-notificar-dlq   ← TODO 5
set -euo pipefail
R=us-east-1
CUENTA=000000000000

TOPICO_ARN=$(awslocal sns create-topic --name pedidos-creados --region $R --query TopicArn --output text)

# Igual que en el asincrónico 2: pedidos-procesar con su DLQ (la usará Inventario en la sesión 4).
awslocal sqs create-queue --queue-name pedidos-procesar-dlq --region $R > /dev/null
awslocal sqs create-queue --queue-name pedidos-procesar --region $R \
  --attributes '{"RedrivePolicy":"{\"deadLetterTargetArn\":\"arn:aws:sqs:us-east-1:000000000000:pedidos-procesar-dlq\",\"maxReceiveCount\":\"3\"}"}' > /dev/null

# Nuevo en la Clase 3: la cola de NotificationService y su DLQ.
# VisibilityTimeout = 5: un mensaje recibido y NO borrado vuelve a aparecer a los 5 segundos.
awslocal sqs create-queue --queue-name pedidos-notificar-dlq --region $R > /dev/null
URL_NOTIFICAR=$(awslocal sqs create-queue --queue-name pedidos-notificar --region $R \
  --attributes '{"VisibilityTimeout":"5"}' --query QueueUrl --output text)

awslocal sqs set-queue-attributes --region $R --queue-url "$URL_NOTIFICAR" \
  --attributes '{"RedrivePolicy":"{\"deadLetterTargetArn\":\"arn:aws:sqs:us-east-1:000000000000:pedidos-notificar-dlq\",\"maxReceiveCount\":\"3\"}"}'

# Proyecto final: la cola de envíos de NotificationService y su DLQ.
# El gateway publica aquí cada solicitud de POST /api/v1/notificaciones.
# VisibilityTimeout = 5 y maxReceiveCount = 3: un envío que falla 3 veces pasa a la DLQ.
awslocal sqs create-queue --queue-name notificaciones-enviar-dlq --region $R > /dev/null
awslocal sqs create-queue --queue-name notificaciones-enviar --region $R \
  --attributes '{"VisibilityTimeout":"5","RedrivePolicy":"{\"deadLetterTargetArn\":\"arn:aws:sqs:us-east-1:000000000000:notificaciones-enviar-dlq\",\"maxReceiveCount\":\"3\"}"}' > /dev/null

for COLA in pedidos-procesar pedidos-notificar; do
  awslocal sns subscribe --region $R --topic-arn "$TOPICO_ARN" --protocol sqs \
    --notification-endpoint "arn:aws:sqs:$R:$CUENTA:$COLA" \
    --attributes RawMessageDelivery=true > /dev/null
done

echo "Clase 3 lista: tópico pedidos-creados; colas pedidos-procesar, pedidos-notificar, notificaciones-enviar y sus DLQ"
