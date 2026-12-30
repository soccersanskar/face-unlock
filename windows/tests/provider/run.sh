#!/bin/sh
# Runs the add-on under Wine against a stand-in sign-in screen.
set -e
cd "$(dirname "$0")"
OUT=$(mktemp -d); CC="x86_64-w64-mingw32-g++-posix -std=c++17 -O1 -D_WIN32_WINNT=0x0A00 -static"
$CC stub.cpp -o "$OUT/FaceUnlock.exe"
$CC -fpermissive -w host.cpp -o "$OUT/host.exe" -luuid -lcrypt32 -lsecur32 -lshlwapi -lole32 -ladvapi32 -lgdi32
$CC -w -shared wts.cpp wts.def -o "$OUT/wtsapi32.dll" -ladvapi32
cp ../../provider/FaceUnlockProvider.dll "$OUT"
cd "$OUT"; env -i HOME="$HOME" PATH=/usr/bin:/bin WINEPREFIX="${WINEPREFIX:-/tmp/faceunlock-wine}" WINEDLLOVERRIDES="mshtml=;wtsapi32=n,b" WINEDEBUG=-all timeout 200 wine host.exe
