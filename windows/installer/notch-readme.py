"""Makes the README of the edition that is only the notch out of the normal one. Stops if anything about face unlock is left in it."""
import re, sys

whole = open(sys.argv[1], encoding="utf-8").read()
noai = sys.argv[2:] == ["noai"]  # made out of the README without AI then
version = re.match(r"# FaceNotch for Windows(?:, full, no AI features,)? (\S+(?: Beta)?)", whole).group(1)


def part(title):
    return re.search(r"(?ms)^## " + re.escape(title) + r"\n(.*?)(?=^## |\Z)", whole).group(1).strip()


text = f"""# FaceNotch for Windows, only notch{", no AI features" if noai else ""}, {version}

{part("The notch")}

## Install it
Run `FaceNotchSetup-NotchOnly{"-NoAI" if noai else ""}.exe`. It isn't signed, so Windows may warn you: choose *More info > Run anyway*. The notch opens by itself.
It needs 64-bit Windows 10 or 11 on an Intel or AMD processor.

If you had an edition of FaceNotch with face unlock, that is taken off this PC, along with the faces and the Windows password it kept. The notch keeps its settings.
You can go back by installing that edition over this one, and showing it your face again.

## License
FaceNotch is free software under the MIT license. The libraries and fonts below have licenses of their own.

## Credits
{part("Credits")}
"""


def change(old, new):
    global text
    if text.count(old) != 1:
        sys.exit(f"README: expected this once, found it {text.count(old)} times: {old}")
    text = text.replace(old, new)


change(" Face unlock doesn't need it, and it doesn't need face unlock.", " This edition has no face unlock: it does nothing at the lock screen and never asks for your password." + (" It has no AI features at all." if noai else "\n\nThe parts for Claude and Codex are in it, but off. Switch on what you want under *Settings > AI*.") + "\n")
change("from the FaceNotch window, or from the menu", "from the menu")
change(", or under *More* in the face unlock app", "")
if not noai:
    change("type a question in the same box", "once you switch it on under *Settings > AI*, type a question in the search box")
change(", Caps Lock and Num Lock, and a short animation when your face unlocked the PC.", ", and Caps Lock and Num Lock.")
change("open **FaceNotch - Open the notch** from the Start menu", "open **FaceNotch** from the Start menu")
if not noai:
    change("choose *Connect* on its page.", "switch it on under *Settings > AI*.")
if noai:
    change("It stays the edition without AI.", "It stays the edition with only the notch and no AI features.")
else:
    change("*Update* gets and installs it", "It stays the edition with only the notch. *Update* gets and installs it")
change("OpenCV and SFace (Apache 2.0), MiniFASNet by Minivision AI (Apache 2.0), face-antispoof-onnx by facenox (Apache 2.0), OpenCvSharp (Apache 2.0), YuNet (MIT), ", "")
change("Avalonia (MIT), ", "")
change(" Starting from your natural pose and turning in any order is an idea from Glance (MIT); no code was copied.", "")

rest = text.replace("face-unlock/releases", "").replace("no face unlock", "").replace("with face unlock", "").replace("showing it your face again", "").replace("along with the faces", "")
left = [l for l in rest.split("\n") if re.search(r"face unlock|\bfaces?\b|webcam learns|glance \(", l, re.I)]
if left:
    sys.exit("README: still about face unlock:\n" + "\n".join(left))
print(text, end="")
