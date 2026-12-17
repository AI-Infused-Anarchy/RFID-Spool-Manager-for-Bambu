#!/bin/bash
# SPDX-License-Identifier: GPL-3.0-only
set -euo pipefail
work="$1"
app="$2"
cpu="$3"
pkg="$work/package"
source="$pkg/Source"
vendor="$source/vendor"
mkdir -p "$vendor/pm" "$vendor/lz" ../out/bundled
echo "$cpu" > "$vendor/architecture"
git -C .. archive HEAD LICENSE THIRD_PARTY_NOTICES.md macOS .github/workflows/mac-client.yml | tar -xf - -C "$source"
git -C "$work/pm" archive HEAD LICENSE.txt AUTHORS.md Makefile Makefile.defs Makefile.host Makefile.platform.sample common_arm/Makefile.hal armsrc/Standalone/Makefile.hal common_fpga/fpga.h include common client/Makefile client/src client/include client/deps tools/mkversion.sh ':!client/deps/linenoise-ng-1.0.1.zip' | tar -xf - -C "$vendor/pm"
cp "$work/pm/.Makefile.options.cache" "$vendor/pm/"
cp "$work/pm/client/src/version_pm3.c" "$vendor/pm/client/src/"
if [[ "$cpu" == x86_64 ]]; then
  cp "$work/pm"/client/src/loclass/cipher_bs_avx{2,512}.c "$vendor/pm/client/src/loclass/"
  git -C "$work/pm" diff -- client/src/loclass > "$vendor/Intel.patch"
fi
git -C "$work/lz" archive HEAD LICENSE lib Makefile.inc | tar -xf - -C "$vendor/lz"
cp "$work/clean/Client.swift" "$vendor/"
cp BUNDLED.md "$pkg/README.md"
cp ../LICENSE "$pkg/"
ditto "$app" "$pkg/$(basename "$app")"
if find "$pkg" -type l | grep .; then exit 1; fi
zipfile="$PWD/../out/bundled/RFID-Spool-Manager-macOS-preview.4-$cpu.zip"
ditto -c -k --norsrc "$pkg" "$zipfile"
ditto -x -k "$zipfile" "$work/unpacked"
codesign --verify --strict --deep "$work/unpacked/$(basename "$app")"
bash "$work/unpacked/Source/macOS/build-local.sh" --offline
shasum -a 256 "$zipfile"
