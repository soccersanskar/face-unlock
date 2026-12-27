"""Makes the lock screen tile, provider/tile.bmp, from tools/icon.png, the logo. app/app.ico comes with the logo's own files. Run it from the project folder."""
from PIL import Image

if __name__ == "__main__":
    source = Image.open("tools/icon.png").convert("RGBA")
    # The lock screen shows it in a circle, on black where the corners are round.
    tile = Image.new("RGBA", (128, 128), (0, 0, 0, 255))
    tile.alpha_composite(source.resize((128, 128), Image.Resampling.LANCZOS))
    tile.convert("RGB").save("provider/tile.bmp")
