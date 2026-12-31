#!/bin/bash
# Speaks commands with the Mac's own voices and lets the built app hear them: the model is downloaded and checked, and
# how many are understood and how long it takes is printed. ./tools/hear.sh, after ./tools/build.sh
set -euo pipefail
cd "$(dirname "$0")/.."
d=build/hear; rm -rf $d; mkdir -p $d
voices=$(say -v '?' | awk '$0 ~ /en_(US|GB|IN|AU)/ {print}' | sed -E 's/ +en_[A-Z]+ .*//' | grep -E '^(Samantha|Daniel|Karen|Rishi|Moira)$' | head -3 || true)
[ -n "$voices" ] || voices=Samantha
n=0
while IFS= read -r line; do
    while IFS= read -r v; do
        n=$((n + 1))
        say -v "$v" -o "$d/$n.aiff" "$line"
        printf '%s\t%s\n' "$n.aiff" "$line" >> $d/said.tsv
    done <<< "$voices"
done <<'SAID'
Play my music
Pause the music
Next song
Volume up
Set volume to forty
Mute
Set brightness to seventy
Open notch settings
Open calendar
What's on my calendar today
What's the weather
Set a timer for five minutes
Stop the timer
Copy the thing I just copied
Copy what I copied two copies ago
Turn off Wi-Fi
Turn on Bluetooth
Dark mode
Turn on focus mode
Turn on airplane mode
Mute my mic
Take a screenshot
Lock the computer
Open Spotify
Show desktop
What time is it
Battery level
Call Jonathan
Start a Discord call with Jonathan
Message Priya
Mute Discord
Deafen
I think we should get lunch after the meeting
The quick brown fox jumps over the lazy dog
SAID
echo "Voices: $voices" | tr '\n' ' '; echo
sysctl -n machdep.cpu.brand_string hw.ncpu
"build/FaceNotch.app/Contents/MacOS/FaceNotch" --hear $d
