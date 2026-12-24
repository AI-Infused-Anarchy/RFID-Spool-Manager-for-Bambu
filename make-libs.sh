#!/usr/bin/env bash
# Run inside the ProxSpace shell (the pm3 prompt), from the proxmark3 repo
# root, after building the client. Collects the client's runtime dependencies
# into client/libs so the app can launch proxmark3.exe outside ProxSpace.
set -euo pipefail
EXE="client/proxmark3.exe"
[ -f "$EXE" ] || { echo "Can't find $EXE. Run this from the proxmark3 repo root."; exit 1; }
LIBS="client/libs"
mkdir -p "$LIBS" "$LIBS/shell"

copydeps() {
  ldd "$1" | awk '{print $3}' | grep -iE '/(mingw64|msys64|ProxSpace|clang64|ucrt64)/' || true
}

# 1) Transitive DLL closure that ldd can see (link-time dependencies).
declare -A seen
queue=("$EXE")
while [ ${#queue[@]} -gt 0 ]; do
  cur="${queue[0]}"; queue=("${queue[@]:1}")
  while IFS= read -r dll; do
    [ -z "$dll" ] && continue
    base="$(basename "$dll")"
    [ -n "${seen[$base]:-}" ] && continue
    seen[$base]=1
    cp -f "$dll" "$LIBS/"
    queue+=("$dll")
  done < <(copydeps "$cur")
done
echo "Copied ${#seen[@]} DLLs into $LIBS"

# 2) Qt platform plugin (qwindows.dll). Qt loads it at runtime, so ldd does
#    not list it. Without it the client fails to start with the message
#    "no Qt platform plugin could be initialized". The toolchain prefix is
#    taken from where Qt6Core resolves (ucrt64 or mingw64).
qtcore="$(ldd "$EXE" | awk '/[Qq]t6Core/{print $3; exit}')"
if [ -n "$qtcore" ]; then
  prefix="$(dirname "$(dirname "$qtcore")")"
  qwin=""
  for cand in "$prefix/share/qt6/plugins/platforms/qwindows.dll" \
              "$prefix/lib/qt6/plugins/platforms/qwindows.dll"; do
    [ -f "$cand" ] && { qwin="$cand"; break; }
  done
  [ -z "$qwin" ] && qwin="$(find / -name qwindows.dll 2>/dev/null | head -1)"
  if [ -n "$qwin" ]; then
    mkdir -p "$LIBS/platforms"
    cp -f "$qwin" "$LIBS/platforms/"
    cp -f "$qwin" "$LIBS/"
    echo "Copied Qt platform plugin: $qwin"
  else
    echo "WARNING: qwindows.dll not found. The app may fail with a Qt platform error."
  fi
fi

echo
echo "Done. In the app: Reader setup, then select client/proxmark3.exe"
