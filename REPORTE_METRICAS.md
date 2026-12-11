# Reporte de métricas · Sistema de Notificaciones Inteligente

William Vargas Morales · Minor Quesada Grosso · Hubert Hernandez Gutierrez · 11-dic-2026

## Carga utilizada

`./Probar-Carga.ps1`: 100 solicitudes seguidas a `POST /api/v1/notificaciones`, repartidas entre 2 tipos y 2 canales (25 por combinación), con el sistema completo en Docker local, SQS y CloudWatch en LocalStack y canales simulados. Antes se envió una carga de calentamiento. Se midió dos veces: con todo funcionando y con el canal SMS caído (`-CanalCaido SMS`).

## Métricas

| Escenario | Aceptadas (202) | Enviadas | Fallidas | Reintentos | Duplicadas | De punta a punta |
|---|---|---|---|---|---|---|
| Normal | 100 en 4 s | 100 | 0 | 0 | 0 | 6,1 s |
| SMS caído | 100 en 3 s | 50 | 50 | 100 | 0 | 15,3 s |

**Latencia por tipo** (ms, desde que el gateway acepta hasta que el canal envía; solo envíos exitosos):

| Escenario | Tipo | Enviadas / fallidas | Promedio | P50 | **P95** | Máximo |
|---|---|---|---|---|---|---|
| Normal | ORDER_SHIPPED | 50 / 0 | 19,1 | 15,2 | **34,7** | 104,6 |
| Normal | ORDER_CANCELLED | 50 / 0 | 18,7 | 17,0 | **29,5** | 36,2 |
| SMS caído | ORDER_SHIPPED | 25 / 25 | 17,0 | 15,4 | **37,5** | 46,9 |
| SMS caído | ORDER_CANCELLED | 25 / 25 | 16,2 | 14,3 | **32,8** | 33,9 |

**Tasa de éxito por canal:** normal, EMAIL 100 % y SMS 100 %; con SMS caído, EMAIL 100 % y SMS 0 %. La falla de un canal no afectó al otro: cada mensaje fallido se intentó 3 veces y pasó a la DLQ.

## Mejora aplicada: timeout, reintentos y circuit breaker en las llamadas gRPC

**Problema.** Si el servicio de Plantillas quedaba colgado (`docker pause`), el gateway esperaba sin límite y la solicitud nunca respondía.

**Cambio.** Timeout de 2 s por intento, 2 reintentos con backoff exponencial y circuit breaker que se abre 15 s.

| Con Plantillas colgado | Antes (9-dic, commit `577bdec`) | Después (11-dic) |
|---|---|---|
| Primera solicitud | sin respuesta a los 60 s (límite del cliente) | 504 en 7,1 s |
| Segunda | sin respuesta a los 60 s | 503 en 5,4 s (aquí se abre el circuito) |
| Siguientes | sin respuesta a los 60 s | 503 en 12 a 16 ms |
| Al recuperarse el servicio | | 202 en 27 a 35 ms, pasados los 15 s |

Sin fallas la respuesta del `POST` se mantuvo en el mismo orden (P95 de 31,7 ms antes, 20 solicitudes; 18,9 a 25,3 ms después, 10 solicitudes). El costo está en las primeras solicitudes de una caída, que esperan los reintentos antes de que el circuito se abra.

## Evidencia

[Tablero](docs/tablero.png) con la carga de SMS caído (alarma del SLO de envío activada) · [Traza en Jaeger](docs/traza.png) de una solicitud que cruza la cola · [Salidas de las mediciones](docs/evidencia/). El tablero calcula por ventanas de 10 s, por lo que sus valores difieren de los acumulados de las tablas, que salen de `GET /metricas/notificaciones`.
