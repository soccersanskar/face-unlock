#!/bin/bash
# Only for the build machine: the public download, as it is and with a whole signature, copied by Finder like a person does.
# It never touches passwords or macOS' own security questions; the "opened anyway" mark is set on the file instead.
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Not on your own Mac"; exit 1; }
sw_vers -productVersion; mkdir -p try; cd try
f=FaceNotch-Mac
curl -sSfL -o old.dmg "https://github.com/soccersanskar/face-unlock/releases/download/mac-v1.4/$f.dmg"
hdiutil convert old.dmg -format UDRW -o rw.dmg >/dev/null; m=$(mktemp -d); hdiutil attach -nobrowse -mountpoint "$m" rw.dmg >/dev/null
xattr -d com.apple.FinderInfo "$m/FaceNotch.app"; codesign --verify --strict -v "$m/FaceNotch.app"; hdiutil detach "$m" -force >/dev/null
hdiutil convert rw.dmg -format UDZO -o new.dmg >/dev/null
n=0; shot() { n=$((n+1)); screencapture -x "$(printf %02d $n)-$1.png"; }
up() { ps -axo pid,etime,command | grep "FaceNotch.app/Contents/MacOS" | grep -v grep || echo "   NOT RUNNING"; }
for which in old new; do for mark in none blocked approved; do
    echo "=== $which, $mark"; cp $which.dmg t.dmg
    [ $mark = blocked ] && xattr -w com.apple.quarantine "0083;$(printf %x "$(date +%s)");Safari;$(uuidgen)" t.dmg
    [ $mark = approved ] && xattr -w com.apple.quarantine "01e3;$(printf %x "$(date +%s)");Safari;$(uuidgen)" t.dmg
    open t.dmg; sleep 5; ls -d /Volumes/FaceNotch
    osascript -e 'tell application "Finder" to duplicate item "FaceNotch.app" of disk "FaceNotch" to folder "Applications" of startup disk' 2>&1
    shot $which-$mark-copied
    if [ -d /Applications/FaceNotch.app ]; then
        xattr /Applications/FaceNotch.app; codesign --verify --strict -v /Applications/FaceNotch.app 2>&1 | tail -1
        open /Applications/FaceNotch.app; echo "open: $?"; sleep 7; up; shot $which-$mark-open
    fi
    pkill -f FaceNotch.app/Contents/MacOS; sleep 1; sudo rm -rf /Applications/FaceNotch.app; hdiutil detach /Volumes/FaceNotch -force >/dev/null
done; done
rm -f ./*.dmg
sudo log show --last 4m --style compact --predicate '(process == "Finder" OR process == "DesktopServicesHelper" OR process == "syspolicyd" OR process == "amfid") AND (eventMessage CONTAINS[c] "facenotch" OR eventMessage CONTAINS "8058")' 2>/dev/null | cut -c1-500 > system.txt; head -60 system.txt | cut -c1-330
