$ErrorActionPreference = 'Stop'

Set-Location $PSScriptRoot

docker compose up -d --build --wait --wait-timeout 180

if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

docker compose ps

$port = if ($env:MARKET_PORT) {
    $env:MARKET_PORT
} else {
    '8081'
}

Write-Host "Swagger: http://localhost:$port/swagger/index.html"
