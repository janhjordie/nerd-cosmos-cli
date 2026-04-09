#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 1 ]]; then
  echo "Usage: ./scripts/publish.sh <runtime>"
  echo "Example: ./scripts/publish.sh osx-arm64"
  exit 1
fi

runtime="$1"
root_dir="$(cd "$(dirname "$0")/.." && pwd)"
output_dir="$root_dir/artifacts/$runtime"

dotnet publish "$root_dir/src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj" \
  -c Release \
  -r "$runtime" \
  --self-contained true \
  -p:PublishSingleFile=true \
  -p:PublishTrimmed=false \
  -o "$output_dir"

echo "Published cosmos to $output_dir"
