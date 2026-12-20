#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")"

dotnet test VyshMarket.sln --collect:"XPlat Code Coverage"

python3 scripts/integration.py
