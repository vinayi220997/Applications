import sys
from PIL import Image, ImageDraw
def tile(size):
    s = size * 4
    im = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    # vertical gradient teal -> indigo
    top, bot = (20, 184, 166), (79, 70, 229)
    grad = Image.new("RGBA", (s, s))
    gd = ImageDraw.Draw(grad)
    for y in range(s):
        t = y / (s - 1)
        gd.line([(0, y), (s, y)], fill=tuple(int(top[i] + (bot[i] - top[i]) * t) for i in range(3)) + (255,))
    mask = Image.new("L", (s, s), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, s - 1, s - 1], radius=int(s * 0.22), fill=255)
    im.paste(grad, (0, 0), mask)
    # the "ledge": a white shelf with three small blocks resting on it
    m = s * 0.18
    d.rounded_rectangle([m, s * 0.64, s - m, s * 0.74], radius=int(s * 0.04), fill=(255, 255, 255, 255))
    bw = (s - 2 * m) / 5
    for i, h in enumerate([0.20, 0.30, 0.14]):
        x0 = m + bw * (0.5 + i * 1.5)
        d.rounded_rectangle([x0, s * (0.60 - h), x0 + bw, s * 0.60], radius=int(s * 0.03), fill=(255, 255, 255, 230))
    return im.resize((size, size), Image.LANCZOS)
out = sys.argv[1]
big = tile(256)
big.save(out + "/ledge.ico", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
big.save(out + "/ledge.png")
tile(64).save(out + "/ledge-64.png")
