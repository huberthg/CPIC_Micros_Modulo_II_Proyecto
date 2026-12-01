#Requires -Version 7
# Crear-Pedido.ps1 · inicia sesión en el gateway y crea un pedido (POST /api/v1/pedidos).
# Uso (PowerShell 7, desde la carpeta del kit):
#     .\Crear-Pedido.ps1                 → 1 unidad del producto 1, como user@example.com
#     .\Crear-Pedido.ps1 -Producto 2 -Cantidad 3
param(
    [int]$Producto = 1,
    [int]$Cantidad = 1,
    [string]$Email = "user@example.com",
    [string]$Clave = "Cliente2026!",
    [string]$Gateway = "http://localhost:5000"
)

$login = Invoke-RestMethod -Method Post "$Gateway/api/auth/login" -ContentType "application/json" `
    -Body (@{ email = $Email; clave = $Clave } | ConvertTo-Json)
$cuerpo = @{ lineas = @(@{ productoId = $Producto; cantidad = $Cantidad }) } | ConvertTo-Json -Depth 3
$r = Invoke-WebRequest -Method Post "$Gateway/api/v1/pedidos" -ContentType "application/json" `
    -Headers @{ Authorization = "Bearer $($login.token)" } -Body $cuerpo -SkipHttpErrorCheck
Write-Host ("HTTP {0}" -f $r.StatusCode)
$r.Content
