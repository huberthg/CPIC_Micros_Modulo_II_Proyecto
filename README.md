# Sistema de Notificaciones Inteligente

Proyecto final de Microservicios II. El servicio recibe solicitudes de notificación por REST y las envía de forma asíncrona, sin perder ninguna: por ejemplo, «avisar al usuario 2, por correo, que su pedido 1001 salió».

## Video

[Demostración del sistema](docs/video-demo.mp4) (4 min 20 s, con narración): los siete requisitos, una solicitud de punta a punta, un fallo que termina en la DLQ, el circuito abierto y el pipeline en verde.

## Integrantes

- William Vargas Morales
- Minor Quesada Grosso
- Hubert Hernandez Gutierrez

## Diagrama

```mermaid
flowchart LR
    C["Cliente REST<br/>Swagger · Postman"] -- "REST · JWT" --> G["ApiGateway.BFF :5000"]
    G -- "gRPC: ¿existe y está activo?" --> U["UserService.gRPC :7002"]
    G -- "gRPC: texto del mensaje" --> T["TemplateService.gRPC :7004"]
    G -- "publica" --> Q[("SQS<br/>notificaciones-enviar")]
    Q --> N["NotificationService :5003<br/>EMAIL · SMS simulados"]
    Q -- "3 fallos" --> D[("DLQ<br/>notificaciones-enviar-dlq")]
    N -- "gRPC: registra cada envío" --> A["AuditService.gRPC :7005"]
```

Además, cada servicio envía sus trazas a **Jaeger** y las métricas a **CloudWatch** (LocalStack), que alimenta el tablero y las alarmas. El sistema conserva el flujo de pedidos del curso (saga con Productos y Pagos).

El gateway responde `202` en cuanto el mensaje queda en la cola; no espera el envío.

## Cómo levantar el sistema

Requisito: Docker Desktop.

```bash
cd Infrastructure
docker compose up -d --build
docker compose ps
```

| Qué | Dirección en su máquina |
|-----|-------------------------|
| Gateway REST y Swagger | `http://localhost:5000/swagger` |
| Tablero de métricas | `http://localhost:5000/tablero` |
| Jaeger (trazas) | `http://localhost:16686` |
| NotificationService (envíos y métricas) | `http://localhost:5003` |
| Usuarios, Plantillas y Auditoría gRPC | `localhost:7002`, `7004`, `7005` |
| Productos, Pedidos y Pagos gRPC | `localhost:7001`, `7003`, `7006` |
| LocalStack (SQS, SNS, CloudWatch) | `http://localhost:4566` |
| Catálogo REST, Usuarios REST, SQL Server | `5001`, `5002`, `1434` |

Para apagar: `docker compose down`.

## Usuarios de prueba

| Correo | Clave | Rol |
|--------|-------|-----|
| `user@example.com` (usuario 2) | `Cliente2026!` | Cliente |
| `admin@example.com` (usuario 1) | `Admin2026!` | Admin |

## Endpoints

En Swagger se pega solo el token en el botón **Authorize**.

### Iniciar sesión

```http
POST http://localhost:5000/api/auth/login
Content-Type: application/json

{ "email": "user@example.com", "clave": "Cliente2026!" }
```

Responde `200` con `token`, `expiraEn` y `rol`.

### Solicitar una notificación

```http
POST http://localhost:5000/api/v1/notificaciones
Authorization: Bearer <token>
Content-Type: application/json

{ "usuarioId": 2, "tipo": "ORDER_SHIPPED", "canal": "EMAIL", "parametros": { "order_id": "1001" } }
```

```http
HTTP/1.1 202 Accepted

{ "id": "3a0053c8-29bd-495f-9fba-1f61cc583244", "estado": "ACEPTADA" }
```

- `tipo`: `ORDER_SHIPPED` u `ORDER_CANCELLED`. Ambos necesitan el parámetro `order_id`; `name` sale del usuario.
- `canal`: `EMAIL` o `SMS`.

| Respuesta | Cuándo |
|-----------|--------|
| `400` | Datos inválidos, falta un parámetro o no hay plantilla para el tipo |
| `401` | Sin token |
| `404` | El destinatario no existe |
| `409` | El destinatario está inactivo |
| `429` | Más de 600 solicitudes por minuto del mismo usuario |
| `503` / `504` | Un servicio interno no responde (ver [Resiliencia](#resiliencia)) |

### Consultar envíos y métricas

| Endpoint (puerto 5003) | Devuelve |
|------------------------|----------|
| `GET /envios` | Lo que ya salió por EMAIL y SMS |
| `GET /metricas/notificaciones` | Enviadas, fallidas, reintentos y duplicadas; latencia (promedio, P50, P95, máximo) por tipo; tasa de éxito por canal |
| `POST /metricas/notificaciones/reiniciar` | Pone las métricas en cero |
| `POST /simulacion/canal-caido?canal=SMS&activo=true` | Hace fallar un canal, para probar los reintentos y la DLQ |

```http
GET http://localhost:5003/metricas/notificaciones
```

El gateway publica además sus métricas REST y gRPC en `GET http://localhost:5000/metricas/protocolos`.

El gateway conserva los endpoints de productos, usuarios y pedidos del código base; se ven en Swagger.

### Salud

| Endpoint (puerto 5000) | Devuelve |
|------------------------|----------|
| `GET /health/live` | El gateway está vivo |
| `GET /health/ready` | Estado de Productos, Usuarios, Pedidos y Plantillas; `503` si alguno no responde |

### Pedidos (saga)

`POST /api/v1/pedidos` responde `202`; la saga reserva el stock en Productos y cobra en Pagos, y compensa si el pago se rechaza. El estado se consulta en `GET /api/v1/pedidos/{id}`.

```http
POST http://localhost:5000/api/v1/pedidos
Authorization: Bearer <token>
Content-Type: application/json

{ "lineas": [ { "productoId": 1, "cantidad": 1 } ] }
```

## Contratos gRPC

| Contrato | Servicio |
|----------|----------|
| [`user.proto`](UserService.gRPC/Protos/user.proto) | Usuarios (del curso) |
| [`plantillas.proto`](TemplateService.gRPC/Protos/plantillas.proto) | Plantillas |
| [`auditoria.proto`](AuditService.gRPC/Protos/auditoria.proto) | Auditoría |
| [`product.proto`](ProductService.gRPC/Protos/product.proto) · [`order.proto`](OrderService.gRPC/Protos/order.proto) · [`payment.proto`](PaymentService.gRPC/Protos/payment.proto) | Productos, Pedidos y Pagos |

## Observabilidad

El [reporte de métricas](REPORTE_METRICAS.md) muestra la carga de prueba, la latencia P95 por tipo y la mejora aplicada.

- **Trazas:** en Jaeger, servicio `gateway`, una solicitud de notificación es **una sola traza** que cruza la cola: gateway → usuarios → plantillas → notificaciones → auditoría.
- **Tablero:** enviadas, fallidas, P95 por tipo y tasa de éxito por canal, más los pedidos. Los valores son por ventana de 10 s; los acumulados están en `GET /metricas/notificaciones`.
- **Alarmas** ([plantilla de CloudFormation](Infrastructure/cloudformation/observabilidad.yml)): dos SLO de notificaciones (99 % se envían; 95 % en menos de 500 ms) y una de pedidos cancelados.

```bash
docker exec notif-localstack awslocal cloudwatch describe-alarms --query "MetricAlarms[].[AlarmName,StateValue]" --output table
```

## DLQ e idempotencia

- La cola `notificaciones-enviar` tiene `maxReceiveCount = 3`. Si el canal falla las tres veces, el envío se audita como fallido y SQS mueve el mensaje a `notificaciones-enviar-dlq`.
- Cada solicitud lleva un id de evento. Un mensaje repetido se borra sin enviarse; Auditoría también es idempotente por ese id.

Las carpetas 3 y 4 de la colección de Postman demuestran ambos casos.

## Resiliencia

`GET /metricas/resiliencia` muestra intentos, reintentos y estado de cada circuito. Todas las llamadas gRPC tienen timeout por intento, reintentos con backoff exponencial y circuit breaker. Los valores se ajustan en la sección `Resiliencia` de `appsettings.json`. Las operaciones que escriben datos solo se reintentan si no hubo conexión.

Para verlo, con el sistema arriba y desde `Infrastructure`:

```bash
docker compose stop template-grpc
# POST /api/v1/notificaciones: la primera solicitud tarda unos 7 s (504);
# con el circuito ya abierto responde 503 en milisegundos.
docker compose logs gateway
docker compose start template-grpc
# Pasados 15 s el circuito deja pasar una llamada de prueba y se cierra.
```

## Pruebas

### Colección de Postman

Importar [`Postman/Notificaciones.postman_collection.json`](Postman/Notificaciones.postman_collection.json) y usar **Run collection** (completa y en orden). Desde consola, con Node.js:

```bash
npx newman run Postman/Notificaciones.postman_collection.json
```

### Pruebas automáticas

Con el SDK de .NET 10:

```bash
dotnet test Notificaciones.Tests/Notificaciones.Tests.csproj
```

### Carga

Con PowerShell 7 y el sistema arriba, envía 100 solicitudes seguidas y muestra las métricas:

```powershell
./Probar-Carga.ps1
```

## Más pruebas y despliegue

Con PowerShell 7, desde la raíz y con el sistema arriba:

| Script | Qué hace |
|--------|----------|
| `Probar-Gateway.ps1` · `Probar-Mensajeria.ps1` · `Probar-Resiliencia.ps1` | Autoverificaciones del curso |
| `Generar-Carga.ps1` · `Medir-Latencia.ps1` | Carga y latencia de pedidos, para ver el tablero y las alarmas |
| `Ver-Trazas.py` | Lista las trazas recientes en la terminal |
| `Recorrido-Video.ps1` | Recorre todo el sistema paso a paso, con pausas para capturar pantallas o grabar el video |
| `Despliegue/Desplegar-BlueGreen.ps1` | Blue-Green del servicio de Pagos, con rollback |

Para el Blue-Green, primero se libera el puerto 5004:

```powershell
docker compose -f Infrastructure/docker-compose.yml stop payment-grpc
docker build -t ecommerce-grpc/pagos:v1 PaymentService.gRPC
./Despliegue/Desplegar-BlueGreen.ps1 -Imagen ecommerce-grpc/pagos:v1
./Despliegue/Apagar-BlueGreen.ps1
```

## Pipeline

[GitHub Actions](.github/workflows/ci.yml) compila la solución y ejecuta las pruebas. En `main` publica además en `ghcr.io/huberthg` las imágenes `notificaciones-api-gateway`, `notificaciones-template-grpc`, `notificaciones-audit-grpc`, `notificaciones-notification-service` y `notificaciones-payment-grpc`.

## Código base

Parte del kit de la Clase 6 del curso (elaborado por Jairo Alberto Zúñiga Gómez), de donde vienen la saga, Pagos, Jaeger, el tablero, las alarmas y el despliegue Blue-Green. Se adaptó para que cubran el sistema de notificaciones.

## Límites conocidos

- Plantillas, auditoría, control de duplicados y métricas viven en memoria: se pierden al reiniciar el servicio.
- Los canales EMAIL y SMS son simulados.
- La DLQ de notificaciones no tiene reproceso automático.
