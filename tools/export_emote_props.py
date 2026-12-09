"""Accessoires des emotes (Dance.cs, champ prop) : modèle et texture exportés de TooManyEmotes (installé sur cette
machine) vers DaleMod/Assets/emotes/<id>_prop.obj + <id>_prop.png. La position du modèle par image est enregistrée
dans l'animation (DanceBake.cs) ; l'OBJ reste dans le repère du modèle.

Usage : python tools/export_emote_props.py
"""
import glob
import os
import re

import UnityPy

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "DaleMod", "Assets", "emotes")
TME = glob.glob(os.path.join(os.environ["APPDATA"], "Thunderstore Mod Manager", "DataFolder", "LethalCompany", "cache",
                             "FlipMods-TooManyEmotes", "*", "plugins", "Assets", "emote_props"))
if not TME:
    raise SystemExit("TooManyEmotes introuvable")

src = open(os.path.join(ROOT, "DaleMod", "Dance.cs"), encoding="utf-8").read()
wanted = {m[1]: m[0] for m in re.findall(r'new\("([^"]+)",[^\n]*prop = "([^"]+)"', src)}   # prop -> id

env = UnityPy.load(sorted(TME)[-1])
by_id = {o.path_id: o for o in env.objects}
for o in env.objects:
    if o.type.name != "GameObject" or o.peek_name() not in wanted:
        continue
    eid = wanted[o.peek_name()]
    # Premier modèle sous l'accessoire (MeshFilter + MeshRenderer)
    stack, mesh, mat = [o.read()], None, None
    while stack and mesh is None:
        go = stack.pop()
        for c in go.m_Components:
            co = c.deref()
            if co.type.name == "MeshFilter":
                mesh = co.read().m_Mesh.deref().read()
            elif co.type.name == "MeshRenderer":
                mats = co.read().m_Materials
                mat = mats[0].deref().read_typetree() if mats else None
            elif co.type.name == "Transform":
                stack += [ch.deref().read().m_GameObject.deref().read() for ch in co.read().m_Children]
    if mesh is None:
        print(f"{eid} : pas de modèle dans {o.peek_name()}")
        continue
    # OBJ en repère direct (x inversé par UnityPy), comme ModAssets.LoadObj l'attend
    lines = mesh.export().splitlines()
    open(os.path.join(OUT, eid + "_prop.obj"), "w").write("\n".join(lines) + "\n")
    tex = None
    if mat:
        for key, prop in mat["m_SavedProperties"]["m_TexEnvs"]:
            if key in ("_BaseColorMap", "_MainTex", "_BaseMap") and prop["m_Texture"]["m_PathID"] in by_id:
                tex = by_id[prop["m_Texture"]["m_PathID"]].read()
                break
    if tex is not None:
        tex.image.save(os.path.join(OUT, eid + "_prop.png"))
    print(f"{eid} : {mesh.m_Name} ({len(lines)} lignes), texture {tex.m_Name if tex else 'aucune'}")
