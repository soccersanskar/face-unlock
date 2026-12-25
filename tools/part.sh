#!/bin/bash
# Only for the build machine: one part of the tests, with apps that were built before.
set -uo pipefail
mkdir -p out build; export TEST_OUT="$PWD/out"
x=$(ls -d /Applications/Xcode_26*.app 2>/dev/null | sort -V | tail -1); [ -z "$x" ] || export DEVELOPER_DIR=$x
for k in ai noai only bare face; do d=build/$k; [ $k = ai ] && d=build; mkdir -p $d; ditto -x -k apps/$k.zip $d; done
app=Contents/MacOS/FaceNotch
case $1 in
cutouts)
    xcrun swiftc -Onone -swift-version 5 -target arm64-apple-macos14.0 -module-name FaceUnlock Sources/*.swift -o build/FaceNotch.app/$app && codesign -f -s - build/FaceNotch.app && build/FaceNotch.app/$app --test - --cutouts;;
screens) bash tools/screens.sh;;
few)
    c=0
    for k in noai only bare face; do
        echo "=== $k"; "build/$k/FaceNotch.app/$app" --test - || c=1
        mkdir -p out/$k; "build/$k/FaceNotch.app/$app" --shots out/$k "" --few & p=$!; ( sleep 60; kill $p 2>/dev/null ) & wait $p
    done
    exit $c;;
esac
