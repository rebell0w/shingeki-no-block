"""Draws the logo and the key art from the game's own pictures.   python art.py"""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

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


def noise(w, h, scale, seed):
    r, out = np.random.default_rng(seed), np.zeros((h, w))
    for o in range(5):
        n = max(2, round(max(w, h) / scale * 2 ** o))
        out += np.asarray(Image.fromarray((r.random((n, n)) * 255).astype(np.uint8)).resize((max(w, h),) * 2, Image.BICUBIC), float)[:h, :w] / 255 / 2 ** o
    return (out - out.min()) / (out.max() - out.min())


def split(logo):
    """The letters, and the blocks that have come off, which float in the launcher."""
    solid = Image.fromarray(np.where(np.asarray(logo.getchannel("A")) > 8, 255, 0).astype(np.uint8)).copy()  # a copy can be painted on
    crumbs = np.zeros((logo.height, logo.width), bool)
    for x in range(logo.width - 1, logo.width * 3 // 4, -2):
        for y in range(0, logo.height * 3 // 4, 2):
            if solid.getpixel((x, y)) == 255:
                ImageDraw.floodfill(solid, (x, y), 100)
                piece = np.asarray(solid) == 100
                crumbs |= piece & (piece.sum() < 6000)
                ImageDraw.floodfill(solid, (x, y), 0)
    out = []
    for keep in (~crumbs, crumbs):
        part = logo.copy()
        part.putalpha(Image.fromarray(np.where(keep, np.asarray(logo.getchannel("A")), 0).astype(np.uint8)))
        out.append(part)
    return out


def scene(W=2580, H=1520):
    """What the launcher moves against each other, from the back to the front."""
    def cloud(colour, strength):
        """Soft, so a quarter of the size will do."""
        return Image.fromarray(np.dstack([np.full((H, W), c) for c in colour] + [np.clip(strength, 0, 235)]).astype(np.uint8), "RGBA").resize((W // 4, H // 4), Image.BOX)

    def placed(what, left, top):
        full = Image.new("RGBA", (W, H))
        full.paste(what, (left, top))
        return full

    y, x = np.mgrid[0:H, 0:W]
    glow = np.exp(-(((x - W * .69) / 900) ** 2 + ((y - H * .50) / 560) ** 2))
    smoke = noise(W, H, 900, 3) * .75 + noise(W, H, 260, 4) * .25
    s = np.clip(glow * (.35 + 1.0 * smoke), 0, 1)[..., None]
    sky = np.array([13, 12, 14]) * (1 - s) + np.array([222, 78, 46]) * s + (smoke[..., None] - .5) * 16
    layers = {"sky": Image.fromarray(np.clip(sky, 0, 255).astype(np.uint8)).resize((W // 2, H // 2), Image.BOX)}
    for name, seed in (("fire1", 21), ("fire2", 22)):
        layers[name] = cloud((240, 104, 56), np.clip((noise(W, H, 620, seed) - .45) * 2.6, 0, 1) * np.clip(glow * 1.25 - .12, 0, 1) * 230)

    # Steam between the titan and the wall.
    where = np.exp(-((y - H * .60) / 165) ** 2) * np.exp(-((x - W * .69) / 1000) ** 2)
    for name, seed in (("steam1", 9), ("steam2", 14)):
        layers[name] = cloud((236, 170, 140), np.clip((noise(W, H, 420, seed) - .40) * 2.8, 0, 1) * where * 235)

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
    layers["wall"] = placed(wall, ox, oy)
    return layers


if __name__ == "__main__":
    whole = logo()
    whole.save(HERE / "logo.png")
    for name, part in zip(("letters", "crumbs"), split(whole)):
        part.save(HERE / f"{name}.png", optimize=True)
    mark = word("B", 200, 22)
    icon = Image.new("RGBA", (256, 256), (20, 16, 18, 255))
    icon.alpha_composite(mark.resize((round(mark.width * 208 / mark.height), 208), Image.LANCZOS), (128 - round(mark.width * 104 / mark.height), 24))
    icon.save(HERE / "icon.ico", sizes=[(256, 256), (48, 48), (32, 32), (16, 16)])
    for name, layer in scene().items():
        if name == "sky":
            layer.save(HERE / "sky.jpg", quality=93)
        else:
            layer.save(HERE / f"{name}.png", optimize=True)
