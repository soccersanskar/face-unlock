#!/bin/sh
# Builds out/FaceUnlockSetup.exe on Linux. With "noai" it builds out-noai/FaceUnlockSetup-NoAI.exe, the edition without AI,
# and with "notch" out-notch/FaceNotchSetup-NotchOnly.exe, only the notch without face unlock. That one needs no models.
set -e
export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
cd "$(dirname "$0")"
out=out ai= define=
if [ "$1" = noai ]; then out=out-noai ai=-p:NoAi=true define=-DNOAI; fi
if [ "$1" = notch ]; then
  out=out-notch
  rm -rf $out && mkdir -p $out/app
  dotnet publish notch/Notch.csproj -f net10.0-windows10.0.19041.0 -c Release -r win-x64 --self-contained -p:NotchOnly=true -o $out/app/Notch -v q --nologo
  rm -f $out/app/Notch/*.pdb
  python3 installer/notch-readme.py README.md > $out/app/README.md
  exec makensis -V2 -DNOTCHONLY installer/setup.nsi
fi
(cd models && sha256sum -c SHA256SUMS)
rm -rf $out && mkdir -p $out/app/models
./provider/build.sh
dotnet publish app/FaceUnlock.csproj -c Release -r win-x64 --self-contained -o $out/app -v q --nologo
# In a folder of its own: both programs bring files with the same names that aren't the same.
dotnet publish notch/Notch.csproj -f net10.0-windows10.0.19041.0 -c Release -r win-x64 --self-contained $ai -o $out/app/Notch -v q --nologo
rm -f $out/app/Notch/*.pdb
rm -f $out/app/opencv_videoio_ffmpeg*.dll $out/app/*.pdb
cp provider/FaceUnlockProvider.dll $out/app/
if [ "$ai" ]; then python3 installer/plain-readme.py README.md > $out/app/README.md; else cp README.md $out/app/; fi
cp models/*.onnx $out/app/models/
python3 installer/shared.py $out/app $out/shared.nsh
makensis -V2 $define installer/setup.nsi
