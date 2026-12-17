#!/bin/bash
# SPDX-License-Identifier: GPL-3.0-only
set -euo pipefail
umask 077
cd "$(dirname "$0")"
[ "$(uname)" = Darwin ]
cpu="$(uname -m)"
[[ "$cpu" == arm64 || "$cpu" == x86_64 ]]
if [[ "$(sysctl -in sysctl.proc_translated)" == 1 ]]; then echo "Use a native Terminal."; exit 1; fi
export MACOSX_DEPLOYMENT_TARGET=13.0
export PATH=/usr/bin:/bin:/usr/sbin:/sbin
unset CPATH LIBRARY_PATH CFLAGS CPPFLAGS LDFLAGS DYLD_LIBRARY_PATH
src="$PWD"
mkdir -p ../out
work="$(mktemp -d "${TMPDIR:-/tmp}/spool-build.XXXXXXXX")"
trap 'rm -rf -- "$work"' EXIT
cd "$work"
pm=da509461b734a61994f8e430e3151e9084bf9718
lz=ebb370ca83af193212df4dcbadcc5d87bc0de2f0
if [[ "${1:-}" == --offline ]]; then
  test "$(cat "$src/../vendor/architecture")" = "$cpu"
  cp -R "$src/../vendor/pm" "$src/../vendor/lz" .
  # Reuse the exact generated version record and skip unused Lua data products.
  sed -i '' -e '/^proxmark3:/s/ lualibs\/pm3_cmd.lua lualibs\/mfc_default_keys.lua//' -e '/mkversion.sh .*||/s/.*/	@test -s src\/version_pm3.c/' pm/client/Makefile
else
git clone -q --no-checkout https://github.com/RfidResearchGroup/proxmark3.git pm
git -C pm checkout -q --detach "$pm"
test "$(git -C pm rev-parse HEAD)" = "$pm"
git -C pm config core.abbrev 9
git -C pm describe --always
git clone -q --no-checkout https://github.com/lz4/lz4.git lz
git -C lz checkout -q --detach "$lz"
test "$(git -C lz rev-parse HEAD)" = "$lz"
fi
make -C lz/lib -j3 liblz4.a
export CPATH="$PWD/lz/lib" LIBRARY_PATH="$PWD/lz/lib"
expected=v4.21611-636-gda509461b
if [[ "$(uname -m)" == x86_64 ]]; then
  if [[ "${1:-}" != --offline ]]; then
  # Use upstream unsupported-platform stubs for unrelated optional AVX modules.
  for file in pm/client/src/loclass/cipher_bs_avx{2,512}.c; do
    test "$(grep -c '^#if defined(__x86_64__)' "$file")" = 1
    sed -i '' 's/^#if defined(__x86_64__).*/#if 0 \/\* AI Infused Anarchy 2026-12-17: disable optional AVX backend \*\//' "$file"
  done
  git -C pm diff --stat
  test "$(git -C pm diff --name-only)" = "$(printf '%s\n' client/src/loclass/cipher_bs_avx{2,512}.c)"
  fi
  expected="$expected-dirty"
fi
make -C pm -j3 client/proxmark3 PLATFORM=PM3GENERIC USE_BREW=0 SKIPQT=1 SKIPPYTHON=1 SKIPGD=1 SKIPBT=1 SKIPREADLINE=1 SKIPJANSSONSYSTEM=1 SKIPLUASYSTEM=1 SKIPWHEREAMISYSTEM=1
mkdir "$work/clean"
cd "$work/clean"
cp "$work/pm/client/proxmark3" .
codesign --force --sign - --options runtime proxmark3
test "$(lipo -archs proxmark3)" = "$cpu"
otool -L proxmark3
otool -L proxmark3 | awk 'NR>1 && $1 !~ /^\/(usr\/lib|System\/Library)\// {exit 1}'
otool -l proxmark3 | awk '$1=="cmd" && $2=="LC_RPATH" {exit 1} $1=="minos" && $2=="13.0" {ok=1} END {if (!ok) exit 1}'
env -i HOME="$PWD" PATH=/usr/bin:/bin ./proxmark3 --version > version.txt 2>&1
cat version.txt
test "$(awk '/^Client:/ {print $2}' version.txt)" = "Iceman/HEAD/$expected-suspect"
shasum -a 256 proxmark3

hash="$(shasum -a 256 proxmark3 | cut -d" " -f1 | tr a-f A-F)"
[[ "$hash" =~ ^[A-F0-9]{64}$ ]]
printf 'let localClientHash = "%s"\nlet localClientVersion = "%s-suspect"\n' "$hash" "$expected" > Client.swift
unset CPATH LIBRARY_PATH
cd "$src"
app="$work/RFID Spool Manager for Bambu.app"
mkdir -p "$app/Contents/"{MacOS,Helpers,Resources}
cp "$work/clean/proxmark3" "$app/Contents/Helpers/"
cp Info.plist "$app/Contents/"
res="$app/Contents/Resources"
icon="$work/Spool.iconset"
mkdir -p "$icon"
for s in 16 32 128 256 512; do
  sips -z $s $s Icon.png --out "$icon/icon_${s}x${s}.png" >/dev/null
  sips -z $((s*2)) $((s*2)) Icon.png --out "$icon/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$icon" -o "$res/Spool.icns"

cp ../LICENSE "$app/Contents/Resources/"
cp "$work/pm/LICENSE.txt" "$app/Contents/Resources/Iceman-LICENSE.txt"
cp "$work/lz/lib/LICENSE" "$app/Contents/Resources/LZ4-LICENSE.txt"
bash notices.sh "$work" "$res"
swiftc -warnings-as-errors -D LOCAL_CLIENT -swift-version 5 -O -target "$cpu-apple-macos13.0" Catalog.swift Vault.swift Reader.swift App.swift Window.swift "$work/clean/Client.swift" -o "$app/Contents/MacOS/SpoolManager"
codesign --force --sign - --options runtime "$app"
codesign --verify --deep --strict "$app"
target="../out/local-$cpu"
mkdir -p "$target"
dest="$(mktemp -d "$target/build.XXXXXXXX")"
ditto "$app" "$dest/$(basename "$app")"
app="$dest/$(basename "$app")"
codesign --verify --deep --strict "$app"
(
  helper="$PWD/$app/Contents/Helpers/proxmark3"
  cd "$work/clean"
  env -i HOME="$PWD" TMPDIR="$PWD" PATH=/usr/bin:/bin:/usr/sbin:/sbin LC_ALL=C \
    "$helper" --incognito --version > installed.txt 2>&1
  test "$(awk '/^Client:/ {print $2}' installed.txt)" = "Iceman/HEAD/$expected-suspect"
)
if [[ "${GITHUB_ACTIONS:-}" == true ]]; then
  "$app/Contents/MacOS/SpoolManager" --ci-window-check > "$work/launch"
  grep -q 'window ready' "$work/launch"
fi
if [[ "${1:-}" == --package ]]; then
  bash package-client.sh "$work" "$app" "$cpu"
fi
echo "Local developer build ready in $dest"
