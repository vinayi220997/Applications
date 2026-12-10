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
# bundle's own compression (about 49 MB instead of 65 MB, and it starts faster). The portable exe stays compressed.
PUB="-c Release -f net8.0-windows10.0.19041.0 -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none"
rm -rf publish publish-portable
dotnet publish src/Ledge.App $PUB -p:EnableCompressionInSingleFile=false -o publish >/dev/null
dotnet publish src/Ledge.App $PUB -p:EnableCompressionInSingleFile=true -o publish-portable >/dev/null
# Two package sets: "normal" = the pre-installed extensions, "full" = every extension (for testing everything).
WINPKG="$ROOT/extensions/packages/net8.0-windows10.0.19041.0"
rm -rf publish/pkg-normal publish/pkg-full && mkdir -p publish/pkg-normal publish/pkg-full
cp "$WINPKG"/*.ledgeext publish/pkg-full/
for m in extensions/pre-installed/*/extension.json; do
  id=$(python3 -c "import json,sys;print(json.load(open(sys.argv[1]))['id'])" "$m"); cp "$WINPKG/$id.ledgeext" publish/pkg-normal/
done
(cd installer && makensis -V2 -DVERSION="$VERSION" -DNUMBER="$NUMBER" -DSRCDIR=../publish -DPKGDIR=../publish/pkg-normal -DOUTFILE="../publish/Ledge-Setup-$VERSION.exe" ledge.nsi)
(cd installer && makensis -V2 -DVERSION="$VERSION" -DNUMBER="$NUMBER" -DSRCDIR=../publish -DPKGDIR=../publish/pkg-full -DOUTFILE="../publish/Ledge-Setup-$VERSION-full.exe" ledge.nsi)
cp "publish/Ledge-Setup-$VERSION.exe" "publish/Ledge-Setup-$VERSION-full.exe" "$OUT/"
# Portable: the exe plus its extensions folder, as a zip (normal and full)
for set in normal full; do
  suffix=$([[ $set == full ]] && echo "-full" || echo "")
  rm -rf "publish/portable-$set" && mkdir -p "publish/portable-$set/Ledge/extensions"
  cp publish-portable/Ledge.exe "publish/portable-$set/Ledge/"; cp publish/pkg-$set/*.ledgeext "publish/portable-$set/Ledge/extensions/"
  (cd "publish/portable-$set" && rm -f "$OUT/Ledge-$VERSION-portable$suffix.zip" && zip -qr -X "$OUT/Ledge-$VERSION-portable$suffix.zip" Ledge)
done
(cd "$OUT" && sha256sum Ledge-Setup-$VERSION.exe Ledge-Setup-$VERSION-full.exe Ledge-$VERSION-portable.zip Ledge-$VERSION-portable-full.zip > SHA256SUMS.txt)
