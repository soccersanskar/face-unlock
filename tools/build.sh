#!/bin/bash
# Builds "build/FaceNotch.app" for Apple silicon. Needs Xcode, cmake and python with the packages in the workflow.
# ./tools/build.sh compile   only compiles, to find mistakes quickly
# ./tools/build.sh           everything, all editions: build/ has the one with AI, build/noai/ the one without,
#                          build/only/ and build/bare/ the ones with only the notch, and build/face/ the one with only face unlock.
#                          SIGN names the certificate, without it the app is signed for this Mac only
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p build out
exec > >(tee -a out/log.txt) 2>&1
# Whisper for the voice commands: whisper.cpp's own build, one version, checked. The edition with only face unlock goes without.
wv=1.9.1; wsum=8c3ecbe73f48b0cb9318fc3058264f951ab336fd530e82c4ccdd2298d1311a4c
if [ "$(cat build/whisper/version 2>/dev/null)" != $wv ]; then
    rm -rf build/whisper; mkdir -p build/whisper
    curl -sSfL --retry 3 --max-time 300 -o build/whisper/all.zip "https://github.com/ggml-org/whisper.cpp/releases/download/v$wv/whisper-v$wv-xcframework.zip"
    echo "$wsum  build/whisper/all.zip" | shasum -a 256 -c -
    unzip -q build/whisper/all.zip 'build-apple/whisper.xcframework/macos-arm64_x86_64/whisper.framework/*' -d build/whisper/all
    ditto build/whisper/all/build-apple/whisper.xcframework/macos-arm64_x86_64/whisper.framework build/whisper/whisper.framework
    rm -rf build/whisper/all build/whisper/all.zip; echo $wv > build/whisper/version
fi
w="-F build/whisper"
if [ "${1:-}" = compile ]; then
    for e in "" "-D NOAI" "-D NOTCHONLY" "-D NOTCHONLY -D NOAI" "-D FACEONLY"; do xcrun swiftc -typecheck $w $e -swift-version 5 -target arm64-apple-macos14.0 -module-name FaceUnlock Sources/*.swift & p="${p:-} $!"; done; for i in $p; do wait $i; done
    exit 0
fi
# Each edition is the same source with other parts left out.
p=""
make() { local to=$1; shift; xcrun swiftc -O -wmo $w "$@" -swift-version 5 -target arm64-apple-macos14.0 -module-name FaceUnlock Sources/*.swift -o "$to" & p="$p $!"; }
l="-framework whisper -Xlinker -rpath -Xlinker @executable_path/../Frameworks"
make build/faceunlock $l
make build/faceunlock-noai $l -D NOAI
make build/faceunlock-only $l -D NOTCHONLY
make build/faceunlock-bare $l -D NOTCHONLY -D NOAI
make build/faceunlock-face -D FACEONLY
for i in $p; do wait $i; done
# What only a debugger needs isn't shipped.
strip -x build/faceunlock build/faceunlock-noai build/faceunlock-only build/faceunlock-bare build/faceunlock-face
codesign -f -s - build/faceunlock build/faceunlock-noai build/faceunlock-only build/faceunlock-bare build/faceunlock-face

[ -d build/models/yunet.mlpackage ] && [ -f build/models/dim.json ] || python3 tools/models.py build/models
if [ ! -d build/adapter/MediaRemoteAdapter.framework ]; then
    rm -rf build/mra
    git clone -q https://github.com/ungive/mediaremote-adapter build/mra
    git -C build/mra checkout -q 9e9dcbe4f05e322a35e818c256b3e960c3a74f28
    cmake -S build/mra -B build/adapter -DCMAKE_BUILD_TYPE=Release -DCMAKE_OSX_DEPLOYMENT_TARGET=14.0 >/dev/null
    cmake --build build/adapter --target MediaRemoteAdapter >/dev/null
    cp build/mra/bin/mediaremote-adapter.pl build/adapter/
fi

app="build/FaceNotch.app"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources/Models" "$app/Contents/Frameworks"
cp build/faceunlock "$app/Contents/MacOS/FaceNotch"
cp Resources/Info.plist "$app/Contents/"
cp Resources/scene/*.jpg "$app/Contents/Resources/"
cp Resources/Credits.txt Resources/Apache-2.0.txt Resources/letters.txt build/adapter/mediaremote-adapter.pl "$app/Contents/Resources/"
[ -f build/fonts/Pixel-Bold.ttf ] || { python3 -m pip install -q fonttools==4.60.1; python3 tools/fonts.py build/fonts; }
cp -R build/fonts "$app/Contents/Resources/fonts"
mkdir "$app/Contents/Resources/walls"; cp Resources/walls/*.webp Resources/walls/*.mp4 Resources/walls/walls.json "$app/Contents/Resources/walls/"
# What Google knows the app by. Without it, the calendar page offers the calendar's address only.
[ -z "${GOOGLE_CLIENT:-}" ] || printf %s "$GOOGLE_CLIENT" > "$app/Contents/Resources/google.json"
ditto build/adapter/MediaRemoteAdapter.framework "$app/Contents/Frameworks/MediaRemoteAdapter.framework"
# Only the part for Apple silicon, without what's only for compiling.
wf="$app/Contents/Frameworks/whisper.framework"
ditto build/whisper/whisper.framework "$wf"
lipo "$wf/Versions/A/whisper" -thin arm64 -output build/whisper/thin && cp build/whisper/thin "$wf/Versions/A/whisper"
rm -rf "$wf/Headers" "$wf/Modules" "$wf/Versions/A/Headers" "$wf/Versions/A/Modules"
cp Resources/silero-vad.bin "$app/Contents/Resources/"
for m in yunet sface minifasnet minifasnet_se minifas_se; do xcrun coremlc compile build/models/$m.mlpackage "$app/Contents/Resources/Models" >/dev/null; done
cp Resources/tray.png "$app/Contents/Resources/"
iconutil -c icns Resources/AppIcon.iconset -o "$app/Contents/Resources/AppIcon.icns"

# Xcode's tools leave marks on some files, and nothing but the app should travel.
xattr -cr "$app"
codesign -f -s "${SIGN:--}" "$app/Contents/Frameworks/MediaRemoteAdapter.framework"
codesign -f -s "${SIGN:--}" "$wf"
plain="build/noai/FaceNotch.app"
rm -rf build/noai; mkdir -p build/noai
ditto "$app" "$plain"
cp build/faceunlock-noai "$plain/Contents/MacOS/FaceNotch"
# Without face unlock it needs the camera only for the mirror, no models and no thanks for them.
only="build/only/FaceNotch.app"
rm -rf build/only; mkdir -p build/only
ditto "$app" "$only"
cp build/faceunlock-only "$only/Contents/MacOS/FaceNotch"
rm -r "$only/Contents/Resources/Models" "$only/Contents/Resources/Apache-2.0.txt"
plutil -replace NSCameraUsageDescription -string "FaceNotch shows you in the mirror. Pictures never leave this Mac." "$only/Contents/Info.plist"
sed -i '' -E '/^(YuNet |SFace |MiniFASNet|face-antispoof|The Apache 2|The models were|YuNet,|Glance,)/d' "$only/Contents/Resources/Credits.txt"
# The same without AI
bare="build/bare/FaceNotch.app"
rm -rf build/bare; mkdir -p build/bare
ditto "$only" "$bare"
cp build/faceunlock-bare "$bare/Contents/MacOS/FaceNotch"
# Without a notch there's no music, and nothing is asked for but the camera.
face="build/face/FaceNotch.app"
rm -rf build/face; mkdir -p build/face
ditto "$app" "$face"
cp build/faceunlock-face "$face/Contents/MacOS/FaceNotch"
rm -r "$face/Contents/Frameworks" "$face/Contents/Resources/mediaremote-adapter.pl" "$face/Contents/Resources/silero-vad.bin"
sed -i '' -E '/^(whisper\.cpp|The Whisper |Silero )/d' "$face/Contents/Resources/Credits.txt"
rm -rf "$face/Contents/Resources/google.json" "$face/Contents/Resources/walls" "$face/Contents/Resources/letters.txt"
for k in $(plutil -p "$face/Contents/Info.plist" | sed -n 's/^  "\(NS[A-Za-z]*UsageDescription\)".*/\1/p' | grep -vE 'NSCamera|NSDownloadsFolder|NSDesktopFolder'); do plutil -remove "$k" "$face/Contents/Info.plist"; done
# An update only takes the place of the same edition.
plutil -insert FaceNotchEdition -string ai "$app/Contents/Info.plist"
plutil -insert FaceNotchEdition -string noai "$plain/Contents/Info.plist"
plutil -insert FaceNotchEdition -string only "$only/Contents/Info.plist"
plutil -insert FaceNotchEdition -string bare "$bare/Contents/Info.plist"
plutil -insert FaceNotchEdition -string face "$face/Contents/Info.plist"
for a in "$app" "$plain" "$only" "$bare" "$face"; do
    codesign -f -s "${SIGN:--}" "$a"
    codesign --verify --strict --deep "$a"
    codesign -d -r- "$a"
done

# The disk images people download
python3 -c 'import dmgbuild' 2>/dev/null || python3 -m pip install -q dmgbuild==1.6.7
rm -rf build/cover; mkdir -p build/cover
DYLD_FRAMEWORK_PATH=build/whisper build/faceunlock --cover build/cover
python3 tools/dmg.py "$app" build/cover/cover.png out/FaceNotch-Mac.dmg
python3 tools/dmg.py "$plain" build/cover/cover.png out/FaceNotch-Mac-NoAI.dmg
python3 tools/dmg.py "$only" build/cover/cover.png out/FaceNotch-Mac-NotchOnly.dmg
python3 tools/dmg.py "$bare" build/cover/cover.png out/FaceNotch-Mac-NotchOnly-NoAI.dmg
python3 tools/dmg.py "$face" build/cover/cover.png out/FaceNotch-Mac-FaceOnly.dmg
# The app has to be whole where people get it, not only here.
for f in out/*.dmg; do
    m=$(mktemp -d); hdiutil attach -nobrowse -readonly -mountpoint "$m" "$f" >/dev/null
    codesign --verify --strict --deep "$m/FaceNotch.app"
    marks=$(xattr -r "$m/FaceNotch.app" | grep -v com.apple.provenance || true)
    [ -z "$marks" ] || { echo "Marks on the app in $f:"; echo "$marks"; exit 1; }
    hdiutil detach "$m" -force >/dev/null
done
ls -l out/*.dmg; du -sk "$app" "$plain" "$only" "$bare" "$face"
