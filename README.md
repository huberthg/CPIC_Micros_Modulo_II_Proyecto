# Sistema de Notificaciones Inteligente

Proyecto final de Microservicios II. El servicio recibe solicitudes de notificación por REST y las envía de forma asíncrona, sin perder ninguna: por ejemplo, «avisar al usuario 2, por correo, que su pedido 1001 salió».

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

El gateway responde `202` en cuanto el mensaje queda en la cola; no espera el envío.

## Cómo levantar el sistema

Requisito: Docker Desktop.

```bash
cd Infrastructure
docker compose up -d --build
docker compose ps
```

| Servicio | Dirección en su máquina |
|----------|-------------------------|
| Gateway REST y Swagger | `http://localhost:5000/swagger` |
| NotificationService (envíos y métricas) | `http://localhost:5003` |
| Usuarios gRPC | `localhost:7002` |
| Plantillas gRPC | `localhost:7004` |
| Auditoría gRPC | `localhost:7005` |
| LocalStack (SQS) | `http://localhost:4566` |

El kit del curso levanta además Productos (7001), Pedidos (7003), Catálogo REST (5001), Usuarios REST (5002) y SQL Server (1434). Para apagar: `docker compose down`.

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

## Contratos gRPC

| Contrato | Servicio |
|----------|----------|
| [`user.proto`](UserService.gRPC/Protos/user.proto) | Usuarios (del curso) |
| [`plantillas.proto`](TemplateService.gRPC/Protos/plantillas.proto) | Plantillas |
| [`auditoria.proto`](AuditService.gRPC/Protos/auditoria.proto) | Auditoría |

## DLQ e idempotencia

- La cola `notificaciones-enviar` tiene `maxReceiveCount = 3`. Si el canal falla las tres veces, el envío se audita como fallido y SQS mueve el mensaje a `notificaciones-enviar-dlq`.
- Cada solicitud lleva un id de evento. Un mensaje repetido se borra sin enviarse; Auditoría también es idempotente por ese id.

Las carpetas 3 y 4 de la colección de Postman demuestran ambos casos.

## Resiliencia

Todas las llamadas gRPC tienen timeout por intento, reintentos con backoff exponencial y circuit breaker. Los valores se ajustan en la sección `Resiliencia` de `appsettings.json`. Las operaciones que escriben datos solo se reintentan si no hubo conexión.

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

## Pipeline

[GitHub Actions](.github/workflows/ci.yml) compila la solución y ejecuta las pruebas. En `main` publica además en `ghcr.io/huberthg` las imágenes `notificaciones-api-gateway`, `notificaciones-template-grpc`, `notificaciones-audit-grpc` y `notificaciones-notification-service`.

## Límites conocidos

- Plantillas, auditoría, control de duplicados y métricas viven en memoria: se pierden al reiniciar el servicio.
- Los canales EMAIL y SMS son simulados.
- La DLQ de notificaciones no tiene reproceso automático.
