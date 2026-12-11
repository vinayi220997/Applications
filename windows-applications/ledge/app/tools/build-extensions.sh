#!/usr/bin/env bash
# Builds every extension in extensions/pre-installed and extensions/optional into extensions/packages/<target>/.
# Usage: tools/build-extensions.sh [net8.0|net8.0-windows10.0.19041.0]   (default: both)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"; cd "$ROOT"
TFMS="${1:-net8.0 net8.0-windows10.0.19041.0}"
for tfm in $TFMS; do
  for proj in extensions/pre-installed/*/*.csproj extensions/optional/*/*.csproj; do
    name=$(basename "$proj" .csproj)
    if [[ "$name" == Ledge.Tool.* ]]; then
      dotnet build "$proj" -c Release -f "$tfm" -v q -nologo 2>&1 | grep -E " error " | grep -v "^\s*$" | sort -u | head -5 || true
    elif [[ "$tfm" == "net8.0" ]]; then
      dotnet build "$proj" -c Release -v q -nologo 2>&1 | grep -E " error " | sort -u | head -5 || true
    fi
  done
  # SDK extensions are the same on every system: they go into both package folders
  if [[ "$tfm" != "net8.0" ]]; then cp -f extensions/packages/net8.0/ledge.{wallet,notes,downloads}.ledgeext "extensions/packages/$tfm/" 2>/dev/null || true; fi
  echo "$tfm: $(ls extensions/packages/$tfm 2>/dev/null | wc -l) packages"
done
# Each extension folder gets its ready Windows package in package/ (what a person installs by hand).
WIN=extensions/packages/net8.0-windows10.0.19041.0
if [[ -d "$WIN" ]]; then
  for dir in extensions/pre-installed/* extensions/optional/*; do
    [[ -f "$dir/extension.json" ]] || continue
    id=$(python3 -c "import json,sys;print(json.load(open(sys.argv[1]))['id'])" "$dir/extension.json")
    if [[ -f "$WIN/$id.ledgeext" ]]; then mkdir -p "$dir/package" && rm -f "$dir/package/"*.ledgeext && cp -f "$WIN/$id.ledgeext" "$dir/package/"; fi
  done
fi
# The Chrome/Edge companion: one source, one zip per browser.
BV=$(python3 -c "import json;print(json.load(open('browser-extensions/companion/manifest.json'))['version'])")
for b in chrome edge; do
  rm -f browser-extensions/$b/ledge-companion-$b-*.zip
  (cd browser-extensions/companion && zip -qr -X "../$b/ledge-companion-$b-$BV.zip" . -x '*.DS_Store')
done
echo "browser companion $BV zipped"
