#!/bin/bash
# Only for the build machine: puts the newest code into an app that's built already and tries one part of it.
set -uo pipefail
cd "$(dirname "$0")/.."; mkdir -p out x
unzip -q apps/ai.zip -d x; app=x/FaceNotch.app
xcrun swiftc -O -wmo -swift-version 5 -target arm64-apple-macos14.0 -module-name FaceUnlock Sources/*.swift -o "$app/Contents/MacOS/FaceNotch" || exit 1
codesign -f -s - "$app"
"$app/Contents/MacOS/FaceNotch" --shots out x --"$1" 2>&1 & p=$!; ( sleep 180; kill $p 2>/dev/null ) & wait $p
