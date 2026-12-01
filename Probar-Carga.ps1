#Requires -Version 7
# Probar-Carga.ps1 · carga de prueba para R3 y R7 (con «docker compose up -d --build» ya hecho en Infrastructure)
#
# Qué hace: pone las métricas en cero, envía N solicitudes seguidas a POST /api/v1/notificaciones
# (cubriendo las 4 combinaciones de tipo y canal), espera a que NotificationService las procese todas y muestra las métricas de R7:
# enviadas y fallidas, latencia por tipo (promedio, P50, P95, máximo) y tasa de éxito por canal.
#
# Uso:
#     .\Probar-Carga.ps1                          → 100 solicitudes, todo funcionando
#     .\Probar-Carga.ps1 -Solicitudes 300         → otra cantidad
#     .\Probar-Carga.ps1 -CanalCaido SMS          → el canal SMS falla durante la carga (reintentos, DLQ y tasa de éxito < 100 %)
#     .\Probar-Carga.ps1 -Salida metricas.json    → además guarda las métricas en un archivo (para el reporte)
param(
    [int]$Solicitudes = 100,
    [ValidateSet("", "EMAIL", "SMS")][string]$CanalCaido = "",
    [string]$Salida = "",
    [string]$Gateway = "http://localhost:5000",
    [string]$Notificaciones = "http://localhost:5003",
    [string]$Correo = "user@example.com",
    [string]$Clave = "Cliente2026!",
    [int]$EsperaMaximaSegundos = 120
)

$ErrorActionPreference = "Stop"
$tipos = @("ORDER_SHIPPED", "ORDER_CANCELLED")
$canales = @("EMAIL", "SMS")
$usuarioDestino = 2

function Titulo([string]$texto) { Write-Host "`n== $texto" -ForegroundColor Cyan }

function Metricas() { Invoke-RestMethod "$Notificaciones/metricas/notificaciones" }

function Procesadas($m) { $m.totales.enviadas + $m.totales.fallidas }

# ── Preparación ───────────────────────────────────────────────────────────
foreach ($u in @("$Gateway/health", "$Notificaciones/health")) {
    try { Invoke-RestMethod $u | Out-Null }
    catch { Write-Host "No responde $u. ¿Corrió «docker compose up -d --build» en Infrastructure?" -ForegroundColor Yellow; exit 1 }
}

$token = (Invoke-RestMethod -Method Post -Uri "$Gateway/api/auth/login" -ContentType "application/json" `
    -Body (@{ email = $Correo; clave = $Clave } | ConvertTo-Json)).token
$cabecera = @{ Authorization = "Bearer $token" }

Invoke-RestMethod -Method Post "$Notificaciones/metricas/notificaciones/reiniciar" | Out-Null
if ($CanalCaido) {
    Invoke-RestMethod -Method Post "$Notificaciones/simulacion/canal-caido?canal=$CanalCaido&activo=true" | Out-Null
    Write-Host "Simulación: el canal $CanalCaido está caído durante la carga." -ForegroundColor Yellow
}

# ── Carga ─────────────────────────────────────────────────────────────────
Titulo "Enviando $Solicitudes solicitudes seguidas"
$aceptadas = 0
$rechazadas = 0
$reloj = [Diagnostics.Stopwatch]::StartNew()
for ($i = 0; $i -lt $Solicitudes; $i++) {
    $cuerpo = @{
        usuarioId = $usuarioDestino
        tipo      = $tipos[$i % $tipos.Count]
        canal     = $canales[[Math]::Floor($i / $tipos.Count) % $canales.Count]   # las 4 combinaciones tipo × canal
        parametros = @{ order_id = "C$i" }
    } | ConvertTo-Json
    $r = Invoke-WebRequest -Method Post -Uri "$Gateway/api/v1/notificaciones" -Headers $cabecera `
        -ContentType "application/json" -Body $cuerpo -SkipHttpErrorCheck
    if ([int]$r.StatusCode -eq 202) { $aceptadas++ } else { $rechazadas++ }
}
$segundosAceptar = [Math]::Round($reloj.Elapsed.TotalSeconds, 1)
$rendimiento = [Math]::Round($aceptadas / [Math]::Max($segundosAceptar, 0.1), 1)
Write-Host "Aceptadas (202): $aceptadas · rechazadas: $rechazadas · tiempo en aceptarlas: $segundosAceptar s ($rendimiento solicitudes/s)"

# ── Espera a que se procesen ──────────────────────────────────────────────
Titulo "Esperando a que NotificationService las procese (máx. $EsperaMaximaSegundos s)"
$limite = (Get-Date).AddSeconds($EsperaMaximaSegundos)
do {
    Start-Sleep -Seconds 2
    $m = Metricas
    Write-Host ("  procesadas {0} de {1}" -f (Procesadas $m), $aceptadas)
} while ((Procesadas $m) -lt $aceptadas -and (Get-Date) -lt $limite)
$segundosTotales = [Math]::Round($reloj.Elapsed.TotalSeconds, 1)

if ($CanalCaido) {
    Invoke-RestMethod -Method Post "$Notificaciones/simulacion/canal-caido?canal=$CanalCaido&activo=false" | Out-Null
}

# ── Resultado ─────────────────────────────────────────────────────────────
Titulo "Métricas de R7 ($Solicitudes solicitudes, $segundosTotales s de punta a punta)"
$t = $m.totales
Write-Host ("Enviadas: {0} · Fallidas: {1} · Reintentos: {2} · Duplicadas: {3}" -f $t.enviadas, $t.fallidas, $t.reintentos, $t.duplicadas)

Write-Host "`nLatencia por tipo (ms, desde que el gateway acepta hasta que el canal envía):"
$m.porTipo | ForEach-Object {
    [pscustomobject]@{
        Tipo = $_.tipo; Enviadas = $_.enviadas; Fallidas = $_.fallidas
        Promedio = $_.latencia.promedio; P50 = $_.latencia.p50; P95 = $_.latencia.p95; Maximo = $_.latencia.maximo
    }
} | Format-Table -AutoSize

Write-Host "Tasa de éxito por canal:"
$m.porCanal | ForEach-Object {
    [pscustomobject]@{ Canal = $_.canal; Enviadas = $_.enviadas; Fallidas = $_.fallidas; 'Exito %' = $_.tasaExitoPct }
} | Format-Table -AutoSize

if ($Salida) {
    $m | ConvertTo-Json -Depth 6 | Set-Content -Path $Salida -Encoding utf8
    Write-Host "Métricas guardadas en $Salida"
}

$completo = ($aceptadas -eq $Solicitudes) -and ((Procesadas $m) -eq $aceptadas)
if ($completo) { Write-Host "OK: las $Solicitudes solicitudes se aceptaron y todas terminaron procesadas." -ForegroundColor Green; exit 0 }
Write-Host "ATENCIÓN: aceptadas $aceptadas de $Solicitudes; procesadas $(Procesadas $m)." -ForegroundColor Yellow
exit 1
