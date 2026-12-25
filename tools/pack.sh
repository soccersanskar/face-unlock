#!/bin/bash
# Only for the build machine: puts the signed files (signed/) into the tested apps and makes the disk images.
set -euo pipefail
python3 -m pip install -q --break-system-packages dmgbuild==1.6.7; mkdir -p final
for e in ai:FaceNotch-Mac noai:FaceNotch-Mac-NoAI only:FaceNotch-Mac-NotchOnly bare:FaceNotch-Mac-NotchOnly-NoAI face:FaceNotch-Mac-FaceOnly; do
    k=${e%%:*}; w=build/$k; mkdir -p "$w"; ditto -x -k "apps/$k.zip" "$w"; xattr -cr "$w/FaceNotch.app"
    tar -xzf "signed/$k.tgz" -C "$w"; xattr -cr "$w/FaceNotch.app"
    codesign --verify --strict --deep -v "$w/FaceNotch.app"; codesign -d -r- "$w/FaceNotch.app"
    python3 tools/dmg.py "$w/FaceNotch.app" apps/cover.png "final/${e#*:}.dmg"
    m=$(mktemp -d); hdiutil attach -nobrowse -readonly -mountpoint "$m" "final/${e#*:}.dmg" >/dev/null
    codesign --verify --strict --deep -v "$m/FaceNotch.app"; xattr -r "$m/FaceNotch.app" | grep -v com.apple.provenance && { echo "Marks on the app"; exit 1; }
    hdiutil detach "$m" -force >/dev/null
done
shasum -a 256 final/*.dmg; ls -l final
