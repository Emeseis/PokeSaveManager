#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_CLI_UI_LANGUAGE=en-US
dotnet test tests/PokeSaveManager.Core.Tests/PokeSaveManager.Core.Tests.csproj -c "${1:-Release}"
python3 -B -m unittest discover -s scripts -p 'test_*.py'
