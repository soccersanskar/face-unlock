#!/bin/bash
# Only for the build machine, after tools/start.sh: does a banner of another app stay out of sight while the notch shows it, and is everything as before afterwards?
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Not on your own Mac"; exit 1; }
mkdir -p out; id=app.faceunlock.mac; app=/Applications/FaceNotch.app; db="/Library/Application Support/com.apple.TCC/TCC.db"
rm -rf "$app"; ditto t/new/FaceNotch.app "$app"; codesign -f -s - --deep "$app" 2>/dev/null
for s in kTCCServiceAccessibility kTCCServicePostEvent; do sudo sqlite3 "$db" "INSERT OR REPLACE INTO access (service,client,client_type,auth_value,auth_reason,auth_version) VALUES ('$s','$id',0,2,3,1),('$s','$app/Contents/MacOS/FaceNotch',1,2,3,1);"; done
sudo killall tccd 2>/dev/null; sleep 1
cat > t/where.swift <<'S'
import AppKit
func get(_ e: AXUIElement, _ w: String) -> CFTypeRef? { var v: CFTypeRef?; return AXUIElementCopyAttributeValue(e, w as CFString, &v) == .success ? v : nil }
let close = CommandLine.arguments.contains("close"), full = CommandLine.arguments.contains("full")
guard let p = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.notificationcenterui").first?.processIdentifier else { print("  no Notification Center"); exit(0) }
if !AXIsProcessTrusted() { print("  not trusted") }
var n = 0
func walk(_ e: AXUIElement, _ d: Int) {
    var at = CGPoint.zero
    if let v = get(e, "AXPosition") { AXValueGetValue(v as! AXValue, .cgPoint, &at) }
    let sub = get(e, "AXSubrole") as? String ?? "", id = get(e, "AXIdentifier") as? String ?? "", what = get(e, "AXDescription") as? String ?? "", says = get(e, "AXValue") as? String ?? ""
    let one = sub.hasPrefix("AXNotificationCenter")
    if one { n += 1 }
    if full || one { print(String(repeating: " ", count: d + 2) + "\(get(e, "AXRole") as? String ?? "") \(sub) \(id) at \(Int(at.x)),\(Int(at.y)) | \(what.prefix(90)) | \(says.prefix(60))") }
    if one, close {
        var l: CFArray?; AXUIElementCopyActionNames(e, &l)
        for a in l as? [String] ?? [] where a.contains("Close") || a.contains("Clear") { print("  closing it: \(AXUIElementPerformAction(e, a as CFString).rawValue)"); return }
    }
    if d < 12 { for c in get(e, "AXChildren") as? [AXUIElement] ?? [] { walk(c, d + 1) } }
}
for w in get(AXUIElementCreateApplication(p), "AXWindows") as? [AXUIElement] ?? [] { walk(w, 0) }
print("  banners: \(n)")
S
swiftc t/where.swift -o t/where
say() { osascript -e "display notification \"$2\" with title \"$1\""; }
turn() { # name, words
    echo "$1"; say "$2" "$3"; for k in a b c; do screencapture -x "out/$1-$k.png"; done; for k in 1 2 3; do sleep 0.8; echo " after $k"; t/where; screencapture -x "out/$1-$k.png"; done; sleep 8; echo " later"; t/where
}
# These Macs have it switched off.
pgrep -lf notificationcenterui || echo "no Notification Center"; launchctl enable gui/$(id -u)/com.apple.notificationcenterui.agent; ls /System/Library/LaunchAgents | grep -i notificationcenter
launchctl bootstrap gui/$(id -u) /System/Library/LaunchAgents/com.apple.notificationcenterui.plist; launchctl kickstart gui/$(id -u)/com.apple.notificationcenterui.agent; sleep 4; pgrep -lf -i notificationcenter
say "First" "Only to wake it up"; sleep 9
t/where close; sleep 2; say "Look" "All of it"; sleep 2; t/where full; sleep 8; t/where close; sleep 2
turn 1-without "Anna" "Lunch at one?"
defaults write $id style -data "$(printf '{"alerts":true,"onlyHere":true}' | xxd -p | tr -d '\n')"
("$app/Contents/MacOS/FaceNotch" --quiet > out/app.txt 2>&1 &); sleep 8; echo "allowed: $(sudo sqlite3 "$db" "SELECT service,client,auth_value FROM access WHERE client LIKE '%aceNotch%' OR client='$id'" | tr "\n" " ")"; defaults read $id 2>/dev/null | head -20
turn 2-only-in-the-notch "Ben" "See you at noon"
say "Cara" "And one more"; sleep 1.5; osascript -e 'tell application "System Events" to tell process "ControlCenter" to click (first menu bar item of menu bar 1 whose description is "Clock")' ; sleep 2; echo " list opened"; t/where full; screencapture -x out/3-list.png
osascript -e 'tell application "System Events" to key code 53'; sleep 7
say "Dan" "Just before it quits"; sleep 1.5; pkill -9 -f "$app"; sleep 8; echo " after a crash"; t/where
turn 4-after "Eva" "Back at the side"
