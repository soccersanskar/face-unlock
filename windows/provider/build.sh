#!/bin/sh
# Cross-compiles the add-on. The C++ runtime is linked in, so it needs no other DLLs.
set -e
cd "$(dirname "$0")"
x86_64-w64-mingw32-windres provider.rc provider.res.o
x86_64-w64-mingw32-g++-posix -std=c++17 -O2 -Wall -Wextra -Wno-missing-field-initializers -D_WIN32_WINNT=0x0A00 -shared -static \
  provider.cpp provider.res.o provider.def -o FaceUnlockProvider.dll \
  -luuid -lcrypt32 -lsecur32 -lshlwapi -lole32 -ladvapi32 -lgdi32 -lwtsapi32 -Wl,--dynamicbase,--nxcompat,--high-entropy-va -s
