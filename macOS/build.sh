#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p ../out/mac
dest="$(cd ../out/mac && pwd)"
out="$(mktemp -d "$dest/run.XXXXXXXX")"
export MACOSX_DEPLOYMENT_TARGET=13.0
app="$out/RFID Spool Manager for Bambu.app"
bin="$app/Contents/MacOS"
res="$app/Contents/Resources"
mkdir -p "$bin" "$res"
swiftc -warnings-as-errors -D TESTING -swift-version 5 Catalog.swift Vault.swift Reader.swift App.swift Tests.swift -o "$out/tests"
"$out/tests"
for arch in arm64 x86_64; do
  swiftc -warnings-as-errors -swift-version 5 -O -target "$arch-apple-macos13.0" Catalog.swift Vault.swift Reader.swift App.swift Window.swift -o "$out/$arch"
done
lipo -create "$out/arm64" "$out/x86_64" -output "$bin/SpoolManager"
for arch in arm64 x86_64; do
  lipo "$bin/SpoolManager" -verify_arch "$arch"
done
lipo -info "$bin/SpoolManager"
cp Info.plist "$app/Contents/"
plutil -lint "$app/Contents/Info.plist"
cp ../LICENSE ../THIRD_PARTY_NOTICES.md README.md "$res/"
icon="$out/Spool.iconset"
mkdir -p "$icon"
for s in 16 32 128 256 512; do
  sips -z $s $s Icon.png --out "$icon/icon_${s}x${s}.png" >/dev/null
  sips -z $((s*2)) $((s*2)) Icon.png --out "$icon/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$icon" -o "$res/Spool.icns"
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"
(
  cd ..
  /usr/bin/zip -q "$out/Source.zip" LICENSE THIRD_PARTY_NOTICES.md macOS/{App.swift,Catalog.swift,CatalogTest.swift,Icon.png,Info.plist,README.md,Reader.swift,Tests.swift,Vault.swift,Window.swift,build.sh,ROADMAP.md}
)
cd "$out"
mkdir -p package
ditto "$app" "package/$(basename "$app")"
cp Source.zip "$res/README.md" "$res/LICENSE" package/
ditto -c -k --sequesterRsrc package RFID-Spool-Manager-macOS-universal.zip
shasum -a 256 RFID-Spool-Manager-macOS-universal.zip > SHA256SUMS.txt
ditto -x -k RFID-Spool-Manager-macOS-universal.zip check
codesign --verify --strict "check/$(basename "$app")"

if [[ "${GITHUB_ACTIONS:-}" == "true" ]]; then
  "check/$(basename "$app")/Contents/MacOS/SpoolManager" --ci-window-check > window-result.txt &
  pid=$!
  for i in {1..40}; do
    if ! kill -0 "$pid" 2>/dev/null; then break; fi
    sleep 0.5
  done
  if kill -0 "$pid" 2>/dev/null; then kill "$pid"; exit 1; fi
  wait "$pid"
  grep -q 'window ready' window-result.txt
fi

cp RFID-Spool-Manager-macOS-universal.zip SHA256SUMS.txt Source.zip "$dest/"
echo "Verified universal package in $dest"
