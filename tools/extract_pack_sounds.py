"""Sons des emotes prises dans d'autres packs que TME (Emote.pack dans Dance.cs) -> parked/pack-sons/<id>[_start|_loop].wav
(local, hors dépôt). Tous protégés : tools/make_emote_pack.py les met dans le pack de sons privé.

Les bundles sont cherchés dans les profils Thunderstore / r2modman / Gale de Lethal Company.
Usage : python tools/extract_pack_sounds.py
"""
import glob
import os

import UnityPy

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "parked", "pack-sons")
APPDATA = os.environ["APPDATA"]
MOD_ROOTS = [os.path.join(APPDATA, "Thunderstore Mod Manager", "DataFolder", "LethalCompany"),
             os.path.join(APPDATA, "r2modmanPlus-local", "LethalCompany"),
             os.path.join(APPDATA, "com.kesomannen.gale", "lethal-company")]

KPOP, BADASS = "MegaEmotes_KpopAndAnime/assetbundles/broiiler_audio", "MegaEmotes_BadAssCompany/assetbundles/badass_audio"
BADASS2, VALIK = "MegaEmotes_BadAssCompany/assetbundles/badass_update10and11", "ValikTooManyEmotes/assetbundles/valikemotesaudio"
# id -> {suffixe: (bundle, chemin du son dans le bundle)} ; suffixe "" = son unique (boucle seule)
SOUNDS = {
    "2_phut_hon": {"": (KPOP, "assets/assets/phuthonad.ogg")},
    "bling_bang_born": {"": (KPOP, "assets/bling bang bang born/blingbangbornad.ogg")},
    "chipi_chapa": {"": (KPOP, "assets/chippychappa/chipi chipi chapa chapa cat.ogg")},
    "tokatoka": {"": ("MegaEmotes_KpopAndAnime/assetbundles/bbing_motion", "assets/m-005.wav")},
    "caffeinated": {"_start": (BADASS2, "assets/compressedaudio/caffeinated.ogg"), "_loop": (BADASS2, "assets/compressedaudio/caffeinatedloop.ogg")},
    "carson": {"": (BADASS, "assets/compressedaudio/carson.ogg")},
    "chika": {"": (BADASS, "assets/compressedaudio/chika.ogg")},
    "devilspawn": {"": (BADASS, "assets/compressedaudio/devilspawn.ogg")},
    "virtual_insanity": {"_start": (BADASS, "assets/compressedaudio/virtualinsanitystart.ogg"), "_loop": (BADASS, "assets/compressedaudio/virtualinsanityloop.ogg")},
    "what_is_love": {"": ("MegaEmotes_FortniteAndViral/assetbundles/nekiyman_emotes", "assets/whatislove.ogg")},
    "dare": {"": (VALIK, "assets/dare.mp3")},
    "oiiaa_cat": {"": (VALIK, "assets/oiiaa.mp3")},
    "oiiaa_cat_moving": {"": (VALIK, "assets/oiiaa_moving.ogg")},
}


def find_bundle(pack):
    suffix = os.path.normcase(pack.replace("/", os.sep))
    for root in MOD_ROOTS:
        for f in glob.glob(os.path.join(root, "**", os.path.basename(pack)), recursive=True):
            if os.path.normcase(f).endswith(suffix):
                return f
    return None


os.makedirs(OUT, exist_ok=True)
envs = {}
done = 0
for eid, parts in SOUNDS.items():
    for suf, (pack, path) in parts.items():
        if pack not in envs:
            f = find_bundle(pack)
            envs[pack] = UnityPy.load(f) if f else None
            print(f"{pack} : {f or 'INTROUVABLE'}")
        env = envs[pack]
        obj = dict(env.container.items()).get(path) if env else None
        if obj is None:
            print(f"  {eid}{suf} : {path} introuvable")
            continue
        samples = obj.read().samples   # {nom: octets WAV}
        if not samples:
            print(f"  {eid}{suf} : son illisible")
            continue
        open(os.path.join(OUT, eid + suf + ".wav"), "wb").write(next(iter(samples.values())))
        done += 1
print(f"{done} sons écrits dans {OUT}")
