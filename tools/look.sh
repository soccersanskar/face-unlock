#!/bin/bash
# Only for the build machine: is the clock really on the desktop, and if not, why.
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Not on your own Mac"; exit 1; }
mkdir -p out build; app=/Applications/FaceNotch.app; id=app.faceunlock.mac
cat > build/size.swift <<'E'
import AppKit
import SwiftUI
let a = NSApplication.shared
MainActor.assumeIsolated {
    for (n, o) in [("none", NSHostingSizingOptions([])), ("intrinsic", .intrinsicContentSize), ("standard", .standardBounds)] {
        let h = NSHostingView(rootView: Text("Hello there").font(.system(size: 40)).fixedSize()); h.sizingOptions = o
        let w = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false); w.contentView = h
        print("size ", n, h.fittingSize, h.intrinsicContentSize)
    }
}
E
cat > build/list.swift <<'E'
import AppKit
for w in CGWindowListCopyWindowInfo([.optionAll], kCGNullWindowID) as! [[String: Any]] where ["FaceNotch", "WallpaperAgent", "Finder", "Dock", "Wallpaper"].contains(w["kCGWindowOwnerName"] as? String ?? "") {
    print("window", w["kCGWindowOwnerName"]!, w["kCGWindowLayer"]!, w["kCGWindowAlpha"]!, w["kCGWindowIsOnscreen"] ?? 0, (w["kCGWindowBounds"] as! [String: Any]).map { "\($0.key)\($0.value)" }.sorted().joined(separator: " "))
}
E
swiftc build/size.swift -o build/size && build/size; swiftc build/list.swift -o build/list
rm -rf "$app"; ditto -x -k apps/noai.zip /Applications
defaults write $id setUp -bool true; defaults write $id toured -bool true; defaults write $id face -bool false
defaults write $id desk -data "$(printf '{"on":true,"kind":0,"size":100,"screen":0}' | xxd -p | tr -d '\n')"
defaults read $id desk; open "$app"; sleep 7; build/list; screencapture -x out/one.png; defaults read $id desk
sleep 60; build/list | grep FaceNotch; screencapture -x out/two.png; pkill -f "$app"
