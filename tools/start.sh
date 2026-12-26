#!/bin/bash
# How long the app takes to be there, the version before against this one, on the same Mac. Needs speed-old/Sources and apps/ai.zip.
set -euo pipefail
x=$(ls -d /Applications/Xcode_26*.app 2>/dev/null | sort -V | tail -1 || true); [ -z "$x" ] || export DEVELOPER_DIR=$x
o="-swift-version 5 -target arm64-apple-macos14.0 -module-name FaceUnlock"
for v in old new; do mkdir -p t/$v; ditto -x -k apps/ai.zip t/$v; done
xcrun swiftc -O -wmo $o speed-old/Sources/*.swift -o t/old/FaceNotch.app/Contents/MacOS/FaceNotch & a=$!
xcrun swiftc -O -wmo $o Sources/*.swift -o t/new/FaceNotch.app/Contents/MacOS/FaceNotch & b=$!
wait $a; wait $b
d=app.faceunlock.mac
defaults write $d setUp -bool true; defaults write $d toured -bool true; defaults write $d updates -bool false
defaults write $d known -string "$(plutil -extract CFBundleShortVersionString raw t/new/FaceNotch.app/Contents/Info.plist)"
for i in 1 2 3; do for v in old new; do
    rm -rf /Applications/FaceNotch.app; ditto t/$v/FaceNotch.app /Applications/FaceNotch.app; codesign -f -s - --deep /Applications/FaceNotch.app 2>/dev/null
    # Nothing of it in memory, as after switching the Mac on.
    [ $i -gt 2 ] || { sync; sudo purge; }
    /Applications/FaceNotch.app/Contents/MacOS/FaceNotch --quiet --started > t/say & p=$!
    for k in $(seq 40); do kill -0 $p 2>/dev/null || break; sleep 0.5; done; kill $p 2>/dev/null && echo "$v $i stopped after 20 s"
    sed "s/^/$v $i  /" t/say
done; done
