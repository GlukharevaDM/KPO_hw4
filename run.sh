#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")"

docker compose up -d --build --wait --wait-timeout 180
docker compose ps

echo ""
echo "VyshMarket started."
echo "Swagger: http://localhost:${MARKET_PORT:-8081}/swagger/index.html"
echo "Health:  http://localhost:${MARKET_PORT:-8081}/health"
echo "Stop: docker compose down"
