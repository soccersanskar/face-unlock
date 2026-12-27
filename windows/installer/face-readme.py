"""Makes the README of the edition that is only face unlock out of the normal one. Stops if anything about the notch is left in it."""
import re, sys

text = open(sys.argv[1], encoding="utf-8").read()


def change(old, new):
    global text
    if text.count(old) != 1:
        sys.exit(f"README: expected this once, found it {text.count(old)} times: {old}")
    text = text.replace(old, new)


text, n = re.subn(r"(?ms)^## The notch\n.*?(?=^## )", "", text)
if n != 1:
    sys.exit("README: the part about the notch wasn't found")
change("# FaceNotch for Windows ", "# FaceNotch for Windows, only face unlock, ")
change("It also puts a **notch** at the top of the screen, with music, a copy bar and more. See *The notch* below.", """This is the edition with only face unlock, without the notch at the top of the screen.

If you had an edition with the notch, installing this one takes the notch off this PC. Your face and your password stay, and the notch's settings are kept.
You can go back by installing that edition over this one. Your face stays then too. Only the edition that is only the notch takes face unlock off.

**Updates:** a minute after you sign in, shortly after you unlock the PC, every 3 hours, and when you open it, FaceNotch looks on the [app's GitHub page](https://github.com/soccersanskar/face-unlock/releases) for a newer version, and asks whether you want it when there is one. GitHub sees your internet address, as every website does, and nothing else about you. It stays the edition with only face unlock.""")
change("`FaceUnlockSetup.exe`", "`FaceNotchSetup-FaceOnly.exe`")
change("- Face unlock never uses the internet. The notch does so only for what is listed under *The notch*.", "- It uses the internet only to look for updates. Nothing about your face or your password ever leaves this PC.")
change("SkiaSharp and HarfBuzz (MIT), Inter, Nunito, Space Grotesk, Newsreader, JetBrains Mono, Barlow Condensed, Oxanium, Pixelify Sans and Quicksand (SIL Open Font License 1.1), Ical.Net (MIT), MailKit and MimeKit (MIT), BouncyCastle (MIT), Noda Time (Apache 2.0), Anthropic C# SDK (Apache 2.0). Lyrics by [LRCLIB](https://lrclib.net/). Weather data by [Open-Meteo.com](https://open-meteo.com/) (CC BY 4.0) and [MET Norway](https://api.met.no/) (CC BY 4.0). Who made each wallpaper is in `notch/walls/walls.json`. The photos are CC0 and the other pictures were made for FaceNotch.", "SkiaSharp and HarfBuzz (MIT), Inter (SIL Open Font License 1.1).")
text, n = re.subn(r"\nThe letters in the notch are .*\n", "", text)
if n != 1:
    sys.exit("README: the line about the fonts wasn't found")
text, n = re.subn(r"(?ms)^## Build it\n.*?(?=^## )", "", text)
if n != 1:
    sys.exit("README: the part about building wasn't found")

change(", or on *Settings > Face unlock* in the notch,", ",")
change(" The *Face unlock* page in the notch's settings has these too.", "")
text = text.replace("choose *Uninstall FaceNotch* at the bottom left of the notch's settings, or under *More* in the face unlock app", "choose *Uninstall FaceNotch* under *More* in the app")

left = [l for l in text.split("\n") if re.search(r"claude|codex|weather|music|calendar|the notch", l, re.I) and not re.search(r"with the notch|without the notch|only the notch", l)]
if left:
    sys.exit("README: still about the notch:\n" + "\n".join(left))
print(text, end="")
