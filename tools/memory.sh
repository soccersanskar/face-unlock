#!/bin/bash
# Only for the build machine: how much memory the app needs, the public one before next to this one, and what each part adds.
# Needs apps/ai.zip and the tag of the public one.
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Not on your own Mac"; exit 1; }
app=/Applications/FaceNotch.app; exe="$app/Contents/MacOS/FaceNotch"; id=app.faceunlock.mac; mkdir -p t/new out
curl -sSfL -o old.dmg "https://github.com/soccersanskar/face-unlock/releases/download/$1/FaceNotch-Mac.dmg"
hdiutil attach old.dmg -mountpoint /tmp/old -nobrowse -quiet; ditto -x -k apps/ai.zip t/new
data() { defaults write $id "$1" -data "$(printf %s "$2" | xxd -p | tr -d '\n')"; }
fresh() { pkill -9 -f "^$exe"; sleep 1; defaults delete $id 2>/dev/null; for k in setUp toured; do defaults write $id $k -bool true; done; defaults write $id face -bool false; defaults write $id updates -bool false; defaults write $id known -string 9; }
put() { pkill -9 -f "^$exe"; rm -rf "$app"; ditto "$1" "$app"; }
seconds() { ps -o time= -p "$1" | awk -F: '{s=0; for(i=1;i<=NF;i++) s=s*60+$i; print s}'; }
see() {
    open "$app"; sleep 22; local p a b; p=$(pgrep -f "^$exe" | head -1); a=$(seconds "$p"); sleep 20; b=$(seconds "$p")
    printf 'need   %-34s %s, %s%% of a processor\n' "$1" "$(footprint "$p" 2>/dev/null | grep -m1 -o 'Footprint: [0-9.]* [KM]B')" "$(echo "($b - $a) * 5" | bc)"
    [ -z "${2:-}" ] || { footprint "$p" > "out/$2.txt" 2>&1; vmmap -summary "$p" > "out/$2-map.txt" 2>&1; heap -s "$p" 2>/dev/null | head -60 > "out/$2-heap.txt"; screencapture -x "out/$2.png"; }
}
desk='{"on":true,"kind":0,"size":100,"screen":0}'
echo "macOS $(sw_vers -productVersion)"
put /tmp/old/FaceNotch.app; fresh; see "before, only the notch" old; fresh; data desk "$desk"; see "before, with the clock"
put t/new/FaceNotch.app; fresh; see "now, only the notch" new; fresh; data desk "$desk"; see "now, with the clock"
for s in 2 3 4; do fresh; data style "{\"surface\":$s}"; see "now, surface $s"; done
fresh; data widgets "{\"list\":[$(n=0; for k in clock weather calendar batteries music mac; do [ $n = 0 ] || printf ,; printf '{"id":"%s","kind":"%s","size":"small","x":%d,"y":%d}' "$(uuidgen)" $k $((40 + n % 3 * 190)) $((60 + n / 3 * 190)); n=$((n + 1)); done)]}"; see "now, six widgets" widgets
fresh; data moving "{\"choice\":{\"on\":true,\"scene\":\"$2\"},\"films\":[],\"saves\":false,\"screen\":0}"; see "now, a moving wallpaper" moving
fresh; data dock '{"on":true}'; see "now, our dock" dock
osascript -e "tell application id \"$id\" to quit"; sleep 3
fresh; defaults write $id face -bool true; see "now, face unlock on" face
put /tmp/old/FaceNotch.app; fresh; defaults write $id face -bool true; see "before, face unlock on" oldface
put t/new/FaceNotch.app; fresh; "$exe" --memory --quiet > walk.txt & p=$!; ( sleep 185; kill $p 2>/dev/null ) &
until grep -q "a while later, too" walk.txt || ! kill -0 $p 2>/dev/null; do sleep 1; done
footprint $p > out/after.txt 2>&1; vmmap -summary $p > out/after-map.txt 2>&1; heap -s $p 2>/dev/null | head -80 > out/after-heap.txt
wait $p; cat walk.txt
# Who asked for the large pieces that are there all the time.
fresh; MallocStackLogging=1 "$exe" & p=$!; sleep 30; malloc_history $p -allBySize 2>/dev/null | head -60 | cut -c1-1500 > out/large.txt; kill $p
fresh; true
