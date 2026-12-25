"""Makes the fonts Digital (Oxanium), Pixel (Pixelify Sans) and Soft (Quicksand) from the originals at Google Fonts, one file per weight."""
import hashlib, io, os, sys, urllib.request
from fontTools import subset, ttLib
from fontTools.varLib import instancer

COMMIT = "ba5b6e57f9ba58c967fbe54dafb5eaa12fcc77c9"
FONTS = {
    "Digital": ("ofl/oxanium/Oxanium%5Bwght%5D.ttf", "2ce01d946e1e1ffc8d7eecfffbda8623bedd63eaf811a20488c4b69af45babb0", {"Light": 300, "Regular": 400, "SemiBold": 600, "Bold": 700}),
    "Pixel": ("ofl/pixelifysans/PixelifySans%5Bwght%5D.ttf", "9ba86cd010a4de309d263ceff8e8044092c9db7efda869620cb9ff1c4389e8a5", {"Regular": 400, "SemiBold": 600, "Bold": 700}),
    # Quicksand, for the clock on the desktop. Its license keeps that name for the original.
    "Soft": ("ofl/quicksand/Quicksand%5Bwght%5D.ttf", "39c9b64223561f56aaff6062a6f04063c4fc86809ad6768722c06614d977e1cc", {"Light": 300, "Medium": 500, "SemiBold": 600, "Bold": 700}),
}
out = sys.argv[1]
os.makedirs(out, exist_ok=True)
for name, (path, want, cuts) in FONTS.items():
    data = urllib.request.urlopen(f"https://raw.githubusercontent.com/google/fonts/{COMMIT}/{path}").read()
    if hashlib.sha256(data).hexdigest() != want:
        sys.exit(f"{name}: not the file that was checked")
    license = urllib.request.urlopen(f"https://raw.githubusercontent.com/google/fonts/{COMMIT}/{os.path.dirname(path)}/OFL.txt").read()
    open(f"{out}/{name}-OFL.txt", "wb").write(license)
    for cut, weight in cuts.items():
        f = instancer.instantiateVariableFont(ttLib.TTFont(io.BytesIO(data)), {"wght": weight})
        s = subset.Subsetter(subset.Options(layout_features=["*"], name_IDs=["*"]))
        s.populate(unicodes=[*range(0x20, 0x180), *range(0x2010, 0x2027), 0x20AC, 0x2122, 0x2212])
        s.subset(f)
        # macOS tells fonts apart by this name.
        for i, text in {1: f"FaceNotch {name} {cut}", 2: "Regular", 3: f"FaceNotch {name} {cut}", 4: f"FaceNotch {name} {cut}", 6: f"FaceNotch{name}-{cut}"}.items():
            f["name"].setName(text, i, 3, 1, 0x409)
        for i in (16, 17, 25):
            f["name"].removeNames(nameID=i)
        f.save(f"{out}/{name}-{cut}.ttf")
