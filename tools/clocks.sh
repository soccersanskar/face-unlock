#!/bin/bash
# Only for the build machine: the clock on the desktop with a second screen, in each of the choices, and what one clock costs against two.
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Not on your own Mac"; exit 1; }
mkdir -p out/clocks build; app=/Applications/FaceNotch.app; id=app.faceunlock.mac
[ -x build/second ] || clang -fobjc-arc -Wno-objc-method-access -undefined dynamic_lookup -framework Cocoa tools/second.m -o build/second || exit 1
rm -rf "$app"; ditto build/noai/FaceNotch.app "$app"
defaults write $id setUp -bool true; defaults write $id toured -bool true; defaults write $id face -bool false; defaults write $id screen -int 0
desk() { defaults write $id desk -data "$(printf '{"on":%s,"kind":0,"size":100,"screen":%s}' "$1" "$2" | xxd -p | tr -d '\n')"; }
cat > build/list.swift <<'E'
import AppKit
for w in CGWindowListCopyWindowInfo([.optionAll], kCGNullWindowID) as! [[String: Any]] where ["FaceNotch", "WallpaperAgent", "Finder", "Dock", "Wallpaper"].contains(w["kCGWindowOwnerName"] as? String ?? "") {
    print("window", w["kCGWindowOwnerName"]!, w["kCGWindowLayer"]!, w["kCGWindowAlpha"]!, w["kCGWindowIsOnscreen"] ?? 0, (w["kCGWindowBounds"] as! [String: Any]).map { "\($0.key)\($0.value)" }.sorted().joined(separator: " "))
}
E
swiftc build/list.swift -o build/list 2>/dev/null
shot() { rm -f "out/clocks/$1-main.png" "out/clocks/$1-second.png"; screencapture -x "out/clocks/$1-main.png" "out/clocks/$1-second.png"; echo "$1"; build/list | grep "FaceNotch -"; }
begin() { pkill -f "$app"; sleep 1; open "$app"; sleep 6; }
seconds() { ps -o time= -p "$(pgrep -f "$app" | head -1)" | awk -F: '{print $1 * 60 + $2}'; }
# Three whole minutes, so three redraws, after it has settled.
cost() { sleep 12; local a b; a=$(seconds); sleep 180; b=$(seconds); echo "cost  $1: $(echo "$b - $a" | bc) s of processor in 3 minutes, $(footprint "$(pgrep -f "$app" | head -1)" 2>/dev/null | grep -m1 -o 'Footprint: [0-9.]* [KM]B')"; }
build/second 1500 & v=$!; sleep 4
desk true 1; begin; shot main
desk true 2; begin; shot second
desk true 0; begin; shot all
kill $v; sleep 4; shot unplugged-all
build/second 1500 & v=$!; sleep 5; shot plugged-again
kill $v; sleep 4; desk true 2; begin; shot second-gone
build/second 1500 & v=$!; sleep 5; shot second-back
[ "${1:-}" = seen ] && { kill $v; pkill -f "$app"; exit 0; }
desk false 0; begin; cost "no clock   "
desk true 1; begin; cost "one clock  "
desk true 0; begin; cost "two clocks "
kill $v; pkill -f "$app"; defaults delete $id desk; rm -rf "$app"; true
