"""Dessine la comparaison des squelettes TME / Dale écrite par DanceBake.Dump (BepInEx/dance_dump/<id>.csv).

Une image par emote : une colonne par image de l'animation (repos, puis 6 images), vue de côté (avant = droite) en
haut et de face en bas ; TME en bleu, Dale en orange, mis à la même hauteur de hanches et posés sur le même sol.

Usage : python tools/draw_dance_dump.py [dossier_csv] [dossier_sortie]
"""
import csv
import os
import sys
from collections import defaultdict

from PIL import Image, ImageDraw

GAME = r"C:\Program Files (x86)\Steam\steamapps\common\Dale&Dawson\BepInEx"
SRC = sys.argv[1] if len(sys.argv) > 1 else os.path.join(GAME, "dance_dump")
OUT = sys.argv[2] if len(sys.argv) > 2 else SRC

# Os de Dance.Map : 0 bassin, 1-3 colonne, 4 tête, 5-8 bras G, 9-12 bras D, 13-16 jambe G, 17-20 jambe D
LINKS = [(0, 1), (1, 2), (2, 3), (3, 4), (3, 5), (5, 6), (6, 7), (7, 8), (3, 9), (9, 10), (10, 11), (11, 12),
         (0, 13), (13, 14), (14, 15), (15, 16), (0, 17), (17, 18), (18, 19), (19, 20)]
COLORS = {"tme": "#2a6fdb", "dale": "#e8731a"}

for name in sorted(os.listdir(SRC)):
    if not name.endswith(".csv"):
        continue
    poses = defaultdict(dict)   # (squelette, image) -> os -> (x, y, z)
    for row in csv.DictReader(open(os.path.join(SRC, name), encoding="utf-8"), delimiter=";"):
        poses[(row["squelette"], int(row["image"]))][int(row["os"])] = tuple(float(row[k]) for k in "xyz")
    frames = sorted({f for _, f in poses})

    # Même taille : hauteur du bassin au repos ramenée à 1 ; même sol : point le plus bas de chaque pose à 0
    def norm(who, f):
        p = poses[(who, f)]
        h = poses[(who, -1)][0][1] - min(v[1] for v in poses[(who, -1)].values())
        low = min(v[1] for v in p.values())
        return {i: (x / h, (y - low) / h, z / h) for i, (x, y, z) in p.items()}

    W, H, S = 220, 260, 100   # case, échelle (1 = hauteur du bassin)
    img = Image.new("RGB", (W * len(frames), 2 * H + 30), "white")
    g = ImageDraw.Draw(img)
    g.text((6, 4), f"{name[:-4]} - TME (bleu) / Dale (orange) - en haut de cote (avant a droite), en bas de face", fill="black")
    for c, f in enumerate(frames):
        for r, ax_h in enumerate((2, 0)):
            ox, oy = c * W + W // 2, 30 + r * H + H - 20   # origine : centre, au sol
            g.line([(c * W + 10, oy), (c * W + W - 10, oy)], fill="#aaaaaa")
            g.line([(ox, oy), (ox, oy - H + 30)], fill="#e6e6e6")
            if r == 0:
                g.text((c * W + 8, 18), "repos" if f < 0 else f"image {f}", fill="black")
            for who in ("tme", "dale"):
                if (who, f) not in poses:
                    continue
                p = norm(who, f)
                P = lambda i: (ox + p[i][ax_h] * S, oy - p[i][1] * S)
                for a_, b_ in LINKS:
                    if a_ in p and b_ in p:
                        g.line([P(a_), P(b_)], fill=COLORS[who], width=3)
                x, y = P(4)
                g.ellipse([x - 6, y - 6, x + 6, y + 6], outline=COLORS[who], width=3)
    out = os.path.join(OUT, name[:-4] + ".png")
    img.save(out)
    print(out)
