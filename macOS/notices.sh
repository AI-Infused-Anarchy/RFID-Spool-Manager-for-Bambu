#!/bin/bash
# SPDX-License-Identifier: GPL-3.0-only
set -euo pipefail
res="$2"
cp licenses/Apache-2.0.txt BUNDLED.md "$res/"
cd "$1/pm"
cp AUTHORS.md "$res/Iceman-AUTHORS.md"
{
  for n in amiitool id48 mqtt vec; do
    echo "=== $n ==="
    cat "client/deps/$n/LICENSE"
    echo
  done
  echo '=== Argtable, getopt, T-Rex and associated code ==='
  perl -0777 -ne 'while (m{(/\*.*?\*/)}sg) {my $s=$1; print "$s\n" if $s =~ /copyright/i && !$seen{$s}++;}' client/deps/cliparser/{argtable3.c,argtable3.h,getopt.h}
  echo '=== Lua ==='
  tail -n 27 client/deps/liblua/lua.h
  echo '=== TinyCBOR, Copyright (C) 2015-2018 Intel Corporation ==='
  head -n 24 client/deps/tinycbor/cbor.h
  echo '=== QRCode ==='
  head -n 27 client/src/qrcode/qrcode.c
  echo '=== Hardnested ==='
  head -n 48 client/deps/hardnested/hardnested_bf_core.c
  echo '=== Atmel ==='
  head -n 26 include/at91sam7s512.h
  echo '=== Jansson and whereami (MIT option) ==='
  echo 'Copyright (c) 2009-2016 Petri Lehtinen, 2011-2012 Basile Starynkevitch and Graeme Smecher (Jansson)'
  echo 'Copyright Gregory Pakosz (whereami)'
  sed -n '/^Permission is hereby/,$p' client/deps/vec/LICENSE
} > "$res/Component-licenses.txt"
grep -q 'NetBSD' "$res/Component-licenses.txt"
grep -q 'Permission is hereby' "$res/Component-licenses.txt"
