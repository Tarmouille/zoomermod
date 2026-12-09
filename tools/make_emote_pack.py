"""Sons des emotes (Dance.cs) depuis les sons extraits de TooManyEmotes (parked/tme-sons, local, hors dépôt).

- sons "libres" (sans DMCA dans TME) -> DaleMod/Assets/emotes/<id>[_start|_loop].wav, livrés avec le mod
- sons des emotes d'autres packs (parked/pack-sons) -> pack privé aussi
- sons protégés -> dist/ZoomerMod-EmotesSons-PRIVE.zip, pack privé à NE PAS publier : il se dézippe dans le dossier
  du jeu (BepInEx/config/ZoomerMod.emotes/), que les mises à jour du mod ne remplacent pas. Prioritaire sur les sons libres.

Usage : python tools/make_emote_pack.py
"""
import os
import re
import shutil
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "parked", "tme-sons")
PACK_SRC = os.path.join(ROOT, "parked", "pack-sons")   # emotes d'autres packs (tools/extract_pack_sounds.py), toutes protégées
ASSETS = os.path.join(ROOT, "DaleMod", "Assets", "emotes")
ZIP = os.path.join(ROOT, "dist", "ZoomerMod-EmotesSons-PRIVE.zip")

# (id, nom du son dans TME) : le champ sound s'il est donné, sinon le nom de l'animation
emotes = [(m[0], m[2] or m[1]) for m in re.findall(r'new\("([^"]+)", "([^"]+)", "[^"]+"\)(?: \{[^}\n]*?sound = "([^"]+)")?',
                                                    open(os.path.join(ROOT, "DaleMod", "Dance.cs"), encoding="utf-8").read())]
os.makedirs(ASSETS, exist_ok=True)
os.makedirs(os.path.dirname(ZIP), exist_ok=True)
free = private = 0
with zipfile.ZipFile(ZIP, "w", zipfile.ZIP_DEFLATED) as z:
    for eid, tme in emotes:
        base = tme.replace("'", "").replace("!", "")   # noms des fichiers extraits
        for sub in ("libres", "dmca"):
            for suf in ("_start", "_loop", ""):
                p = os.path.join(SRC, sub, base + suf + ".wav")
                if not os.path.exists(p):
                    continue
                name = eid + suf + ".wav"
                if sub == "libres":
                    shutil.copy(p, os.path.join(ASSETS, name)); free += 1
                else:
                    z.write(p, "BepInEx/config/ZoomerMod.emotes/" + name); private += 1
    if os.path.isdir(PACK_SRC):
        for name in sorted(os.listdir(PACK_SRC)):
            if name.endswith(".wav"):
                z.write(os.path.join(PACK_SRC, name), "BepInEx/config/ZoomerMod.emotes/" + name); private += 1
print(f"{len(emotes)} emotes : {free} sons libres dans Assets/emotes, {private} sons dans {ZIP}")
