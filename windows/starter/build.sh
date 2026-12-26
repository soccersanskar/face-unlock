#!/bin/sh
# Cross-compiles the starter: starter/build.sh folder
set -e
out=$(cd "$1" && pwd)
cd "$(dirname "$0")"
x86_64-w64-mingw32-windres start.rc "$out/start.res.o"
x86_64-w64-mingw32-gcc -std=c11 -O2 -Wall -Wextra -municode -mwindows -static -D_WIN32_WINNT=0x0A00 -DUNICODE -D_UNICODE \
  start.c "$out/start.res.o" -o "$out/FaceNotchStart.exe" -lshell32 -ladvapi32 -lgdi32 -luser32 -Wl,--dynamicbase,--nxcompat,--high-entropy-va -s
rm "$out/start.res.o"
