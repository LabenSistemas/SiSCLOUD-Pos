$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
$salida = Join-Path $raiz "dist\win-x64"
$caja = Join-Path $raiz "src\SiSCLOUD.Pos.Desktop\SiSCLOUD.Pos.Desktop.csproj"
$comanda = Join-Path (Split-Path -Parent $raiz) "Comanda\SiSCLOUD.Comanda.csproj"

Write-Host "Publicando la caja..."
dotnet publish $caja -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o $salida
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Publicando la página de comandas..."
dotnet publish $comanda -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o (Join-Path $salida "Comanda")
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Listo en $salida"
