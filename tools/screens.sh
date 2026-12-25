#!/bin/bash
# Only for the build machine: the notch with a second screen, in each of the choices, and with that screen unplugged.
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Not on your own Mac"; exit 1; }
mkdir -p out/screens build; app=/Applications/FaceNotch.app; id=app.faceunlock.mac
clang -fobjc-arc -Wno-objc-method-access -undefined dynamic_lookup -framework Cocoa tools/second.m -o build/second || exit 1
cat > build/pointer.swift <<'S'
import AppKit
let a = CommandLine.arguments
for s in NSScreen.screens { print("screen", s.frame) }
if a.count > 2, let x = Double(a[1]), let y = Double(a[2]) {
    for k in 0..<12 { CGEvent(mouseEventSource: nil, mouseType: .mouseMoved, mouseCursorPosition: CGPoint(x: x, y: y + Double(11 - k)), mouseButton: .left)?.post(tap: .cghidEventTap); usleep(30_000) }
}
S
swiftc build/pointer.swift -o build/pointer
rm -rf "$app"; ditto build/noai/FaceNotch.app "$app"
defaults write $id setUp -bool true; defaults write $id toured -bool true; defaults write $id face -bool false
shot() { screencapture -x "out/screens/$1-main.png" "out/screens/$1-second.png"; }
windows() { osascript -e 'id of app "FaceNotch"' >/dev/null 2>&1; pgrep -f "$app" >/dev/null && echo "   runs" || echo "   NOT RUNNING"; }
build/second 75 & v=$!; sleep 4; build/pointer 300 400
for m in 0 1 2; do
    pkill -f "$app"; sleep 1; defaults write $id screen -int $m; open "$app"; sleep 5; echo "choice $m"; windows; shot "$m-closed"
done
# On all of them, the one that's pointed at opens.
main=$(build/pointer | awk -F'[(,)]' 'NR==1{print $4}'); w=${main%.*}; w=${w// /}
build/pointer $((w / 2)) 3; sleep 1.5; shot 2-first-open; build/pointer $((w + 800)) 400; sleep 1.5
build/pointer $((w + 800)) 3; sleep 1.5; shot 2-second-open; build/pointer 300 400; sleep 1.5; shot 2-closed-again
kill $v; sleep 4; echo "unplugged"; windows; shot 9-unplugged
pkill -f "$app"; defaults write $id screen -int 0; rm -rf "$app"; true
