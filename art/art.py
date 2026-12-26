"""Draws the logo and the key art from the game's own pictures.   python art.py"""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageEnhance

HERE = Path(__file__).parent
STONE = Image.open(HERE / "wallstone.png").convert("RGB")
STONE = STONE.crop((0, 0, STONE.width, STONE.width))
rng = np.random.default_rng(7)

GLYPHS = {
    "B": "11110 10011 10011 11110 10011 10011 11110", "L": "11000 11000 11000 11000 11000 11000 11111",
    "O": "01110 11011 11011 11011 11011 11011 01110", "C": "01111 11000 11000 11000 11000 11000 01111",
    "K": "11001 11011 11110 11100 11110 11011 11001", "S": "01111 11000 11000 01110 00011 00011 11110",
    "H": "11011 11011 11011 11111 11011 11011 11011", "I": "11 11 11 11 11 11 11",
    "N": "11001 11101 11101 11111 11011 11011 11001", "G": "01111 11000 11000 11011 11011 11011 01111",
    "E": "11111 11000 11000 11110 11000 11000 11111", " ": "00 00 00 00 00 00 00"}


def cells(text):
    out, x = [], 0
    for ch in text:
        rows = GLYPHS[ch].split()
        out += [(x + i, y) for y, row in enumerate(rows) for i, c in enumerate(row) if c == "1"]
        x += len(rows[0]) + 1
    return out, x - 1


def word(text, width, depth, gone=(), loose=()):
    """Letters of stone blocks, seen a little from below, with the light coming from the fire under them."""
    here, wide = cells(text)
    here = [c for c in here if c not in gone]
    k = width / wide
    size = round(k)
    pad = depth + 60
    img = Image.new("RGBA", (round(width) + pad * 2, round(7 * k) + pad * 2 + 120))
    spots = [(pad + x * k, pad + y * k, 0, 1, (x, y)) for x, y in here] + [(pad + x * k, pad + y * k, a, s, None) for x, y, a, s in loose]
    faces = []
    for x, y, a, s, cell in spots:
        n = max(6, round(size * s) + (1 if cell else 0))
        px = STONE.resize((16, 16), Image.BOX) if STONE.width != 16 else STONE
        face = px.transpose(rng.integers(0, 7)).resize((n, n), Image.NEAREST)
        light = 1.22 - .34 * (cell[1] / 6 if cell else 1) + rng.uniform(-.09, .09)
        arr = np.asarray(face, float)
        grey = arr.mean(2, keepdims=True)
        arr = np.clip((grey - grey.mean()) * 1.9 + 178, 0, 255) * light * np.array([1, .985, .955])
        if cell:
            for (dx, dy), box, mul in (((0, -1), (slice(0, max(2, n // 9)), slice(None)), 1.35), ((-1, 0), (slice(None), slice(0, max(2, n // 9))), 1.15),
                                       ((0, 1), (slice(-max(2, n // 9), None), slice(None)), .62), ((1, 0), (slice(None), slice(-max(2, n // 9), None)), .72)):
                if (cell[0] + dx, cell[1] + dy) not in here:
                    arr[box] *= mul
        face = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8)).convert("RGBA")
        faces.append((face.rotate(a, Image.BICUBIC, expand=True), x, y, face, a))
    for d in range(depth, 0, -1):                                    # the thickness, warm underneath
        t = d / depth
        tint = Image.new("RGBA", (1, 1), (round(118 - 70 * t), round(26 - 14 * t), round(20 - 10 * t), 255))
        for face, x, y, _, _ in faces:
            img.paste(tint.resize(face.size), (round(x), round(y + d)), face.getchannel("A"))
    for face, x, y, _, _ in faces:
        img.alpha_composite(face, (round(x), round(y)))
    return img.crop(img.getbbox())


def logo():
    # The last letter is coming apart.
    gone = {(27, 0), (28, 0), (28, 1), (28, 2), (27, 1)} & set(cells("BLOCK")[0]) - {(27, 1)}
    loose = [(28.6, -.9, 18, .92), (30.1, .5, -31, .7), (29.3, 1.9, 40, .5), (31.2, -1.0, 12, .42), (31.5, 2.3, -20, .3)]
    w = 1240
    big = word("BLOCK", w, 26, gone, loose)
    small = word("SHINGEKI NO", w * .985, 12)
    out = Image.new("RGBA", (big.width + 40, small.height + big.height + 130))
    out.alpha_composite(small, (20, 0))
    out.alpha_composite(big, (20, small.height - 18))
    draw = ImageDraw.Draw(out)
    font = ImageFont.truetype("C:/Windows/Fonts/YuGothB.ttc", 62)
    text, x = "進撃のブロック", 24
    gap = (w - sum(draw.textlength(c, font) for c in text)) / (len(text) - 1)
    for c in text:
        draw.text((x, small.height + big.height + 2), c, font=font, fill=(232, 226, 216, 255))
        x += draw.textlength(c, font) + gap
    return out.crop(out.getbbox())


def key(img, sky):
    """Cuts what is not sky out of a picture with a flat one."""
    a = np.asarray(img.convert("RGB"), float)
    far = np.linalg.norm(a - np.array(sky, float), axis=2)
    alpha = Image.fromarray(np.clip((far - 30) * 9, 0, 255).astype(np.uint8)).filter(ImageFilter.MinFilter(3)).filter(ImageFilter.GaussianBlur(.8))
    out = img.convert("RGBA")
    out.putalpha(alpha)
    return out


def noise(w, h, scale, seed):
    r, out = np.random.default_rng(seed), np.zeros((h, w))
    for o in range(5):
        n = max(2, round(max(w, h) / scale * 2 ** o))
        out += np.asarray(Image.fromarray((r.random((n, n)) * 255).astype(np.uint8)).resize((max(w, h),) * 2, Image.BICUBIC), float)[:h, :w] / 255 / 2 ** o
    return (out - out.min()) / (out.max() - out.min())


def scene(W=2580, H=1520):
    y, x = np.mgrid[0:H, 0:W]
    glow = np.exp(-(((x - W * .69) / 900) ** 2 + ((y - H * .50) / 560) ** 2))
    smoke = noise(W, H, 900, 3) * .75 + noise(W, H, 260, 4) * .25
    s = np.clip(glow * (.35 + 1.0 * smoke), 0, 1)[..., None]
    sky = np.array([13, 12, 14]) * (1 - s) + np.array([222, 78, 46]) * s + (smoke[..., None] - .5) * 16
    art = Image.fromarray(np.clip(sky, 0, 255).astype(np.uint8)).convert("RGBA")

    bust = Image.open(HERE / "colossal.png")
    bust = key(bust, bust.getpixel((12, 12)))
    bust = bust.resize((round(bust.width * 2.05), round(bust.height * 2.05)), Image.LANCZOS)
    alpha = bust.getchannel("A")
    body = np.asarray(ImageEnhance.Contrast(bust.convert("RGB")).enhance(1.25), float)
    h, w = body.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w]
    body *= (.42 + .62 * np.clip(1 - yy / h * .9, 0, 1) * np.clip(1.15 - np.abs(xx / w - .5) * 1.1, 0, 1))[..., None]
    rim = np.clip(np.asarray(alpha, float) - np.asarray(alpha.filter(ImageFilter.GaussianBlur(16)), float), 0, 255)[..., None] / 255
    body = body + rim * np.array([255, 130, 80]) * .9
    bust = Image.fromarray(np.clip(body, 0, 255).astype(np.uint8)).convert("RGBA")
    side = np.clip(np.minimum(xx, w - 1 - xx) / 240, 0, 1) ** 1.4
    bust.putalpha(Image.fromarray((np.asarray(alpha, float) * side).astype(np.uint8)))
    bx = round(W * .69 - bust.width / 2)
    art.alpha_composite(bust, (bx, 30))
    # Steam between it and the wall.
    n = noise(W, H, 420, 9)
    steam = np.clip((n - .42) * 2.2, 0, 1) * np.exp(-((y - H * .60) / 150) ** 2) * np.exp(-((x - W * .69) / 1000) ** 2)
    layer = np.dstack([np.full((H, W), c) for c in (236, 170, 140)] + [np.clip(steam * 200, 0, 235)]).astype(np.uint8)
    art.alpha_composite(Image.fromarray(layer, "RGBA"))

    gate = Image.open(HERE / "gate.png").convert("RGB")
    a = np.asarray(gate, float)
    # Sky and clouds: blue, or bright and without colour above the battlements.
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    skyish = ((b > r + 22) & (b > 105)) | ((r > 196) & (g > 200) & (b > 205))
    mask = Image.fromarray(np.where(skyish, 0, 255).astype(np.uint8))
    top = np.asarray(mask).copy()
    # Everything under the first solid run in a column is wall or ground.
    for c in range(top.shape[1]):
        col = top[:, c] > 0
        run = 0
        for i, v in enumerate(col):
            run = run + 1 if v else 0
            if run == 14:
                top[:i - 13, c] = 0
                top[i - 13:, c] = 255
                break
    mask = Image.fromarray(top)
    k = 2.35
    size = (round(1280 * k), round(720 * k))
    grey = np.asarray(gate.convert("L").resize(size, Image.LANCZOS), float)
    mask = mask.resize(size, Image.LANCZOS)
    wy, wx = np.mgrid[0:size[1], 0:size[0]]
    tone = np.clip((grey - 60) * 1.02, 0, 255)
    fall = np.clip(1.05 - wy / size[1] * .95, .12, 1) * np.clip(1.15 - np.abs(wx / size[0] - .49) * 1.0, .3, 1)
    wall = np.dstack([tone * fall * c for c in (.80, .70, .68)])
    edge = np.clip(np.asarray(mask, float) - np.asarray(mask.filter(ImageFilter.GaussianBlur(7)), float), 0, 255)[..., None] / 255
    wall += edge * np.array([255, 120, 70]) * .8
    wall = Image.fromarray(np.clip(wall, 0, 255).astype(np.uint8)).convert("RGBA")
    wall.putalpha(mask)
    ox, oy = round(W * .69 - size[0] * .49), round(H * .545)
    art.alpha_composite(wall.crop((max(0, -ox), 0, min(size[0], W - ox), min(size[1], H - oy))), (max(0, ox), oy))
    # Embers.
    sparks = Image.new("RGBA", art.size)
    d = ImageDraw.Draw(sparks)
    for _ in range(190):
        px, py, s = rng.normal(W * .66, 620), rng.uniform(0, H), rng.choice([3, 4, 6, 9], p=[.45, .3, .18, .07])
        d.rectangle((px, py, px + s, py + s), fill=(255, int(rng.integers(120, 210)), 90, int(rng.integers(70, 230))))
    art.alpha_composite(sparks)
    return art.convert("RGB")


if __name__ == "__main__":
    logo().save(HERE / "logo.png")
    mark = word("B", 200, 22)
    icon = Image.new("RGBA", (256, 256), (20, 16, 18, 255))
    icon.alpha_composite(mark.resize((round(mark.width * 208 / mark.height), 208), Image.LANCZOS), (128 - round(mark.width * 104 / mark.height), 24))
    icon.save(HERE / "icon.ico", sizes=[(256, 256), (48, 48), (32, 32), (16, 16)])
    scene().save(HERE / "art.jpg", quality=92)
