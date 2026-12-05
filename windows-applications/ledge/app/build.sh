#!/usr/bin/env bash
# Builds Ledge: unit tests, Linux UI self-test (needs xvfb), Windows exe and installer.
# Usage: ./build.sh 1.0.1 /mnt/project-files/ledge/builds
set -euo pipefail
VERSION="${1:?version}"; OUTROOT="${2:?output root}"
ROOT="$(cd "$(dirname "$0")" && pwd)"; cd "$ROOT"
OUT="$OUTROOT/v$VERSION"; mkdir -p "$OUT/test-results"
# VERSION may carry a UI suffix (2.6.0_UI1): the number goes in <Version>, the full text in <InformationalVersion>.
NUMBER="${VERSION%%_*}"
sed -i "s#<Version>.*</Version>#<Version>$NUMBER</Version>#; s#<InformationalVersion>.*</InformationalVersion>#<InformationalVersion>$VERSION</InformationalVersion>#" Directory.Build.props
dotnet test tests/Ledge.Tests -c Release --logger "trx;LogFileName=unit-tests.trx" --results-directory "$OUT/test-results" 2>&1 | tail -3 | tee "$OUT/test-results/unit-tests.txt"
dotnet build src/Ledge.App -c Release -f net8.0 >/dev/null
rm -rf /tmp/ledge-st && timeout 900 xvfb-run -a -s "-screen 0 1600x900x24" dotnet src/Ledge.App/bin/Release/net8.0/Ledge.dll --selftest /tmp/ledge-st >/dev/null 2>&1 || true
mkdir -p "$OUT/test-results/linux-selftest" && cp /tmp/ledge-st/*.png /tmp/ledge-st/summary.txt /tmp/ledge-st/report.json "$OUT/test-results/linux-selftest/"
rm -rf publish && dotnet publish src/Ledge.App -c Release -f net8.0-windows10.0.19041.0 -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish >/dev/null
(cd installer && makensis -V2 -DVERSION="$VERSION" -DNUMBER="$NUMBER" -DSRCDIR=../publish -DOUTFILE="../publish/Ledge-Setup-$VERSION.exe" ledge.nsi)
cp "publish/Ledge-Setup-$VERSION.exe" "$OUT/"; cp publish/Ledge.exe "$OUT/Ledge-$VERSION-portable.exe"
(cd "$OUT" && sha256sum Ledge-Setup-$VERSION.exe Ledge-$VERSION-portable.exe > SHA256SUMS.txt)
echo "Built $OUT"; cat "$OUT/test-results/linux-selftest/summary.txt" | head -1
