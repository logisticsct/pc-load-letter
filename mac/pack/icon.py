# The app's icon from the printer picture: python3 icon.py Printer.png out.icns
import sys
from PIL import Image, ImageDraw
im = Image.open(sys.argv[1]).convert("RGBA")
im = im.crop(im.getbbox())
S = 1024
tile = Image.new("RGBA", (S, S))
grad = Image.new("RGBA", (1, S)); [grad.putpixel((0, y), tuple(int(a + (b - a) * y / S) for a, b in zip((250, 251, 253), (196, 204, 214))) + (255,)) for y in range(S)]
mask = Image.new("L", (S, S)); ImageDraw.Draw(mask).rounded_rectangle((100, 100, 924, 924), 185, fill=255)
tile.paste(grad.resize((S, S)), (0, 0), mask)
k = 580 / max(im.size); p = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
tile.alpha_composite(p, ((S - p.width) // 2, (S - p.height) // 2 + 6))
tile.save(sys.argv[2]); tile.save(sys.argv[2] + ".png")
