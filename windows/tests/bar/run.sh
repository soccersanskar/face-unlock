#!/bin/sh
# Tries what brings the taskbar back (starter/bar.c) under Wine, with a taskbar of its own: tests/bar/run.sh folder
# WINEPREFIX and DISPLAY have to be set. The folder is for the programs.
set -e
out=$(cd "$1" && pwd)
cd "$(dirname "$0")"
flags="-std=c11 -O2 -Wall -Wextra -municode -static -D_WIN32_WINNT=0x0A00 -DUNICODE -D_UNICODE"
x86_64-w64-mingw32-gcc $flags -DFAKE -mwindows ../../starter/bar.c -o "$out/bar.exe" -lshell32 -luser32
x86_64-w64-mingw32-gcc $flags test.c -o "$out/bartest.exe" -lshell32 -luser32
cd "$out"
wine bartest.exe
