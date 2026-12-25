#!/bin/bash
# Only for the build machine: the first start like a person sees it, with System Settings in front after "Open Anyway".
# ./try.sh name file.dmg   It never touches passwords or macOS' own security questions; the mark of an allowed download is set on the file.
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Not on your own Mac"; exit 1; }
name=$1; mkdir -p try; cp "$2" try/t.dmg; cd try; sw_vers -productVersion
shot() { screencapture -x "$name-$1.png"; }
up() { ps -axo pid,etime,command | grep "FaceNotch.app/Contents/MacOS" | grep -v grep || echo "   NOT RUNNING"; }
# What Finder asks of an app that is opened again. Without an answer people read that it isn't running.
again() { osascript -e 'with timeout of 8 seconds' -e 'tell application id "app.faceunlock.mac" to reopen' -e 'end timeout' 2>&1 && echo "   it answers"; }
front() { osascript -e 'tell application "System Events" to name of first process whose frontmost is true' 2>&1; }
press() { osascript - "$1" <<'A' 2>&1
on run {t}
    tell application "System Events" to tell process "FaceNotch"
        repeat with w in windows
            repeat with e in (entire contents of w)
                try
                    if class of e is button and ((name of e is t) or (title of e is t)) then
                        click e
                        return "pressed " & t
                    end if
                end try
            end repeat
        end repeat
        -- The button is the one that Return presses.
        set n to count of windows
        set frontmost to true
        delay 1
        key code 36
        return "pressed Return for " & t & ", windows: " & n
    end tell
end run
A
}
settings() { open "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Security"; sleep 5; }
xattr -w com.apple.quarantine "01e3;$(printf %x "$(date +%s)");Safari;$(uuidgen)" t.dmg
open t.dmg; sleep 5
codesign --verify --strict -v /Volumes/FaceNotch/FaceNotch.app 2>&1 | tail -1
echo "--- from the image, settings in front"; settings; open -g /Volumes/FaceNotch/FaceNotch.app; echo "open: $?"; sleep 6; up; front; shot 1-first
echo "--- opened again"; again; open /Volumes/FaceNotch/FaceNotch.app; echo "open: $?"; sleep 3; up; shot 2-again
echo "--- move and open"; settings; press "Move and open"; sleep 9; up; front; shot 3-moved
[ -d /Applications/FaceNotch.app ] && { xattr -l /Applications/FaceNotch.app; codesign --verify --strict -v /Applications/FaceNotch.app 2>&1 | tail -1; }
again; open /Applications/FaceNotch.app; echo "open: $?"; sleep 2; up
pkill -f FaceNotch.app/Contents/MacOS; sleep 2
echo "--- put there by hand, as a download, settings in front"; sudo rm -rf /Applications/FaceNotch.app; ditto /Volumes/FaceNotch/FaceNotch.app /Applications/FaceNotch.app
xattr -w com.apple.quarantine "01e3;$(printf %x "$(date +%s)");Safari;$(uuidgen)" /Applications/FaceNotch.app
settings; open -g /Applications/FaceNotch.app; echo "open: $?"; sleep 7; up; front; shot 4-dragged; again
pkill -f FaceNotch.app/Contents/MacOS; sleep 2; open /Applications/FaceNotch.app; echo "second start: $?"; sleep 5; up; shot 5-second
# How much of one processor it takes while nothing happens, after a moment to settle.
sleep 15; used() { ps -axo time,command | grep "FaceNotch.app/Contents/MacOS" | grep -v grep | awk '{n=split($1,t,":"); s=0; for(i=1;i<=n;i++) s=s*60+t[i]; print s; exit}'; }
u=$(used); sleep 30; echo "at rest: $(echo "($(used)-$u)/0.3" | bc -l | cut -c1-5)% of one processor"
if curl -sSfL -o old.dmg https://github.com/soccersanskar/face-unlock/releases/download/mac-v1.4/FaceNotch-Mac.dmg; then
  echo "--- an old copy hangs in its first question, and this one is opened from Applications"
  pkill -f FaceNotch.app/Contents/MacOS; sleep 1; mkdir -p /tmp/old; hdiutil attach old.dmg -mountpoint /tmp/old -nobrowse -quiet
  open -g /tmp/old/FaceNotch.app; sleep 5; up; open -n /Applications/FaceNotch.app; sleep 8; up; shot 6-old
  hdiutil detach /tmp/old -force >/dev/null 2>&1; rm -f old.dmg
fi
version() { /usr/libexec/PlistBuddy -c "Print CFBundleShortVersionString" -c "Print FaceNotchEdition" /Applications/FaceNotch.app/Contents/Info.plist | xargs; }
was=1.5; f=$(basename "$2" .dmg)
if curl -sSfL -o old.dmg "https://github.com/soccersanskar/face-unlock/releases/download/mac-v$was/$f.dmg"; then
  echo "--- $was updates itself to this one, with its own installer and signature check"
  pkill -f FaceNotch.app/Contents/MacOS; sleep 1; sudo rm -rf /Applications/FaceNotch.app; mkdir -p /tmp/old; hdiutil attach old.dmg -mountpoint /tmp/old -nobrowse -quiet
  ditto /tmp/old/FaceNotch.app /Applications/FaceNotch.app; hdiutil detach /tmp/old -force >/dev/null 2>&1
  xattr -w com.apple.quarantine "01e3;$(printf %x "$(date +%s)");Safari;$(uuidgen)" /Applications/FaceNotch.app
  open /Applications/FaceNotch.app; sleep 6; up; echo "before: $(version)"
  # Started by macOS and not by this shell, so the app's own rights count.
  open -n -W --stdout "$PWD/update.txt" --stderr "$PWD/update.txt" /Applications/FaceNotch.app --args --test /tmp --update "$PWD/t.dmg"; cat update.txt; echo "after: $(version)"
  codesign --verify --strict -v /Applications/FaceNotch.app 2>&1 | tail -1
  open -n /Applications/FaceNotch.app --args --updated; sleep 3; shot 7-updated; pkill -o -f FaceNotch.app/Contents/MacOS; sleep 4; up; again; rm -f old.dmg
fi
pkill -f FaceNotch.app/Contents/MacOS; sleep 1; sudo rm -rf /Applications/FaceNotch.app; hdiutil detach /Volumes/FaceNotch -force >/dev/null; rm t.dmg
ls -t ~/Library/Logs/DiagnosticReports/ | grep -i facenotch; true
