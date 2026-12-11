#Requires -Version 7
# Recorrido-Video.ps1 · recorre todo el sistema paso a paso, con pausas para capturar pantallas o grabar el video.
# Requiere «docker compose up -d --build» ya hecho en Infrastructure.
#
# Uso (PowerShell 7, desde la raíz del repo):
#     .\Recorrido-Video.ps1                  → todo el recorrido, con pausas
#     .\Recorrido-Video.ps1 -Desde 6         → retoma desde el paso 6 (para repetir una toma)
#     .\Recorrido-Video.ps1 -Solo 5          → solo el paso 5
#     .\Recorrido-Video.ps1 -ConBlueGreen    → agrega el despliegue Blue-Green de Pagos al final
#     .\Recorrido-Video.ps1 -SinPausas -SinNavegador   → de corrido, para ensayar
param(
    [int]$Desde = 1,
    [int]$Solo = 0,
    [switch]$SinPausas,
    [switch]$SinNavegador,
    [switch]$ConBlueGreen,
    [string]$Gateway = "http://localhost:5000",
    [string]$Notificaciones = "http://localhost:5003",
    [string]$Jaeger = "http://localhost:16686",
    [string]$Repositorio = "huberthg/CPIC_Micros_Modulo_II_Proyecto"
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [Text.Encoding]::UTF8   # los logs de los contenedores traen tildes
$raiz = $PSScriptRoot
$compose = Join-Path $raiz "Infrastructure/docker-compose.yml"
$usuarioDestino = 2
$script:token = ""

# ── Presentación ──────────────────────────────────────────────────────────
function Titulo([string]$texto) {
    Write-Host ("`n" + ("═" * 78)) -ForegroundColor Cyan
    Write-Host "  $texto" -ForegroundColor Cyan
    Write-Host ("═" * 78) -ForegroundColor Cyan
}

function Nota([string]$texto) { Write-Host "`n▸ $texto" -ForegroundColor Yellow }

function Pausa([string]$queCapturar) {
    Write-Host "`n📷 Capturar: $queCapturar" -ForegroundColor Magenta
    if (-not $SinPausas) { $null = Read-Host "   Enter para continuar" }
}

function Abrir([string]$url) {
    Write-Host "   Abriendo $url" -ForegroundColor DarkGray
    if (-not $SinNavegador) { Start-Process $url }
}

# ── Llamadas ──────────────────────────────────────────────────────────────
function Pedir([string]$metodo, [string]$url, $cuerpo = $null, [switch]$SinToken) {
    $parametros = @{ Method = $metodo; Uri = $url; SkipHttpErrorCheck = $true; TimeoutSec = 60; Headers = @{} }
    if (-not $SinToken -and $script:token) { $parametros.Headers.Authorization = "Bearer $script:token" }
    if ($null -ne $cuerpo) {
        $parametros.Body = $cuerpo | ConvertTo-Json -Depth 5 -Compress
        $parametros.ContentType = "application/json"
    }
    Write-Host "`n$metodo $url" -ForegroundColor White
    if ($null -ne $cuerpo) { Write-Host $parametros.Body -ForegroundColor DarkGray }

    $reloj = [Diagnostics.Stopwatch]::StartNew()
    $respuesta = Invoke-WebRequest @parametros
    $color = $respuesta.StatusCode -lt 400 ? "Green" : "Red"
    Write-Host ("→ HTTP {0} en {1:N0} ms" -f $respuesta.StatusCode, $reloj.Elapsed.TotalMilliseconds) -ForegroundColor $color
    return $respuesta
}

function Mostrar($respuesta) {
    $contenido = $respuesta.Content
    # Los errores llegan como application/problem+json y PowerShell los entrega en bytes.
    if ($contenido -is [byte[]]) { $contenido = [Text.Encoding]::UTF8.GetString($contenido) }
    if ($contenido) { Write-Host $contenido }
}

function Iniciar-Sesion([string]$correo, [string]$clave) {
    $r = Pedir POST "$Gateway/api/auth/login" @{ email = $correo; clave = $clave } -SinToken
    $script:token = ($r.Content | ConvertFrom-Json).token
}

function Notificar([string]$canal, [string]$pedido, [string]$tipo = "ORDER_SHIPPED") {
    Pedir POST "$Gateway/api/v1/notificaciones" @{
        usuarioId = $usuarioDestino; tipo = $tipo; canal = $canal; parametros = @{ order_id = $pedido }
    }
}

function Simular-CanalCaido([string]$canal, [bool]$caido) {
    $null = Pedir POST "$Notificaciones/simulacion/canal-caido?canal=$canal&activo=$($caido.ToString().ToLower())"
}

function Mostrar-Log([string]$contenedor, [string]$patron, [int]$segundos = 90) {
    Write-Host "`ndocker logs $contenedor" -ForegroundColor White
    docker logs --since "${segundos}s" $contenedor 2>&1 | Select-String -Pattern $patron |
        Select-Object -Last 12 | ForEach-Object { Write-Host $_.Line }
}

function Url-Cola([string]$cola) {
    (docker exec notif-localstack awslocal sqs get-queue-url --queue-name $cola --query QueueUrl --output text).Trim()
}

function Mensajes-En([string]$cola) {
    [int](docker exec notif-localstack awslocal sqs get-queue-attributes --queue-url (Url-Cola $cola) `
        --attribute-names ApproximateNumberOfMessages --query "Attributes.ApproximateNumberOfMessages" --output text)
}

function Ultima-Traza() {
    $desde = (Get-Date).ToUniversalTime().AddMinutes(-2).ToString("yyyy-MM-ddTHH:mm:ssZ")
    $hasta = (Get-Date).ToUniversalTime().AddMinutes(1).ToString("yyyy-MM-ddTHH:mm:ssZ")
    $consulta = "query.service_name=gateway&query.operation_name=POST%20api%2Fv1%2Fnotificaciones" +
        "&query.start_time_min=$desde&query.start_time_max=$hasta"
    $spans = (Invoke-RestMethod "$Jaeger/api/v3/traces?$consulta").result.resourceSpans.scopeSpans.spans
    ($spans | Where-Object { -not $_.parentSpanId } | Sort-Object startTimeUnixNano | Select-Object -Last 1).traceId
}

# ── Pasos ─────────────────────────────────────────────────────────────────
function Paso-Sistema {
    Titulo "1 · El sistema completo en Docker"
    docker compose -f $compose ps --format "table {{.Service}}\t{{.Status}}\t{{.Ports}}"
    $null = Pedir GET "$Gateway/health/live" -SinToken
    Mostrar (Pedir GET "$Gateway/health/ready" -SinToken)
    Pausa "los contenedores arriba y /health/ready."
}

function Paso-Solicitud {
    Titulo "2 · R1 · Solicitar una notificación (JWT, 401, 400 y 202)"
    Abrir "$Gateway/swagger"
    Nota "Sin token → 401"
    $script:token = ""
    $null = Notificar EMAIL "1001"
    Nota "Con token, canal no válido → 400"
    Iniciar-Sesion "user@example.com" "Cliente2026!"
    Mostrar (Notificar PUSH "1001")
    Nota "Solicitud válida → 202 con el id"
    $aceptada = Notificar EMAIL "1001"
    Mostrar $aceptada
    $script:idNotificacion = ($aceptada.Content | ConvertFrom-Json).id
    Pausa "Swagger y las respuestas 401, 400 y 202."
}

function Paso-PuntaAPunta {
    Titulo "3 · R2 y R3 · De punta a punta: cola, envío y auditoría por gRPC"
    # Al correr solo este paso no hay una notificación previa que rastrear.
    if (-not $script:idNotificacion) {
        $aceptada = Notificar EMAIL "1001"
        Mostrar $aceptada
        $script:idNotificacion = ($aceptada.Content | ConvertFrom-Json).id
    }
    Start-Sleep -Seconds 4
    Nota "El consumidor envió y Auditoría registró el mismo id"
    Mostrar-Log notif-gateway $script:idNotificacion
    Mostrar-Log notif-notification "enviado a"
    Mostrar-Log notif-audit-grpc $script:idNotificacion
    Nota "Una sola traza: gateway → usuarios → plantillas → cola → notificaciones → auditoría"
    Start-Sleep -Seconds 6
    Abrir "$Jaeger/trace/$(Ultima-Traza)"
    Pausa "los logs con el id y la traza en Jaeger."
}

function Paso-Carga {
    Titulo "4 · R3 y R7 · Carga de 100 solicitudes"
    & (Join-Path $raiz "Probar-Carga.ps1") -Solicitudes 100 -Gateway $Gateway -Notificaciones $Notificaciones
    Pausa "las 100 aceptadas y la tabla de métricas."
}

function Paso-Duplicado {
    Titulo "5 · R4 · Un evento repetido no se envía dos veces"
    $id = "dup-$([guid]::NewGuid())"
    $evento = @{
        EventId = $id; UserId = $usuarioDestino; Email = "user@example.com"; Type = "ORDER_SHIPPED"; Channel = "EMAIL"
        Subject = "Prueba de duplicado"; Body = "Pedido 1003 en camino"; CreatedAt = (Get-Date).ToUniversalTime().ToString("o")
    } | ConvertTo-Json -Compress
    $cola = Url-Cola "notificaciones-enviar"
    foreach ($vez in 1, 2) {
        Nota "Publicando el evento $id (vez $vez)"
        $null = docker exec notif-localstack awslocal sqs send-message --queue-url $cola --message-body $evento
        Start-Sleep -Seconds 3
    }
    Mostrar-Log notif-notification "$id|duplicad|Prueba de duplicado|1003" 30
    Mostrar-Log notif-audit-grpc $id 30
    $totales = (Invoke-RestMethod "$Notificaciones/metricas/notificaciones").totales
    Write-Host "`nDuplicadas descartadas: $($totales.duplicadas)" -ForegroundColor Green
    Pausa "las dos publicaciones, un solo envío y el contador de duplicadas."
}

function Paso-Dlq {
    Titulo "6 · R4 · Un envío que siempre falla termina en la DLQ"
    $antes = Mensajes-En "notificaciones-enviar-dlq"
    Write-Host "Mensajes en la DLQ antes: $antes"
    try {
        Nota "Se apaga el canal SMS"
        Simular-CanalCaido SMS $true
        $aceptada = Notificar SMS "1004"
        Mostrar $aceptada
        $id = ($aceptada.Content | ConvertFrom-Json).id
        $limite = (Get-Date).AddSeconds(60)
        do { Start-Sleep -Seconds 3; $ahora = Mensajes-En "notificaciones-enviar-dlq"; Write-Host "  DLQ: $ahora" }
        while ($ahora -le $antes -and (Get-Date) -lt $limite)
        Mostrar-Log notif-notification "canal SMS CAÍDO|$id" 60
        Pausa "los 3 intentos y el mensaje nuevo en la DLQ."
    }
    finally {
        Simular-CanalCaido SMS $false
    }
}

function Paso-Circuito {
    Titulo "7 · R5 · Plantillas colgado: timeout, reintentos y circuit breaker"
    try {
        Nota "docker pause notif-template-grpc"
        $null = docker pause notif-template-grpc
        foreach ($i in 1..5) {
            Nota "Solicitud $i"
            Mostrar (Notificar EMAIL "1005")
        }
        Nota "Estado de los circuitos"
        Mostrar (Pedir GET "$Gateway/metricas/resiliencia" -SinToken)
        Mostrar-Log notif-gateway "reintento \d|circuito ABIERTO" 60
        Pausa "la primera respuesta lenta, las siguientes en milisegundos y el circuito abierto."
    }
    finally {
        $null = docker unpause notif-template-grpc
    }
    Nota "Plantillas vuelve; pasados 15 s el circuito deja pasar una prueba y se cierra"
    Start-Sleep -Seconds 17
    Mostrar (Notificar EMAIL "1006")
    Pausa "la recuperación con 202."
}

function Paso-Tablero {
    Titulo "8 · R7 · Métricas, tablero y alarmas"
    Mostrar (Pedir GET "$Notificaciones/metricas/notificaciones" -SinToken)
    docker exec notif-localstack awslocal cloudwatch describe-alarms `
        --query "MetricAlarms[].[AlarmName,StateValue]" --output table
    Abrir "$Gateway/tablero"
    Pausa "el tablero y el estado de las alarmas."
}

function Paso-Saga {
    Titulo "9 · Pedidos: saga con Productos y Pagos"
    Iniciar-Sesion "admin@example.com" "Admin2026!"
    $null = Pedir PUT "$Gateway/api/v1/productos/1/stock" @{ cantidad = 50 }
    & (Join-Path $raiz "Crear-Pedido.ps1") -Gateway $Gateway
    Iniciar-Sesion "user@example.com" "Cliente2026!"
    Pausa "el pedido CONFIRMADO y los pasos de la saga."
}

function Paso-Pipeline {
    Titulo "10 · R6 · Pipeline en verde"
    if (Get-Command gh -ErrorAction SilentlyContinue) {
        gh run list -R $Repositorio --branch main --limit 5
    }
    Abrir "https://github.com/$Repositorio/actions"
    Pausa "la última ejecución en verde en GitHub Actions."
}

function Paso-BlueGreen {
    Titulo "11 · Despliegue Blue-Green de Pagos"
    $despliegue = Join-Path $raiz "Despliegue"
    try {
        $null = docker compose -f $compose stop payment-grpc 2>&1
        docker build -q -t ecommerce-grpc/pagos:v1 (Join-Path $raiz "PaymentService.gRPC")
        docker build -q -t ecommerce-grpc/pagos:v2 (Join-Path $raiz "PaymentService.gRPC")
        & (Join-Path $despliegue "Desplegar-BlueGreen.ps1") -Imagen ecommerce-grpc/pagos:v1
        Pausa "el primer despliegue."
        & (Join-Path $despliegue "Desplegar-BlueGreen.ps1") -Imagen ecommerce-grpc/pagos:v2
        Pausa "el cambio de azul a verde."
    }
    finally {
        & (Join-Path $despliegue "Apagar-BlueGreen.ps1")
        $null = docker compose -f $compose start payment-grpc 2>&1
    }
}

# ── Recorrido ─────────────────────────────────────────────────────────────
$pasos = @(
    "Paso-Sistema", "Paso-Solicitud", "Paso-PuntaAPunta", "Paso-Carga", "Paso-Duplicado",
    "Paso-Dlq", "Paso-Circuito", "Paso-Tablero", "Paso-Saga", "Paso-Pipeline"
)
if ($ConBlueGreen) { $pasos += "Paso-BlueGreen" }

try { $null = Invoke-RestMethod "$Gateway/health" -TimeoutSec 5 }
catch { Write-Host "No responde $Gateway. Levante el sistema: docker compose up -d --build (en Infrastructure)." -ForegroundColor Red; exit 1 }

Iniciar-Sesion "user@example.com" "Cliente2026!" *> $null
$script:idNotificacion = ""

$primero = $Solo -gt 0 ? $Solo : $Desde
$ultimo = $Solo -gt 0 ? $Solo : $pasos.Count
foreach ($numero in $primero..$ultimo) { & $pasos[$numero - 1] }

Titulo "Fin del recorrido"
