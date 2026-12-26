#!/bin/bash
# Only for the build machine: macOS' own glass over two of the wallpapers, on a second screen with two pixels to a point.
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Not on your own Mac"; exit 1; }
mkdir -p out build; sw_vers
from=$(python3 -c 'import json;print(json.load(open("Resources/walls/walls.json"))["from"])')
for w in anime-lantern-lake calm-first-snow; do curl -sSfL -o "build/$w.webp" "$from$w.webp" || curl -sSfL -o "build/$w.webp" "${from}full/$w.webp"; done; ls -l build
clang -fobjc-arc -Wno-objc-method-access -undefined dynamic_lookup -framework Cocoa tools/second.m -o build/second && swiftc tools/glass.swift -o build/glass || exit 1
# These machines come with "Reduce transparency" on, and then there is no glass at all.
for k in reduceTransparency increaseContrast; do defaults write com.apple.universalaccess $k -bool false || sudo defaults write "$HOME/Library/Preferences/com.apple.universalaccess" $k -bool false; done
defaults read com.apple.universalaccess reduceTransparency; defaults write com.apple.Accessibility EnhancedBackgroundContrastEnabled -bool false; killall cfprefsd universalaccessd 2>/dev/null; sleep 2
FINE=1 build/second 100 & v=$!; sleep 4
build/glass build out > out/positions.txt; cat out/positions.txt; kill $v
