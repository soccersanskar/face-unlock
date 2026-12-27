"""Makes the app icon, app/app.ico, and the lock screen tile, provider/tile.bmp, from tools/icon.png: a black notch with a white dot on a blue tile. Run it from the project folder."""
from PIL import Image

SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)

if __name__ == "__main__":
    source = Image.open("tools/icon.png").convert("RGBA")
    images = [source.resize((n, n), Image.Resampling.LANCZOS) for n in SIZES]
    images[-1].save("app/app.ico", sizes=[(n, n) for n in SIZES], append_images=images[:-1])
    # The lock screen shows it in a circle, on black where the corners are round.
    tile = Image.new("RGBA", (128, 128), (0, 0, 0, 255))
    tile.alpha_composite(source.resize((128, 128), Image.Resampling.LANCZOS))
    tile.convert("RGB").save("provider/tile.bmp")
