#!/bin/bash
# Only for the build machine, which is thrown away afterwards: gives the app its permissions, then lets
# it record the screen, turn down a sound, lock the screen and try a wrong password.
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Not on your own Mac"; exit 1; }
csrutil status
export TEST_OUT="$PWD/out"
exe="$PWD/build/FaceNotch.app/Contents/MacOS/FaceNotch"
allow() { # which database, then the permissions
    db=$1; shift
    for s in "$@"; do
        sudo sqlite3 "$db" "INSERT OR REPLACE INTO access (service,client,client_type,auth_value,auth_reason,auth_version) VALUES ('$s','app.faceunlock.mac',0,2,3,1),('$s','$exe',1,2,3,1);"
    done
}
allow "/Library/Application Support/com.apple.TCC/TCC.db" kTCCServiceAccessibility kTCCServicePostEvent kTCCServiceScreenCapture
allow "$HOME/Library/Application Support/com.apple.TCC/TCC.db" kTCCServiceAudioCapture
sudo killall tccd 2>/dev/null; sleep 1
# Opened like a person would, because otherwise macOS asks about the shell's permissions instead of the app's.
run() {
    rm -f out/run.txt; touch out/run.txt
    open -n -W --env "TEST_OUT=$TEST_OUT" --stdout "$PWD/out/run.txt" --stderr "$PWD/out/run.txt" "build/FaceNotch.app" --args --test - "$1" & p=$!
    ( sleep 60; pkill -f -- "--test - $1" ) & wait $p
    cat out/run.txt; n=$(grep -c FAILED out/run.txt); rm -f out/run.txt; return "$n"
}
python3 - <<'P'
import math, struct, wave
w = wave.open("out/tone.wav", "wb"); w.setnchannels(2); w.setsampwidth(2); w.setframerate(48000)
w.writeframes(b"".join(struct.pack("<hh", *[int(12000 * math.sin(i * 0.0576))] * 2) for i in range(48000 * 12))); w.close()
P
plain="$PWD/build/noai/FaceNotch.app/Contents/MacOS/FaceNotch"
"$plain" --test build/models; c=$?
mkdir -p out/noai; "$plain" --shots out/noai build/models/photo2.png --few & p=$!; ( sleep 45; kill $p 2>/dev/null ) & wait $p
only="$PWD/build/only/FaceNotch.app/Contents/MacOS/FaceNotch"
"$only" --test build/models || c=1
cat build/only/FaceNotch.app/Contents/Resources/Credits.txt | head -5
mkdir -p out/only; "$only" --shots out/only build/models/photo2.png --few & p=$!; ( sleep 60; kill $p 2>/dev/null ) & wait $p
bare="$PWD/build/bare/FaceNotch.app/Contents/MacOS/FaceNotch"
"$bare" --test build/models || c=1
mkdir -p out/bare; "$bare" --shots out/bare build/models/photo2.png --few & p=$!; ( sleep 60; kill $p 2>/dev/null ) & wait $p
face="$PWD/build/face/FaceNotch.app/Contents/MacOS/FaceNotch"
"$face" --test build/models || c=1
mkdir -p out/face; "$face" --shots out/face build/models/photo2.png --few & p=$!; ( sleep 60; kill $p 2>/dev/null ) & wait $p
# Another copy explains what macOS is about to ask, and the edition with only the notch deletes it without asking.
limit() { "$@" & p=$!; ( sleep 15; kill $p 2>/dev/null && screencapture -x out/waiting.png ) & wait $p; }
kept() { security find-generic-password -s "Face Unlock" >/dev/null 2>&1; }
support="$HOME/Library/Application Support/Face Unlock"
limit "$exe" --test - --plant || c=1
limit "$plain" --test - --left || c=1
rows() { sudo sqlite3 "/Library/Application Support/com.apple.TCC/TCC.db" "SELECT count(*) FROM access WHERE client='app.faceunlock.mac' AND service IN ('kTCCServiceAccessibility','kTCCServicePostEvent')"; }
ditto build/noai/FaceNotch.app /Applications/FaceNotch.app; open -n /Applications/FaceNotch.app; sleep 5
screencapture -x out/noai/explained.png; pkill -f "^/Applications/FaceNotch.app"; rm -rf /Applications/FaceNotch.app
kept && echo "ok     nothing is lost before the answer" || { echo "FAILED nothing is lost before the answer"; c=1; }
echo "permissions before: $(rows)"
ditto build/only/FaceNotch.app /Applications/FaceNotch.app; open -n /Applications/FaceNotch.app; sleep 8
screencapture -x out/only/switched.png
pgrep -f "^/Applications/FaceNotch.app" >/dev/null && echo "ok     stays open" || { echo "FAILED stays open"; c=1; }
echo "permissions after: $(rows)"; tccutil reset Accessibility app.faceunlock.mac; echo "again by hand: $?, $(rows)"
sudo sqlite3 "/Library/Application Support/com.apple.TCC/TCC.db" "SELECT service, auth_value, auth_reason FROM access WHERE client='app.faceunlock.mac'"
pkill -f "^/Applications/FaceNotch.app"; rm -rf /Applications/FaceNotch.app
if kept || [ -e "$support/faces.dat" ] || [ -e "$support/visitors" ] || [ -e "$support/claude-key.dat" ]; then echo "FAILED only the notch leaves no password or face"; c=1; else echo "ok     only the notch leaves no password or face"; fi
security delete-generic-password -s "Face Unlock" >/dev/null 2>&1; rm -rf "$support"
allow "/Library/Application Support/com.apple.TCC/TCC.db" kTCCServiceAccessibility kTCCServicePostEvent kTCCServiceScreenCapture
sudo killall tccd 2>/dev/null; sleep 1
# The app under its old name makes way for the new one.
ditto build/noai/FaceNotch.app "/Applications/Face Unlock.app"; open "/Applications/Face Unlock.app"; sleep 4
ditto build/FaceNotch.app /Applications/FaceNotch.app; open -n /Applications/FaceNotch.app; sleep 8
if [ ! -e "/Applications/Face Unlock.app" ] && pgrep -f "^/Applications/FaceNotch.app" && ! pgrep -f "^/Applications/Face Unlock.app"; then echo "ok     takes the place of the old name"; else echo "FAILED takes the place of the old name"; c=1; fi
pkill -f "^/Applications/FaceNotch.app"; rm -rf /Applications/FaceNotch.app
# What people see when they open the download
open out/FaceNotch-Mac.dmg; sleep 5; screencapture -x out/dmg.png; hdiutil detach -quiet /Volumes/FaceNotch
# And at the first opening of something downloaded, for the guide
spctl --status; sudo spctl --global-enable 2>/dev/null
ditto build/FaceNotch.app /Applications/FaceNotch.app; xattr -w com.apple.quarantine "0081;$(printf %x "$(date +%s)");Safari;$(uuidgen)" /Applications/FaceNotch.app
open /Applications/FaceNotch.app & sleep 7; screencapture -x out/first-open.png
osascript -e 'tell application "System Events" to tell process "CoreServicesUIAgent" to click button "Done" of window 1' || {
    echo 'import CoreGraphics; import Foundation; let p = CGPoint(x: 512, y: 384); for t in [CGEventType.mouseMoved, .leftMouseDown, .leftMouseUp] { CGEvent(mouseEventSource: nil, mouseType: t, mouseCursorPosition: p, mouseButton: .left)?.post(tap: .cghidEventTap); usleep(80_000) }' > build/click.swift
    xcrun swiftc build/click.swift -o build/click && build/click; }
sleep 2; pkill -f "^/Applications/FaceNotch.app"
open "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Security"; sleep 8; screencapture -x out/open-anyway.png; pkill -x "System Settings"; rm -rf /Applications/FaceNotch.app
# A newer version comes out of a disk image and takes the place of this one.
newer() { # from, name, who signs
    rm -rf build/new; mkdir -p build/new; ditto "$1" build/new/FaceNotch.app
    plutil -replace CFBundleShortVersionString -string 9.9 build/new/FaceNotch.app/Contents/Info.plist
    codesign -f -s "$3" build/new/FaceNotch.app 2>/dev/null; hdiutil create -quiet -ov -srcfolder build/new -volname FaceNotch -format UDZO "build/$2.dmg"
}
newer build/FaceNotch.app good "${SIGN:--}"; newer build/noai/FaceNotch.app noai "${SIGN:--}"; newer build/FaceNotch.app stranger -
rm -rf build/new; mkdir build/new; ditto build/FaceNotch.app build/new/FaceNotch.app; plutil -replace CFBundleShortVersionString -string 9.9 build/new/FaceNotch.app/Contents/Info.plist
hdiutil create -quiet -ov -srcfolder build/new -volname FaceNotch -format UDZO build/changed.dmg
there=/Applications/FaceNotch.app; ditto build/FaceNotch.app $there
version() { plutil -extract CFBundleShortVersionString raw $there/Contents/Info.plist; }
now=$(version)
for d in build/noai build/stranger build/changed out/FaceNotch-Mac; do
    "$there/Contents/MacOS/FaceNotch" --test - --update "$PWD/$d.dmg"
    [ "$(version)" = "$now" ] && echo "ok     doesn't take $(basename $d)" || { echo "FAILED doesn't take $(basename $d)"; c=1; }
done
"$there/Contents/MacOS/FaceNotch" --test - --update "$PWD/build/good.dmg"
if [ "$(version)" = 9.9 ] && codesign --verify --strict --deep $there; then echo "ok     takes the newer version"; else echo "FAILED takes the newer version"; c=1; fi
open -n $there --args --updated; sleep 3; screencapture -x out/updated.png; sleep 4
pgrep -f "^$there" >/dev/null && echo "ok     the new version opens" || { echo "FAILED the new version opens"; c=1; }
pkill -f "^$there"
# The same with a certificate this machine doesn't trust, because other people's Macs don't trust ours either
k="$RUNNER_TEMP/other.keychain-db"; ssl=/usr/bin/openssl
$ssl req -x509 -newkey rsa:2048 -nodes -days 30 -subj "/CN=Nobody" -addext "keyUsage=critical,digitalSignature" -addext "extendedKeyUsage=critical,codeSigning" -keyout build/o.key -out build/o.pem 2>/dev/null
$ssl rsa -in build/o.key -out build/o2.key 2>/dev/null
security create-keychain -p x "$k"; security unlock-keychain -p x "$k"; security set-keychain-settings "$k"
security import build/o2.key -k "$k" -T /usr/bin/codesign; security import build/o.pem -k "$k" -T /usr/bin/codesign
security set-key-partition-list -S apple-tool:,apple:,codesign: -s -k x "$k" >/dev/null
security list-keychains -d user -s "$k" $(security list-keychains -d user | tr -d '"')
other=$($ssl x509 -in build/o.pem -noout -fingerprint -sha1 | cut -d= -f2 | tr -d :)
newer build/FaceNotch.app other "$other"
rm -rf $there; ditto build/FaceNotch.app $there; codesign -f -s "$other" $there; codesign -d -r- $there
"$there/Contents/MacOS/FaceNotch" --test - --update "$PWD/build/good.dmg"; [ "$(version)" = "$now" ] && echo "ok     doesn't take another key" || { echo "FAILED doesn't take another key"; c=1; }
"$there/Contents/MacOS/FaceNotch" --test - --update "$PWD/build/other.dmg"; [ "$(version)" = 9.9 ] && echo "ok     takes it without trust in the certificate" || { echo "FAILED takes it without trust in the certificate"; c=1; }
ls /Volumes; rm -rf $there build/*.dmg build/o.* build/o2.key
run --tools; a=$?
rm -f out/tone.wav
run --lock; b=$?
exit $((a + b + c))
