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
hang)
    curl -sSfL -o old.dmg https://github.com/soccersanskar/face-unlock/releases/download/mac-v1.4/FaceNotch-Mac.dmg
    mkdir -p /tmp/old; hdiutil attach old.dmg -mountpoint /tmp/old -nobrowse -quiet; to=/Applications/FaceNotch.app; rm -rf "$to"; ditto build/FaceNotch.app "$to"
    open -g /tmp/old/FaceNotch.app; sleep 5; open -n "$to"
    for i in $(seq 1 10); do sleep 2; echo "after $((i * 2)) s:"; ps -axo pid,etime,command | grep "FaceNotch.app/Contents/MacOS" | grep -v grep; done
    screencapture -x out/hang.png; [ "$(pgrep -f FaceNotch.app/Contents/MacOS | wc -l)" -eq 1 ] && pgrep -f "$to" >/dev/null && echo "ok     the old copy made way" || { echo "FAILED the old copy made way"; exit 1; };;
rest)
    # Only the closed notch, after the setup, this one next to the public one.
    curl -sSfL -o old.dmg https://github.com/soccersanskar/face-unlock/releases/download/mac-v1.5/FaceNotch-Mac.dmg
    mkdir -p /tmp/old; hdiutil attach old.dmg -mountpoint /tmp/old -nobrowse -quiet; to=/Applications/FaceNotch.app; id=app.faceunlock.mac
    defaults write $id setUp -bool true; defaults write $id toured -bool true; defaults write $id face -bool false; defaults write $id updates -bool false
    used() { ps -axo time,command | grep "$to/Contents/MacOS" | grep -v grep | awk '{n=split($1,t,":"); s=0; for(i=1;i<=n;i++) s=s*60+t[i]; print s; exit}'; }
    for k in old new old new; do
        pkill -f "$to"; sleep 1; rm -rf "$to"; if [ $k = old ]; then ditto /tmp/old/FaceNotch.app "$to"; else ditto build/FaceNotch.app "$to"; fi
        open "$to"; sleep 25; screencapture -x "out/$k.png"; u=$(used); sleep 40; n=$(used); echo "$k at rest: $(echo "($n-$u)/0.4" | bc -l | cut -c1-5)% of one processor, memory $(ps -axo rss,command | grep "$to/Contents/MacOS" | grep -v grep | awk '{print int($1/1024); exit}') MB"
    done;;
few)
    c=0
    for k in noai only bare face; do
        echo "=== $k"; "build/$k/FaceNotch.app/$app" --test - || c=1
        mkdir -p out/$k; "build/$k/FaceNotch.app/$app" --shots out/$k "" --few & p=$!; ( sleep 60; kill $p 2>/dev/null ) & wait $p
    done
    exit $c;;
esac
