#!/bin/sh
# Builds out/FaceUnlockSetup.exe on Linux. With "noai" it builds out-noai/FaceUnlockSetup-NoAI.exe, the edition without AI,
# with "face" out-face/FaceNotchSetup-FaceOnly.exe, only face unlock without the notch, and with "notch" out-notch/FaceNotchSetup-NotchOnly.exe, only the notch without face unlock. That one needs no models.
# "notch-noai" builds out-notch-noai/FaceNotchSetup-NotchOnly-NoAI.exe, only the notch and without AI.
set -e
export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
cd "$(dirname "$0")"
out=out ai= define=
if [ "$1" = noai ]; then out=out-noai ai=-p:NoAi=true define=-DNOAI; fi
if [ "$1" = face ]; then out=out-face define=-DFACEONLY; fi
# The setup's own panel. $1 is the folder of this edition.
ui() {
  x86_64-w64-mingw32-windres installer/ui.rc "$1/ui.res.o"
  x86_64-w64-mingw32-g++ -std=c++17 -O2 -Wall -municode -mwindows -static -D_WIN32_WINNT=0x0A00 -DNOMINMAX installer/ui.cpp "$1/ui.res.o" -o "$1/ui.exe" -lgdiplus -lgdi32 -luser32 -s
  rm "$1/ui.res.o"
  define="$define -DUI=$(pwd)/$1/ui.exe"
}
if [ "$1" = notch ] || [ "$1" = notch-noai ]; then
  out=out-$1
  if [ "$1" = notch-noai ]; then ai=-p:NoAi=true define=-DNOAI; fi
  rm -rf $out && mkdir -p $out/app
  dotnet publish notch/Notch.csproj -f net10.0-windows10.0.19041.0 -c Release -r win-x64 --self-contained -p:NotchOnly=true $ai -o $out/app/Notch -v q --nologo
  rm -f $out/app/Notch/*.pdb
  ./starter/build.sh $out/app/Notch
  if [ "$ai" ]; then
    python3 installer/plain-readme.py README.md > $out/plain.md
    python3 installer/notch-readme.py $out/plain.md noai > $out/app/README.md
    rm $out/plain.md
  else python3 installer/notch-readme.py README.md > $out/app/README.md; fi
  python3 installer/licenses.py $out/app
  ui $out
  exec makensis -V2 -DNOTCHONLY $define installer/setup.nsi
fi
(cd models && sha256sum -c SHA256SUMS)
rm -rf $out && mkdir -p $out/app/models
./provider/build.sh
dotnet publish app/FaceUnlock.csproj -c Release -r win-x64 --self-contained $([ "$1" != face ] || echo -p:FaceOnly=true) -o $out/app -v q --nologo
if [ "$1" != face ]; then
# In a folder of its own: both programs bring files with the same names that aren't the same.
dotnet publish notch/Notch.csproj -f net10.0-windows10.0.19041.0 -c Release -r win-x64 --self-contained $ai -o $out/app/Notch -v q --nologo
rm -f $out/app/Notch/*.pdb
./starter/build.sh $out/app/Notch
fi
rm -f $out/app/opencv_videoio_ffmpeg*.dll $out/app/*.pdb
cp provider/FaceUnlockProvider.dll $out/app/
if [ "$1" = face ]; then python3 installer/face-readme.py README.md > $out/app/README.md
elif [ "$ai" ]; then python3 installer/plain-readme.py README.md > $out/app/README.md; else cp README.md $out/app/; fi
cp models/*.onnx $out/app/models/
python3 installer/licenses.py $out/app
[ "$1" = face ] || python3 installer/shared.py $out/app $out/shared.nsh
# The full setup offers the other four and checks what it fetches, so it needs their fingerprints: build those first.
if [ -z "$1" ]; then
  for f in NOAI:out-noai/FaceUnlockSetup-NoAI NOTCH:out-notch/FaceNotchSetup-NotchOnly NOTCH_NOAI:out-notch-noai/FaceNotchSetup-NotchOnly-NoAI FACE:out-face/FaceNotchSetup-FaceOnly; do
    [ -f "${f#*:}.exe" ] || { echo "missing ${f#*:}.exe: build noai, notch, notch-noai and face first" >&2; exit 1; }
    define="$define -DSUM_${f%%:*}=$(sha256sum "${f#*:}.exe" | cut -c1-64)"
  done
fi
ui $out
makensis -V2 $define installer/setup.nsi
