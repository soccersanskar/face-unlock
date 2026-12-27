"""Writes Licenses.txt: the licenses of FaceNotch and of everything that comes with it. Each edition gets only its own.
Usage: licenses.py <folder of the app>"""
import glob, os, sys

app, here = sys.argv[1], os.path.join(os.path.dirname(os.path.abspath(__file__)), "licenses")
packages = os.environ.get("NUGET_PACKAGES", os.path.expanduser("~/.nuget/packages"))
face = os.path.exists(os.path.join(app, "OpenCvSharp.dll"))
notch = os.path.exists(os.path.join(app, "Notch", "Ical.Net.dll"))
ai = os.path.exists(os.path.join(app, "Notch", "Anthropic.dll"))
assert face or notch


def read(path):
    return open(path, encoding="utf-8-sig").read().replace("\r\n", "\n").strip()


def kept(name):
    return read(os.path.join(here, name))


def package(name, file):
    found = sorted(glob.glob(os.path.join(packages, name, "*", file)))
    if not found:
        sys.exit(f"Licenses: {name}/{file} wasn't found")
    return read(found[-1])


OURS = """MIT License

Copyright (c) 2026 soccersanskar

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE."""

apache = ["Noda Time"] if notch else []
if face:
    apache = ["OpenCV", "OpenCvSharp", "Tesseract", "SFace, a face model from OpenCV Zoo", "MiniFASNet, face models by Minivision AI", "face-antispoof-onnx, a face model by facenox"] + apache

parts = [("FaceNotch", OURS), ("Under the Apache License 2.0: " + "; ".join(apache), kept("apache-2.0.txt"))]
if face:
    parts += [("YuNet, a face model", kept("yunet.txt")), ("Inside OpenCV. This software is based in part on the work of the Independent JPEG Group", kept("opencv-parts.txt")), ("Leptonica", kept("leptonica.txt")),
              ("Avalonia", kept("avalonia.txt")), ("MicroCom", kept("microcom.txt")), ("Inside Avalonia", kept("avalonia-parts.txt")), ("Tmds.DBus", kept("tmds.dbus.txt")), ("ANGLE", package("avalonia.angle.windows.natives", "LICENSE"))]
if notch:
    parts += [("Ical.Net", kept("ical.net.txt")), ("MailKit and MimeKit", kept("mailkit.txt")), ("BouncyCastle", package("bouncycastle.cryptography", "LICENSE.md"))]
if ai:
    parts += [("Anthropic C# SDK", package("anthropic", "LICENSE"))]
parts += [("SkiaSharp and HarfBuzzSharp", package("skiasharp", "LICENSE.txt")), ("Inside SkiaSharp and HarfBuzzSharp, with Skia and HarfBuzz", package("skiasharp.nativeassets.win32", "THIRD-PARTY-NOTICES.txt")),
          (".NET", package("microsoft.netcore.app.runtime.win-x64", "LICENSE.TXT")), ("Inside .NET", package("microsoft.netcore.app.runtime.win-x64", "THIRD-PARTY-NOTICES.TXT")),
          ("The fonts", read(os.path.join(here, "..", "..", "notch", "fonts", "OFL.txt")))]

if notch:
    parts += [("The wallpapers", read(os.path.join(here, "..", "..", "notch", "walls", "SOURCES.md")))]

line = "=" * 78
text = "FaceNotch is free software. It comes with the work of others, under these licenses:\n\n" + "\n".join("- " + n for n, _ in parts)
text += "".join(f"\n\n\n{line}\n{name}\n{line}\n\n{words}" for name, words in parts) + "\n"
with open(os.path.join(app, "Licenses.txt"), "w", encoding="utf-8-sig", newline="\r\n") as f:
    f.write(text)
