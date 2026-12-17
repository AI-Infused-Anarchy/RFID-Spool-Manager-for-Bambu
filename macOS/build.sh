#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p ../out/mac
out="$(cd ../out/mac && pwd)"
export MACOSX_DEPLOYMENT_TARGET=13.0
app="$out/RFID Spool Manager for Bambu.app"
bin="$app/Contents/MacOS"
res="$app/Contents/Resources"
mkdir -p "$bin" "$res"
swiftc -swift-version 5 Catalog.swift Vault.swift Reader.swift Tests.swift -o "$out/tests"
"$out/tests"
for arch in arm64 x86_64; do
  swiftc -swift-version 5 -O -target "$arch-apple-macos13.0" Catalog.swift Vault.swift Reader.swift App.swift Window.swift -o "$out/$arch"
done
lipo -create "$out/arm64" "$out/x86_64" -output "$bin/SpoolManager"
lipo -verify_arch arm64 x86_64 "$bin/SpoolManager"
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
git archive --format=zip --output="$out/Source.zip" HEAD
cd "$out"
mkdir -p package
ditto "$app" "package/$(basename "$app")"
cp Source.zip "$res/README.md" "$res/LICENSE" package/
ditto -c -k --sequesterRsrc package RFID-Spool-Manager-macOS-universal.zip
shasum -a 256 RFID-Spool-Manager-macOS-universal.zip > SHA256SUMS.txt
ditto -x -k RFID-Spool-Manager-macOS-universal.zip check
codesign --verify --strict "check/$(basename "$app")"
