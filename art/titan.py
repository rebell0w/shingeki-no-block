"""Takes the upper half of the Colossal Titan out of the game for the launcher, which moves it itself (Titan.cs).   python titan.py [mod folder]"""
import struct
import sys
from pathlib import Path

import numpy as np
from PIL import Image

HERE = Path(__file__).parent
GAME = Path(sys.argv[1] if len(sys.argv) > 1 else "C:/GameDev/BeyondTheWalls") / "src/main/resources/assets/beyondwalls"
PARENTS = [-1, 0, 1, 2, 3, 4, 2, 6, 7, 2, 9, 10, 0, 12, 0, 14]  # as TitanMesh.Bone in the game numbers them
ROW, TEXELS, LARGER = 128, 6, 3


def main():
    raw = (GAME / "titans/colossal.bin").read_bytes()
    at = 4
    bones = np.frombuffer(raw, "<f4", 16 * 12, at).reshape(16, 12)
    at += 16 * 48
    turn, place = bones[:, :9].reshape(16, 3, 3), bones[:, 9:]  # its transpose undoes a turn
    count, quads = struct.unpack_from("<4i", raw, at)[:2]
    at += 16
    points = np.frombuffer(raw, np.dtype([("p", "<i2", 3), ("n", "i1", 3), ("a", "u1"), ("b", "u1"), ("w", "u1")]), count, at)
    at += count * 12
    corners = np.frombuffer(raw, "<u2", quads * 4, at).reshape(-1, 4)
    p, n = points["p"] / 256, points["n"] / 127

    # What the wall hides and what looks away is left out.
    keep = np.flatnonzero((p[corners][:, :, 1].min(1) > 27) & (n[corners][:, :, 2].min(1) < .55))
    used, index = np.unique(corners[keep], return_inverse=True)
    index = index.reshape(-1, 4)

    def local(v, bone, whole):
        return np.einsum("nji,nj->ni", turn[bone], (v - place[bone]) / 16 if whole else v)

    skin = Image.open(GAME / "textures/entity/titan/colossal.png").convert("RGB")
    wide = 64
    sheet = Image.new("RGB", (wide * TEXELS, -(-len(keep) // wide) * TEXELS))
    for i, tile in enumerate(keep):
        x, y = tile % ROW * TEXELS, tile // ROW * TEXELS
        sheet.paste(skin.crop((x, y, x + TEXELS, y + TEXELS)), (i % wide * TEXELS, i // wide * TEXELS))
    sheet = sheet.resize((sheet.width * LARGER, sheet.height * LARGER), Image.NEAREST)  # its pixels stay square
    sheet.save(HERE / "skin.png", optimize=True)

    with open(HERE / "titan.bin", "wb") as out:
        out.write(struct.pack("<3i", len(used), len(keep), wide))
        for bone, parent in enumerate(PARENTS):
            offset = place[bone] / 16 if parent < 0 else turn[parent].T @ (place[bone] - place[parent]) / 16
            out.write(struct.pack("<i3f", parent, *offset))
        a, b = points["a"][used].astype(int), points["b"][used].astype(int)
        out.write(a.astype("u1").tobytes() + b.astype("u1").tobytes() + (points["w"][used] / 255).astype("<f4").tobytes())
        for bone in (a, b):
            out.write(local(p[used], bone, True).astype("<f4").tobytes() + local(n[used], bone, False).astype("<f4").tobytes())
        out.write(index.astype("<u2").tobytes())
    print(len(used), "points,", len(keep), "of", quads, "quads, sheet", sheet.size, "head at", place[4], "size of a quad", np.linalg.norm(p[corners[keep][:, 0]] - p[corners[keep][:, 1]], axis=1).mean())


main()
