#!/bin/bash
# Only for the build machine, which is thrown away afterwards: switches our dock on and off with the real app and looks
# whether Apple's Dock is afterwards what it was, also when the app is ended by force.
# Give it the built app, or it takes build/FaceNotch.app. Pictures go to out/.
#
# What the app reads at its start, in app.faceunlock.mac:
#   dock      data, JSON: {"on":true,"side":0,"hides":false,"screen":1,"size":100,"names":true,"previews":true,"badges":true,
#             "song":true,"signs":true,"time":true,"firm":false,"apps":["/path.app"],"folders":["/path"]}
#             What's left out is as at first. side 0 bottom, 1 left, 2 right. screen 0 all, 1 main, 2 second. firm keeps
#             Apple's Dock away from the edge, with one restart of it.
#   dockWas   written by the app itself: how Apple's Dock was. It's only there while ours is on.
#   setUp, toured   both true, so that no window opens and nobody is shown around.
# What the program says without opening: --dock-state, --dock-test, --dock-shots <folder>
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Not on your own Mac"; exit 1; }
cd "$(dirname "$0")/.."; mkdir -p out
from="${1:-build/FaceNotch.app}"; app=/Applications/FaceNotch.app; exe="$app/Contents/MacOS/FaceNotch"; id=app.faceunlock.mac; bad=0
say() { if [ "$1" = 0 ]; then echo "ok     $2"; else echo "FAILED $2 ($(state))"; bad=$((bad + 1)); fi; }
state() { "$exe" --dock-state; }
hidden() { state | grep -q "hidden=$1 "; }
# The setting itself. Never set means the same as off.
kept() { case "$(defaults read com.apple.dock autohide 2>/dev/null || echo 0)" in 1|true) echo true;; *) echo false;; esac; }
delay() { defaults read com.apple.dock autohide-delay 2>/dev/null || echo none; }
soon() { local end=$(($(date +%s) + $1)); shift; while :; do "$@" && return 0; [ "$(date +%s)" -gt $end ] && return 1; sleep 0.1; done; }
back() { hidden "$1" && [ "$(kept)" = "$1" ] && [ "$(delay)" = "$2" ] && state | grep -q noted=false; }
runs() { pgrep -f "^$exe" | while read -r p; do ps -o args= -p "$p" | grep -q -- --dock-watch || echo "$p"; done | head -1; }
watcher() { pgrep -f -- "--dock-watch $1" >/dev/null; }
alone() { ! pgrep -f "^$exe" >/dev/null; }
book() { defaults write $id dock -data "$(printf %s "$1" | xxd -p | tr -d '\n')"; }
on() { open -n "$app"; soon 12 hidden true; }

pkill -9 -f "^$exe"; rm -rf "$app"; ditto "$from" "$app"
defaults write $id setUp -bool true; defaults write $id toured -bool true
echo "macOS $(sw_vers -productVersion), $(state)"
"$exe" --dock-shots out/dock
"$exe" --dock-test; say $? "in one run, on and off"

for was in false true; do
    # Set the way a person would, and Apple's Dock knows it.
    defaults write com.apple.dock autohide -bool $was; killall Dock; sleep 3
    before=$(delay); hidden $was; say $? "Apple's Dock begins with hiding $was"
    for firm in false true; do
        name="hiding $was, firm $firm"
        book "{\"on\":true,\"firm\":$firm}"
        on; say $? "$name: hides when the app starts"
        p=$(runs); soon 3 watcher "$p"; say $? "$name: the watcher is there"
        sleep 3; screencapture -x "out/dock-on-$was-$firm.png"
        kill -9 "$p"; soon 3 back $was "$before"; say $? "$name: back within 3 seconds of being ended by force"
        soon 3 alone; say $? "$name: the watcher is gone too"
        on; sleep 2; osascript -e "tell application id \"$id\" to quit" || kill "$(runs)"
        soon 10 back $was "$before"; say $? "$name: back after quitting"
        soon 5 alone; pkill -9 -f "^$exe"
        # Both at once, as when the power fails: only the next start can help.
        on; sleep 1; pkill -9 -f "^$exe"; sleep 1
        book '{"on":false}'; open -n "$app"; soon 12 back $was "$before"; say $? "$name: back with the next start"
        pkill -9 -f "^$exe"; sleep 1
    done
    # A second copy takes over, as after an update.
    book '{"on":true}'; on; first=$(runs); sleep 2
    open -n "$app" --args --updated; sleep 5; kill -9 "$first"; sleep 3
    hidden true; say $? "hiding $was: stays hidden while the next copy has it"
    pkill -f "^$exe"; soon 5 back $was "$before"; say $? "hiding $was: back when that one is told to end"
    pkill -9 -f "^$exe"
    # At the sides
    for side in 1 2; do book "{\"on\":true,\"side\":$side}"; on; sleep 3; screencapture -x "out/dock-side-$side-$was.png"; kill -9 "$(runs)"; soon 3 back $was "$before"; say $? "hiding $was, side $side: back"; done
done
defaults delete $id dock 2>/dev/null; defaults delete com.apple.dock autohide 2>/dev/null; killall Dock; rm -rf "$app"
[ $bad = 0 ] && echo "All good" || echo "$bad failed"
exit $bad
