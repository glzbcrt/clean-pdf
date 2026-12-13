"""Recreate Clean PDF's Windows icon and package logos with Pillow.

Normal builds use the committed assets and do not require Python. The drawing
is the design source; the small icon omits secondary detail for legibility.
"""
from io import BytesIO
from pathlib import Path
import struct

from PIL import Image, ImageDraw, ImageFilter


FOLDER = Path(__file__).parent / "ModernMenu" / "Assets"
SIZE = 1024


def gradient(top, bottom, diagonal=False):
    image = Image.new("RGBA", (SIZE, SIZE))
    pixels = image.load()
    for y in range(SIZE):
        for x in range(SIZE):
            position = (0.35 * x + 0.65 * y) / (SIZE - 1) if diagonal else y / (SIZE - 1)
            pixels[x, y] = tuple(round(a + (b - a) * position) for a, b in zip(top, bottom)) + (255,)
    return image


def layer(image, fill, mask):
    color = fill.copy() if isinstance(fill, Image.Image) else Image.new("RGBA", image.size, fill)
    color.putalpha(mask)
    image.alpha_composite(color)


def shadow(image, mask, blur, offset, opacity):
    shifted = Image.new("L", image.size)
    shifted.paste(mask, offset)
    shifted = shifted.filter(ImageFilter.GaussianBlur(blur)).point(lambda value: round(value * opacity))
    layer(image, (0, 38, 54), shifted)


def draw_icon(small=False):
    image = Image.new("RGBA", (SIZE, SIZE))
    tile = Image.new("L", image.size)
    ImageDraw.Draw(tile).rounded_rectangle((64, 48, 960, 944), radius=218, fill=255)
    if not small:
        shadow(image, tile, 20, (0, 18), 0.2)
    layer(image, gradient((39, 205, 191), (0, 91, 118), diagonal=True), tile)
    rim = Image.new("RGBA", image.size)
    ImageDraw.Draw(rim).rounded_rectangle((66, 50, 958, 942), radius=216, outline=(255, 255, 255, 55), width=4)
    image.alpha_composite(rim)

    page = Image.new("L", image.size)
    draw = ImageDraw.Draw(page)
    draw.rounded_rectangle((266, 170, 740, 806), radius=50, fill=255)
    draw.polygon(((570, 170), (740, 170), (740, 340)), fill=0)
    if not small:
        shadow(image, page, 19, (0, 18), 0.28)
    layer(image, gradient((255, 255, 255), (224, 250, 248)), page)

    fold = Image.new("L", image.size)
    ImageDraw.Draw(fold).polygon(((570, 170), (570, 314), (596, 340), (740, 340)), fill=255)
    layer(image, gradient((203, 247, 239), (116, 210, 207)), fold)

    rules = Image.new("RGBA", image.size)
    draw = ImageDraw.Draw(rules)
    draw.rounded_rectangle((338, 422, 636, 454), radius=16, fill="#108C91")
    draw.rounded_rectangle((338, 512, 576, 544), radius=16, fill="#108C91")
    if not small:
        draw.rounded_rectangle((338, 602, 504, 634), radius=16, fill="#75BFBF")
    image.alpha_composite(rules)

    sparkle = Image.new("L", image.size)
    points = ((748, 538), (789, 672), (914, 714), (789, 756),
              (748, 890), (707, 756), (582, 714), (707, 672))
    if not small:
        ImageDraw.Draw(sparkle).polygon(points, fill=255)
        shadow(image, sparkle, 10, (0, 10), 0.18)
    # A teal keyline separates the warm sparkle from the white document.
    outline = Image.new("RGBA", image.size)
    draw = ImageDraw.Draw(outline)
    draw.polygon(points, fill="#087888")
    draw.line(points + (points[0],), fill="#087888", width=24, joint="curve")
    image.alpha_composite(outline)
    sparkle = Image.new("L", image.size)
    ImageDraw.Draw(sparkle).polygon(points, fill=255)
    layer(image, gradient((255, 249, 209), (255, 188, 59)), sparkle)
    if not small:
        glint = ImageDraw.Draw(image)
        glint.polygon(((828, 381), (840, 417), (876, 429), (840, 441), (828, 477), (816, 441), (780, 429), (816, 417)), fill="#C1FFF0")
    return image


def write_ico(path, master, small):
    # PNG-compressed 32-bit ICO frames preserve alpha and support all Windows DPIs.
    sizes = (16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
    frames = []
    for size in sizes:
        frame = (small if size <= 32 else master).resize((size, size), Image.Resampling.LANCZOS)
        stream = BytesIO()
        frame.save(stream, format="PNG")
        frames.append(stream.getvalue())
    offset = 6 + 16 * len(frames)
    header = bytearray(struct.pack("<HHH", 0, 1, len(frames)))
    for size, frame in zip(sizes, frames):
        header += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(frame), offset)
        offset += len(frame)
    path.write_bytes(header + b"".join(frames))


def main():
    FOLDER.mkdir(parents=True, exist_ok=True)
    master, small = draw_icon(), draw_icon(small=True)
    master.save(FOLDER / "CleanPdf.png")
    write_ico(FOLDER / "CleanPdf.ico", master, small)
    for filename, size in (("StoreLogo.png", 50), ("Square44x44Logo.png", 44), ("Square150x150Logo.png", 150)):
        master.resize((size, size), Image.Resampling.LANCZOS).save(FOLDER / filename)


if __name__ == "__main__":
    main()
