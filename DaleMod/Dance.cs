using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using HarmonyLib;
using Mirror;
using Player;
using Player.Emotes;
using GameManagement;
using GameManagement.StateMachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DaleMod;

// Emotes dansées du mod : musicales dans leur propre roue (touche H), sans musique après les pages du jeu (touche G).
// Animations reprises du mod Lethal Company TooManyEmotes (FlipMods, voir CREDITS.txt), converties une fois en rotations
// d'os (Assets\emotes\<id>.anim, format DMEMO3, voir DanceBake.cs). Les deux squelettes sont des "metarig" Rigify aux
// axes identiques : on recopie la rotation de chaque os dans le repère du personnage. Le jeu joue en même temps une de ses emotes "corps entier" (arrêt quand on bouge) ; la
// danse s'applique par-dessus, et s'arrête avec elle. Le danseur passe en vue à la 3e personne le temps de l'emote.
// Comme dans TME, beaucoup d'emotes ont un début joué une fois puis une boucle (animation et musique) ; d'autres ne se
// jouent qu'une fois (fin de l'emote) ou finissent sur une pose tenue. Les emotes sans musique (Gestures) sont dans des
// pages ajoutées après celles du jeu dans la roue G.
// Musique : sons libres livrés dans Assets\emotes ; les morceaux protégés ne sont pas dans le mod, ils viennent du pack
// de sons posé dans BepInEx\config\ZoomerMod.emotes (prioritaire). Sans fichier, la danse est muette.
static class Dance
{
    // id : nom de nos fichiers ; tme : nom de l'animation dans TME (sans _start/_loop) ; sound : nom du son dans TME s'il
    // diffère ; prop : accessoire TME animé avec l'emote (modèle Assets\emotes\<id>_prop.obj + .png, voir
    // tools/export_emote_props.py) ; pack : emote d'un autre pack d'emotes Lethal Company que TME (fin du chemin de son
    // bundle Unity) : tme est alors le chemin de l'animation dans ce bundle, et start celui de son début s'il en a un
    internal sealed class Emote
    {
        public string id, tme, title, sound, prop, pack, start;
        public EmoteAlternative alt;
        public Anim anim; public bool animTried;
        public AudioClip intro, loop; public bool musicTried;
        public Mesh propMesh; public Material propMat; public bool propTried;
        public Emote(string id, string tme, string title) { this.id = id; this.tme = tme; this.title = title; }
        public string Key => "dalemod.emote." + id;
    }

    const string KpopAnim = "MegaEmotes_KpopAndAnime/assetbundles/broiiler_anim", BadAss = "MegaEmotes_BadAssCompany/assetbundles/badass_emotes",
        Valik = "ValikTooManyEmotes/assetbundles/valikemotesanim";

    internal static readonly Emote[] Emotes =
    {
        new("all_i_want_for_christmas", "all_I_want_for_christmas_is_you", "All I Want for Christmas Is You"),
        new("apt", "APT.", "APT."),
        new("bad_guy", "bad_guy", "Bad Guy"),
        new("best_mates", "best_mates", "Best Mates"),
        new("build_up", "build_up", "Build Up"),
        new("bye_bye_bye", "bye-bye-bye", "Bye Bye Bye"),
        new("california_gurls", "california_gurls", "California Gurls"),
        new("dont_start_now", "don't_start_now", "Don't Start Now"),
        new("get_hot", "get_HOT", "Get Hot"),
        new("hey_now", "hey_now!", "Hey Now!"),
        new("intensity", "intensity", "Intensity"),
        new("kindness_punk", "kindness_punk", "Kindness Punk"),
        new("never_gonna_give", "never_gonna_give", "Never Gonna Give"),
        new("poki", "poki", "Poki"),
        new("rebellious", "rebellious", "Rebellious"),
        new("smug_dance", "smug_dance", "Smug Dance"),
        new("the_dance_laroi", "the_dance_laroi", "The Dance Laroi"),
        new("the_spark", "the_spark", "The Spark"),
        new("get_down", "get_down", "Get Down"),
        new("broke_up", "broke_up", "Broke Up"),
        new("firework", "firework", "Firework"),
        new("go_with_the_flow", "go_with_the_flow", "Go With the Flow"),
        new("im_diamond", "i'm_diamond", "I'm Diamond"),
        new("jubi_slide", "jubi_slide", "Jubi Slide"),
        new("macarena", "macarena", "Macarena"),
        new("made_you_look", "made_you_look", "Made You Look"),
        new("miku_miku_beam", "miku_miku_beam", "Miku Miku Beam"),
        new("mine", "mine", "Mine"),
        new("say_so", "say_so", "Say So"),
        new("starting_prance", "starting_prance", "Starting Prance"),
        new("stuck", "stuck", "Stuck"),
        new("work_it_out", "work_it_out", "Work It Out"),
        new("dance_moves", "dance_moves", "Dance Moves"),
        new("feelin_royal", "feelin'_royal", "Feelin' Royal"),
        new("company_jig", "company_jig", "Company Jig"),
        new("sexy_saxophone", "sexy_saxophone.random.epic_sax", "Sexy Saxophone") { sound = "sexy_saxophone.epic_sax", prop = "sexy_saxophone.epic_sax.prop" },
        // Packs MegaEmotes et ValikTooManyEmotes (Exeryze, add-ons de TME)
        new("2_phut_hon", "assets/assets/phuthona.anim", "2 Phut Hon") { pack = KpopAnim },
        new("bling_bang_born", "assets/bling bang bang born/testbing.anim", "Bling-Bang-Bang-Born") { pack = KpopAnim },
        new("chipi_chapa", "assets/chippychappa/chippychappa.anim", "Chipi Chipi Chapa Chapa") { pack = KpopAnim },
        new("tokatoka", "assets/d-005.anim", "TokaToka") { pack = "MegaEmotes_KpopAndAnime/assetbundles/bbing_motion" },
        new("caffeinated", "assets/badassemotes/caffeinatedloop.anim", "Caffeinated") { pack = "MegaEmotes_BadAssCompany/assetbundles/badass_update10and11", start = "assets/badassemotes/caffeinated.anim" },
        new("carson", "assets/badassemotes/carson.anim", "Carson") { pack = BadAss },
        new("chika", "assets/badassemotes/chika.anim", "Chika") { pack = BadAss },
        new("devilspawn", "assets/badassemotes/devilspawn.anim", "DevilSpawn") { pack = BadAss },
        new("virtual_insanity", "assets/badassemotes/virtualinsanityloop.anim", "Virtual Insanity") { pack = BadAss, start = "assets/badassemotes/virtualinsanityintro.anim" },
        new("what_is_love", "assets/whatislove.anim", "What Is Love") { pack = "MegaEmotes_FortniteAndViral/assetbundles/nekiyman_emotes" },
        new("dare", "assets/dare.anim", "Dare") { pack = Valik },
        new("oiiaa_cat", "assets/oiiaa.anim", "Oiiaa Cat") { pack = Valik },
        new("oiiaa_cat_moving", "assets/oiiaa_moving.anim", "Oiiaa Cat Moving") { pack = Valik },
    };

    // Emotes sans musique : pages ajoutées après celles du jeu dans la roue G
    internal static readonly Emote[] Gestures =
    {
        new("be_seeing_you", "be_seeing_you", "Be Seeing You"),
        new("blow_kiss", "blow_kiss", "Blow Kiss"),
        new("cmere", "c'mere", "C'mere"),
        new("cheer", "cheer", "Cheer"),
        new("red_card", "red_card", "Red Card") { prop = "red_card.prop" },
        new("backflip", "backflip", "Backflip"),
        new("its_go_time", "it's_go_time!", "It's Go Time!"),
        new("loser_dance", "loser_dance", "Loser Dance"),
        new("praise_the_sun", "praise_the_sun_pose", "Praise the Sun"),
        new("t_rex", "t-rex", "T-Rex"),
        new("u_cant_c_me", "u_can't_c_me", "U Can't C Me"),
        new("yay", "yay!", "Yay!"),
        new("dream_stance", "dream_stance", "Dream Stance"),
        new("t_pose", "t-pose", "T-Pose"),
        new("flippin_sexy", "flippin'_sexy_pose", "Flippin' Sexy"),
        new("spiderman", "spiderman", "Spiderman"),
    };

    // Toutes les emotes du mod : leur rang ici est leur numéro sur le réseau
    internal static readonly Emote[] All = Concat(Emotes, Gestures);
    static Emote[] Concat(Emote[] x, Emote[] y) { var r = new Emote[x.Length + y.Length]; x.CopyTo(r, 0); y.CopyTo(r, x.Length); return r; }

    // Signaux réseau, un par emote (valeurs entières : comparées exactement)
    const float StartSignal = -12000f, PlaySignal = -12100f;
    // Réunion en cours (hôte -> tous, via le tableau blanc) ; copie d'emote : demande (client -> hôte, via le
    // PlayerInteractable de la cible) puis ordre à tous, via celui du copieur, porteur de netId cible x 128 + emote
    const float MeetingOnSignal = -12200f, MeetingOffSignal = -12201f, SyncRequest = -12202f, SyncBase = -8_000_000f, SyncSpan = 7_999_999f;
    const float MusicVolume = 0.5f;

    // Os de TooManyEmotes -> os de Dale (parents avant enfants)
    internal static readonly (string src, string dst)[] Map =
    {
        ("spine", "spine"), ("spine.001", "spine.001"), ("spine.002", "spine.002"), ("spine.003", "spine.003"), ("head", "head"),
        ("shoulder.L", "shoulder.L"), ("arm.L_upper", "upper_arm.L"), ("arm.L_lower", "forearm.L"), ("hand.L", "hand.L"),
        ("shoulder.R", "shoulder.R"), ("arm.R_upper", "upper_arm.R"), ("arm.R_lower", "forearm.R"), ("hand.R", "hand.R"),
        ("thigh.L", "thigh.L"), ("shin.L", "shin.L"), ("foot.L", "foot.L"), ("toe.L", "toe.L"),
        ("thigh.R", "thigh.R"), ("shin.R", "shin.R"), ("foot.R", "foot.R"), ("toe.R", "toe.R"),
    };

    // Os suivant de chaque os de Map (-1 : bout de chaîne) : sert à aligner les segments des deux squelettes
    internal static readonly int[] Child = { 1, 2, 3, 4, -1, 6, 7, 8, -1, 10, 11, 12, -1, 14, 15, 16, -1, 18, 19, 20, -1 };
    // Squelette TME au repos (écrit par DanceBake) : par os, direction vers l'os suivant dans son repère et orientation
    // dans le repère du squelette
    internal static string SkeletonFile => Path.Combine(ModAssets.Dir, "emotes", "skeleton_tme.txt");
    static Vector3[] tmeDirs;
    static Quaternion[] tmeRest;
    static bool tmeTried;

    static void LoadTmeSkeleton()
    {
        if (tmeTried) return;
        tmeTried = true;
        if (!File.Exists(SkeletonFile)) { Plugin.L.LogWarning("[DANCE] " + SkeletonFile + " introuvable : pas de correction des os"); return; }
        tmeDirs = new Vector3[Map.Length]; tmeRest = new Quaternion[Map.Length];
        float F(string x) => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture);
        foreach (var line in File.ReadAllLines(SkeletonFile))
        {
            var p = line.Split(';');
            if (p.Length < 4 || !int.TryParse(p[0], out var i) || i < 0 || i >= Map.Length) continue;
            tmeDirs[i] = new Vector3(F(p[1]), F(p[2]), F(p[3]));
            if (p.Length >= 8) tmeRest[i] = new Quaternion(F(p[4]), F(p[5]), F(p[6]), F(p[7]));
        }
    }

    // Pose de repos de Dale (bindposes de son modèle) : orientation de chaque os dans le repère du personnage
    static Quaternion?[] DaleRest(Dancer d)
    {
        var rest = new Quaternion?[Map.Length];
        foreach (var smr in d.frame.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = smr.sharedMesh;
            var bones = smr.bones;
            if (mesh == null || bones == null) continue;
            var binds = mesh.bindposes;
            if (binds == null || binds.Length != bones.Length) continue;
            var meshToFrame = d.frame.worldToLocalMatrix * smr.transform.localToWorldMatrix;
            for (int k = 0; k < bones.Length; k++)
            {
                if (bones[k] == null) continue;
                int i = Array.IndexOf(d.bones, bones[k]);
                if (i >= 0 && rest[i] == null) rest[i] = (meshToFrame * binds[k].inverse).rotation;
            }
        }
        return rest;
    }

    // Les deux squelettes ne sont pas construits pareil : recopier l'orientation de chaque os fait pencher Dale. Comme un
    // reciblage d'animation classique, on applique à la pose de repos de Dale le mouvement de l'os TME par rapport à SA
    // pose de repos : os de Dale = os TME x inverse(repos TME) x repos Dale. Les poses de repos diffèrent pour les bras
    // (en T d'un côté, le long du corps de l'autre, écart > 30°) : là, le repos de Dale est d'abord pivoté pour pointer
    // comme celui de TME.
    // La rotation de chaque os sur son axe vient ainsi du repos de Dale, cohérente d'un os à l'autre (aligner seulement
    // les directions laissait chaque segment tourner sur lui-même : membres vrillés).
    static bool loggedCorr;

    static Quaternion[] Corrections(Dancer d, bool oldArms = false)
    {
        LoadTmeSkeleton();
        var restD = DaleRest(d);
        var c = new Quaternion[Map.Length];
        var how = new System.Text.StringBuilder();
        for (int i = 0; i < c.Length; i++)
        {
            c[i] = Quaternion.identity;
            if (tmeDirs == null || d.bones[i] == null) continue;
            int j = Child[i];
            var mine = j >= 0 && d.bones[j] != null ? Quaternion.Inverse(d.bones[i].rotation) * (d.bones[j].position - d.bones[i].position) : Vector3.zero;
            bool hasRest = restD[i] != null && tmeRest[i] != default;
            float angle = 0f;
            if (hasRest && mine.sqrMagnitude > 1e-10f && tmeDirs[i] != Vector3.zero)
                angle = Vector3.Angle(restD[i].Value * mine, tmeRest[i] * tmeDirs[i]);
            if (hasRest && (!oldArms || angle < 30f))
            {
                var rd = restD[i].Value;
                // Pivot seulement si les repos diffèrent vraiment (bras) : sur la colonne, il redonnerait à Dale la forme voûtée
                // du squelette TME (Dale penché en avant)
                if (!oldArms && angle >= 30f) rd = Quaternion.FromToRotation(rd * mine, tmeRest[i] * tmeDirs[i]) * rd;
                c[i] = Quaternion.Inverse(tmeRest[i]) * rd;
                how.Append($" {Map[i].dst}:{(angle >= 30f ? "repos pivoté" : "repos")}({angle:0})");
            }
            else if (mine.sqrMagnitude > 1e-10f && tmeDirs[i] != Vector3.zero) { c[i] = Quaternion.FromToRotation(mine, tmeDirs[i]); how.Append($" {Map[i].dst}:direction({(hasRest ? angle.ToString("0") : "-")})"); }
        }
        if (!loggedCorr && !oldArms) { loggedCorr = true; Plugin.L.LogInfo("[DANCE] correction des os :" + how); }
        return c;
    }

    internal static string AnimFile(Emote e) => Path.Combine(ModAssets.Dir, "emotes", e.id + ".anim");
    static string PackDir => Path.Combine(Paths.ConfigPath, "ZoomerMod.emotes");

    // ===================== Animation enregistrée =====================
    // loopStart : première image de la boucle (0 sans début séparé). mode : fin de l'animation. Accessoire : position,
    // rotation et échelle de son modèle par image, dans le repère de la main qui le tient (os propHand)
    internal enum EndMode : byte { Loop = 0, Once = 1, Hold = 2 }
    internal sealed class Anim
    {
        public int frames, loopStart; public float fps; public EndMode mode; public Vector3 rest; public Vector3[] hips; public Quaternion[,] rot; public bool[] has;
        public Vector3[] propPos, propScale; public Quaternion[] propRot; public int propHand;
        public float Length => (frames - 1) / fps;
    }

    internal static Anim Load(Emote e)
    {
        if (e.animTried) return e.anim;
        e.animTried = true;
        var path = AnimFile(e);
        if (!File.Exists(path)) { Plugin.L.LogWarning("[DANCE] animation introuvable : " + path); return null; }
        try
        {
            using var r = new BinaryReader(File.OpenRead(path));
            if (r.ReadString() != "DMEMO3") return null;
            int n = r.ReadInt32();
            if (n != Map.Length) return null;
            var a = new Anim { frames = r.ReadInt32(), loopStart = r.ReadInt32(), fps = r.ReadSingle(), mode = (EndMode)r.ReadByte() };
            bool prop = r.ReadBoolean();
            if (prop) a.propHand = r.ReadInt32();
            a.rest = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            a.hips = new Vector3[a.frames]; a.rot = new Quaternion[a.frames, n]; a.has = new bool[n];
            if (prop) { a.propPos = new Vector3[a.frames]; a.propScale = new Vector3[a.frames]; a.propRot = new Quaternion[a.frames]; }
            for (int f = 0; f < a.frames; f++)
            {
                a.hips[f] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                for (int i = 0; i < n; i++)
                {
                    bool has = r.ReadBoolean();
                    a.rot[f, i] = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    if (has) a.has[i] = true;
                }
                if (prop)
                {
                    a.propPos[f] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    a.propRot[f] = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    a.propScale[f] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                }
            }
            return e.anim = a;
        }
        catch (Exception ex) { Plugin.L.LogError($"[DANCE] lecture {e.id} : " + ex); return null; }
    }

    // ===================== Musique =====================
    // <id>_start.wav + <id>_loop.wav, ou <id>.wav (boucle seule) ; le pack de sons passe avant les sons livrés
    static void LoadMusic(Emote e)
    {
        if (e.musicTried) return;
        e.musicTried = true;
        foreach (var dir in new[] { PackDir, Path.Combine(ModAssets.Dir, "emotes") })
        {
            string start = Path.Combine(dir, e.id + "_start.wav"), loop = Path.Combine(dir, e.id + "_loop.wav"), single = Path.Combine(dir, e.id + ".wav");
            if (File.Exists(loop)) { e.loop = KeepAlive.Pin(ModAssets.LoadWav(loop)); if (File.Exists(start)) e.intro = KeepAlive.Pin(ModAssets.LoadWav(start)); }
            else if (File.Exists(single)) e.loop = KeepAlive.Pin(ModAssets.LoadWav(single));
            if (e.loop != null) break;
        }
        if (e.loop != null || Array.IndexOf(Emotes, e) >= 0)
            Plugin.L.LogInfo($"[DANCE] musique {e.id} : {(e.loop == null ? "absente, danse muette" : (e.intro != null ? "début + boucle" : "boucle"))}");
    }

    // ===================== Roues des emotes =====================
    // Le jeu n'a qu'une roue : EmoteController.Update appelle à chaque image EmoteWheel.SetAlternatives(liste, G maintenu,
    // contrôleur). Ouverte, elle affiche la liste ; quand elle se referme, elle joue l'emote choisie (PlayEmote, qui ne
    // regarde que l'état de l'emote, pas sa place dans la liste). Une liste différente (autres noms) la fait reconstruire.
    // - H maintenu : on lui passe nos emotes musicales à la place (même roue, même blocage de la caméra) ;
    // - G : page 1 = emotes du jeu, inchangée ; pages suivantes = nos emotes sans musique.
    // La molette, roue ouverte, change de page.
    const int PageSize = 8;
    static readonly List<Il2CppSystem.Collections.Generic.List<EmoteAlternative>> hPages = new(), gPages = new();
    static int hPage, gPage;
    static TMPro.TextMeshProUGUI pageLabel;

    static void BuildPages(Emote[] list, List<Il2CppSystem.Collections.Generic.List<EmoteAlternative>> pages, EmoteAlternative baseAlt)
    {
        for (int i = 0; i < list.Length; i += PageSize)
        {
            var p = KeepAlive.Pin(new Il2CppSystem.Collections.Generic.List<EmoteAlternative>());
            for (int j = i; j < Math.Min(i + PageSize, list.Length); j++)
            {
                var alt = KeepAlive.Pin(new EmoteAlternative(list[j].Key));
                if (baseAlt != null) { alt.isUpperBody = false; alt.state = baseAlt.state; alt.upperBodyState = baseAlt.upperBodyState; }
                list[j].alt = alt;
                p.Add(alt);
            }
            pages.Add(p);
        }
    }

    [HarmonyPatch(typeof(EmoteController), nameof(EmoteController.Awake))]
    [HarmonyPostfix]
    static void AfterAwake(EmoteController __instance)
    {
        if (hPages.Count > 0 || __instance?.emoteAlternatives == null) return;
        EmoteAlternative baseAlt = null;
        foreach (var a in __instance.emoteAlternatives) if (a != null && !a.isUpperBody) { baseAlt = a; break; }
        BuildPages(Emotes, hPages, baseAlt);
        BuildPages(Gestures, gPages, baseAlt);
        Plugin.L.LogInfo($"[DANCE] {Emotes.Length} emotes musicales ({hPages.Count} pages), {Gestures.Length} sans musique ({gPages.Count} pages après le jeu), état du jeu {(baseAlt == null ? "aucun" : baseAlt.state.ToString())}");
    }

    // H maintenu, en jeu seulement : curseur verrouillé (pas de menu ni de PC) et pas de champ de texte actif (chat)
    static bool HHeld()
    {
        var kb = Keyboard.current;
        if (kb == null || !kb.hKey.isPressed || Cursor.lockState != CursorLockMode.Locked) return false;
        var sel = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        return sel == null || (sel.GetComponent<TMPro.TMP_InputField>() == null && sel.GetComponent<UnityEngine.UI.InputField>() == null);
    }

    static int Scroll(int page, int count)
    {
        float y = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
        return y == 0f || count < 2 ? page : (page + (y < 0f ? 1 : -1) + count) % count;
    }

    [HarmonyPatch(typeof(UI.EmoteWheel.EmoteWheel), nameof(UI.EmoteWheel.EmoteWheel.SetAlternatives))]
    [HarmonyPrefix]
    static void BeforeSetAlternatives(UI.EmoteWheel.EmoteWheel __instance, ref Il2CppSystem.Collections.Generic.List<EmoteAlternative> __0, ref bool __1, EmoteController __2)
    {
        if (__2 == null || !__2.isLocalPlayer) return;
        if (__1)   // G
        {
            if (gPages.Count == 0) { ShowPage(null, 0, 0); return; }
            gPage = Scroll(gPage, gPages.Count + 1);
            if (gPage > 0) __0 = gPages[gPage - 1];
            ShowPage(__instance, gPage, gPages.Count + 1);
        }
        else if (hPages.Count > 0 && HHeld())
        {
            hPage = Scroll(hPage, hPages.Count);
            __0 = hPages[hPage];
            __1 = true;
            ShowPage(__instance, hPage, hPages.Count);
        }
        else ShowPage(null, 0, 0);
    }

    // "Page 2/3 · molette" au-dessus de la roue (en dessous, le viseur la cachait), seulement s'il y a plusieurs pages
    static void ShowPage(UI.EmoteWheel.EmoteWheel w, int page, int count)
    {
        if (w == null || count < 2 || w.alternativeParent == null)
        {
            if (pageLabel != null && pageLabel.gameObject.activeSelf) pageLabel.gameObject.SetActive(false);
            return;
        }
        if (pageLabel == null)
        {
            pageLabel = GameUi.NewText("DaleMod_EmotePage");
            pageLabel.alignment = TMPro.TextAlignmentOptions.Center;
            pageLabel.fontSize = 26;
            pageLabel.rectTransform.sizeDelta = new Vector2(600f, 50f);
        }
        GameUi.Style(pageLabel);
        // Au-dessus de l'emote la plus haute de la roue (positions ramenées en pixels : la roue n'est pas dans notre canevas)
        var parent = w.alternativeParent;
        var canvas = parent.GetComponentInParent<Canvas>();
        var cam = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var center = RectTransformUtility.WorldToScreenPoint(cam, parent.position);
        float high = center.y;
        for (int i = 0; i < parent.childCount; i++) high = Mathf.Max(high, RectTransformUtility.WorldToScreenPoint(cam, parent.GetChild(i).position).y);
        pageLabel.transform.position = new Vector3(center.x, high + 70f, 0f);
        pageLabel.text = CustomTaskPatches.Text($"Page {page + 1}/{count}  <size=75%>· molette pour changer</size>", $"Page {page + 1}/{count}  <size=75%>· scroll to change</size>");
        if (!pageLabel.gameObject.activeSelf) pageLabel.gameObject.SetActive(true);
    }

    static Emote ByKey(string key)
    {
        if (key == null || !key.StartsWith("dalemod.emote.")) return null;
        foreach (var e in All) if (e.Key == key) return e;
        return null;
    }

    [HarmonyPatch(typeof(UI.EmoteWheel.EmoteWheelAlternative), nameof(UI.EmoteWheel.EmoteWheelAlternative.SetAlternative))]
    [HarmonyPostfix]
    static void AfterSetAlternative(UI.EmoteWheel.EmoteWheelAlternative __instance, EmoteAlternative alternative)
    {
        var e = ByKey(alternative?.emoteName);
        if (e == null || __instance.textObj == null) return;
        // Pas encore achetée (boutique sur les PC) : grisée, avec son prix
        var text = EmoteShop.Unlocked(e) ? e.title
            : $"<color=#808080>{e.title}\n<size=75%>{EmoteShop.PriceOf(e)} pts</size></color>";
        foreach (var t in __instance.textObj.GetComponentsInChildren<TMPro.TMP_Text>(true)) { t.richText = true; t.text = text; }
    }

    internal static string Localize(string key) => ByKey(key)?.title;

    // Emote pas encore achetée : rien ne se lance, on dit où l'acheter
    [HarmonyPatch(typeof(EmoteController), nameof(EmoteController.PlayEmote))]
    [HarmonyPrefix]
    static bool BeforePlayEmote(EmoteController __instance, EmoteAlternative emoteAlternative)
    {
        var e = ByKey(emoteAlternative?.emoteName);
        if (e == null || !__instance.isLocalPlayer || syncWith != null || EmoteShop.Unlocked(e)) return true;
        Hud.Show(CustomTaskPatches.Text($"{e.title} : à acheter sur ton PC (appli Emotes, {EmoteShop.PriceOf(e)} points)",
                                        $"{e.title}: buy it on your PC (Emotes app, {EmoteShop.PriceOf(e)} points)"), 4f);
        return false;
    }

    // Notre emote choisie : le jeu joue son emote "corps entier" (même état), et on demande la danse à tout le monde
    [HarmonyPatch(typeof(EmoteController), nameof(EmoteController.PlayEmote))]
    [HarmonyPostfix]
    static void AfterPlayEmote(EmoteController __instance, EmoteAlternative emoteAlternative)
    {
        var e = ByKey(emoteAlternative?.emoteName);
        // Harmony appelle ce postfix même quand BeforePlayEmote a bloqué l'emote (pas achetée) : on ne danse pas
        if (e == null || !__instance.isLocalPlayer || (syncWith == null && !EmoteShop.Unlocked(e))) return;
        if (syncWith != null)   // copie : l'hôte lance la même emote, calée sur celle de la cible, chez tout le monde
        {
            if (NetworkServer.active) ServerSync(NetworkClient.localPlayer, syncWith);
            else NetSignal.SendToServer(syncWith, SyncRequest);
            return;
        }
        var pi = NetSignal.PlayerInteractableOf(NetworkClient.localPlayer);
        if (pi == null) return;
        int i = Array.IndexOf(All, e);
        if (NetworkServer.active) NetSignal.Send(pi, PlaySignal - i);
        else NetSignal.SendToServer(pi, StartSignal - i);
    }

    internal static void Register()
    {
        for (int i = 0; i < All.Length; i++)
        {
            int k = i;
            NetSignal.OnServer(StartSignal - k, (it, sender) =>
            {
                var pi = NetSignal.PlayerInteractableOf(sender);
                if (pi != null) NetSignal.Send(pi, PlaySignal - k);
            });
            NetSignal.On(PlaySignal - k, it => Begin(it.netIdentity, All[k]));
        }
        NetSignal.On(MeetingOnSignal, _ => meetingUntil = Time.time + 8f);
        NetSignal.On(MeetingOffSignal, _ => meetingUntil = -1f);
        NetSignal.OnServer(SyncRequest, (it, sender) => ServerSync(sender, it?.TryCast<Player.Scripts.PlayerInteractable>()));
        NetSignal.OnRange(SyncBase - SyncSpan, SyncBase, (it, v) =>
        {
            int n = (int)(SyncBase - v), k = n % 128;
            if (k < All.Length) Begin(it.netIdentity, All[k], (uint)(n / 128));
        });
    }

    // ===================== Accessoire =====================
    static GameObject MakeProp(Emote e, Transform frame)
    {
        if (!e.propTried)
        {
            e.propTried = true;
            e.propMesh = KeepAlive.Pin(ModAssets.LoadObj(Path.Combine("emotes", e.id + "_prop.obj"), out _));
            e.propMat = KeepAlive.Pin(CosmeticExtras.Textured(Path.Combine("emotes", e.id + "_prop.png"), 0.3f, 0f));
        }
        if (e.propMesh == null) return null;
        var go = new GameObject("DaleMod_EmoteProp_" + e.id);
        go.transform.SetParent(frame, false);
        go.AddComponent<MeshFilter>().sharedMesh = e.propMesh;
        var mr = go.AddComponent<MeshRenderer>();
        var mats = new Material[e.propMesh.subMeshCount];
        for (int i = 0; i < mats.Length; i++) mats[i] = e.propMat;
        mr.sharedMaterials = mats;
        return go;
    }

    // ===================== Lecture =====================
    sealed class Dancer
    {
        public PlayerController pc; public Anim anim; public Transform frame; public Transform[] bones; public float start, scale;
        public Vector3 startPos; public int state; public float stopAt = -1f; public AudioSource intro, loop; public GameObject prop;
        public bool local, ended; public float footRest, propSize = 1f; public Quaternion[] corr;
        public Quaternion head; public float headW; public int headFrame = -1;
        public Emote emote;
        public Transform body;   // racine du danseur (joueur, ou pantin de test : pc null)
    }

    static readonly Dictionary<uint, Dancer> dancers = new();

    // Vue à la 3e personne pendant notre emote (en 1re personne, la caméra est sur la tête et suit la danse : nausée).
    // Le jeu n'en a pas (firstPersonView n'est lu nulle part) : après son placement de caméra (CameraController.LateUpdate),
    // on la met en orbite autour du danseur, tournée à la souris, rapprochée devant un mur. Le corps du joueur local, que
    // le jeu ne rend qu'en ombre en 1re personne, est rendu visible le temps de l'emote.
    const float CamDistance = 2.2f, CamMouse = 0.12f;
    static Dancer camDancer;
    static float camYaw, camPitch, camHeight;
    static readonly List<(Renderer r, UnityEngine.Rendering.ShadowCastingMode mode)> hiddenParts = new();
    static int camMask = -1;
    static Camera camUsed;
    static Vector3 camLocalPos;
    static Quaternion camLocalRot;

    static void ThirdPerson(Dancer d, bool on)
    {
        if (on)
        {
            camDancer = d;
            // Derrière le joueur, dans l'axe où il regardait (comme TooManyEmotes)
            var look = camUsed != null ? camUsed.transform : UnityEngine.Object.FindObjectOfType<CameraController>()?.mainCamera?.transform;
            camYaw = look != null ? look.eulerAngles.y : d.pc.transform.eulerAngles.y;
            camPitch = 15f;
            var head = d.bones[4] != null ? d.bones[4].position.y : d.pc.transform.position.y + 1.5f;
            camHeight = Mathf.Max(0.8f, head - d.pc.transform.position.y);
            foreach (var r in d.pc.GetComponentsInChildren<Renderer>(true))
                if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
                {
                    hiddenParts.Add((r, r.shadowCastingMode));
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
        }
        else if (camDancer == d)
        {
            camDancer = null;
            foreach (var (r, mode) in hiddenParts) if (r != null) r.shadowCastingMode = mode;
            hiddenParts.Clear();
            // Le jeu ne replace que la position de la caméra dans son parent : on lui rend aussi son orientation
            if (camUsed != null)
            {
                if (camMask != -1) camUsed.cullingMask = camMask;
                camUsed.transform.localPosition = camLocalPos;
                camUsed.transform.localRotation = camLocalRot;
            }
            camUsed = null; camMask = -1;
        }
    }

    [HarmonyPatch(typeof(CameraController), nameof(CameraController.LateUpdate))]
    [HarmonyPostfix]
    static void AfterCameraLateUpdate(CameraController __instance)
    {
        var d = camDancer;
        if (d == null || d.pc == null || __instance.mainCamera == null) return;
        var cam = __instance.mainCamera;
        if (camUsed != cam)
        {
            if (camUsed != null && camMask != -1) camUsed.cullingMask = camMask;
            camUsed = cam; camMask = cam.cullingMask;
            camLocalPos = cam.transform.localPosition; camLocalRot = cam.transform.localRotation;
            foreach (var r in d.pc.GetComponentsInChildren<Renderer>(true)) cam.cullingMask |= 1 << r.gameObject.layer;   // corps du joueur local
        }
        var m = Mouse.current;
        if (m != null && Cursor.lockState == CursorLockMode.Locked)
        {
            var delta = m.delta.ReadValue();
            camYaw += delta.x * CamMouse;
            camPitch = Mathf.Clamp(camPitch - delta.y * CamMouse, -20f, 70f);
        }
        var pivot = d.pc.transform.position + Vector3.up * camHeight;
        var rot = Quaternion.Euler(camPitch, camYaw, 0f);
        var back = rot * Vector3.back;
        float dist = CamDistance;
        if (Physics.Raycast(pivot, back, out var hit, CamDistance, __instance.wallLm, QueryTriggerInteraction.Ignore)) dist = Mathf.Max(0.3f, hit.distance - 0.2f);
        cam.transform.SetPositionAndRotation(pivot + back * dist, rot);
    }

    static void Finish(Dancer d)
    {
        ModAudio.Stop(d.intro); ModAudio.Stop(d.loop);
        d.intro = d.loop = null;
        if (d.prop != null) { UnityEngine.Object.Destroy(d.prop); d.prop = null; }
        if (d.local) ThirdPerson(d, false);
    }

    // syncWith : joueur dont on copie l'emote (0 : aucun) ; on part de son image actuelle, sans musique en double
    static void Begin(NetworkIdentity who, Emote e, uint syncWith = 0)
    {
        if (who == null) return;
        var pc = who.GetComponent<PlayerController>();
        var rig = Rig(who.transform);
        if (pc == null || rig == null) { Plugin.L.LogWarning("[DANCE] squelette du joueur introuvable"); return; }
        bool local = who == NetworkClient.localPlayer;
        StartDance(who.netId, who.transform, pc, rig, e, local, who.name, syncWith);
    }

    static Transform Rig(Transform root)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == "metarig" && t.Find("spine") != null) return t;
        return null;
    }

    static void StartDance(uint key, Transform body, PlayerController pc, Transform rig, Emote e, bool local, string name, uint syncWith)
    {
        var anim = Load(e);   // null : animation manquante, la musique part quand même
        var d = new Dancer { emote = e, pc = pc, body = body, anim = anim, frame = rig.parent, bones = new Transform[Map.Length], start = Time.time, startPos = body.position, local = local };
        if (dancers.TryGetValue(key, out var old)) Finish(old);
        for (int i = 0; i < Map.Length; i++) d.bones[i] = Deep(rig, Map[i].dst);
        var hips = d.frame.InverseTransformPoint(d.bones[0].position);
        d.scale = anim != null && anim.rest.y != 0f ? hips.y / anim.rest.y : 1f;
        d.footRest = LowestFoot(d);
        d.corr = Corrections(d);
        // Le pantin (joueur sans client) ne change pas d'état : sa danse s'arrête seulement s'il bouge
        d.state = pc != null && key != puppetId && e.alt != null && !e.alt.isUpperBody ? (int)e.alt.state : -1;
        bool synced = syncWith != 0 && syncWith != key && dancers.TryGetValue(syncWith, out var lead) && lead.emote == e && lead.stopAt < 0f;
        if (synced) d.start = dancers[syncWith].start;
        else
        {
            LoadMusic(e);
            (d.intro, d.loop) = ModAudio.PlayIntroLoop(e.intro, e.loop, body.position + Vector3.up, MusicVolume);
            if (!ModSettings.EmoteMusic) { if (d.intro != null) d.intro.mute = true; if (d.loop != null) d.loop.mute = true; }
        }
        if (anim?.propPos != null) { d.prop = MakeProp(e, d.frame); d.propSize = PropSize(d, anim.propHand); }
        if (d.local) ThirdPerson(d, true);
        dancers[key] = d;
        Plugin.L.LogInfo($"[DANCE] {name} : {e.id}{(synced ? " (copie synchronisée)" : "")} (échelle {d.scale:0.0000}, état {d.state}, fin {anim?.mode})");
    }

    // Image de l'animation au temps t : le début une fois, puis la boucle (dernière image = première de la boucle) ;
    // sans boucle, la dernière image reste
    static float FrameAt(Anim a, float t)
    {
        float ft = t * a.fps;
        int loopLen = a.frames - 1 - a.loopStart;
        if (a.mode != EndMode.Loop || ft < a.loopStart || loopLen <= 0) return Mathf.Min(ft, a.frames - 1);
        return a.loopStart + (ft - a.loopStart) % loopLen;
    }

    // Pieds et orteils de Dale (Map) : point le plus bas, dans le repère du personnage
    static readonly int[] Feet = { 15, 16, 19, 20 };

    static float LowestFoot(Dancer d)
    {
        float low = float.MaxValue;
        foreach (var i in Feet) if (d.bones[i] != null) low = Mathf.Min(low, d.frame.InverseTransformPoint(d.bones[i].position).y);
        return low == float.MaxValue ? 0f : low;
    }

    const float Fade = 0.25f;
    const int Idle = (int)Player.StateMachineLogic.States.Idle;

    // Taille des accessoires : rapport des avant-bras (main comprise) de Dale et du squelette TME ; les bras de Dale sont
    // proportionnellement plus grands que son bassin (d.scale)
    static float PropSize(Dancer d, int hand)
    {
        LoadTmeSkeleton();
        int fore = Array.IndexOf(Child, hand);
        if (tmeDirs == null || fore < 0 || d.bones[fore] == null || d.bones[hand] == null || tmeDirs[fore] == Vector3.zero) return d.scale;
        float mine = Vector3.Distance(d.frame.InverseTransformPoint(d.bones[fore].position), d.frame.InverseTransformPoint(d.bones[hand].position));
        float size = mine / tmeDirs[fore].magnitude;
        Plugin.L.LogInfo($"[DANCE] taille de l'accessoire : {size:0.000} (bassin {d.scale:0.000})");
        return size;
    }

    // Pose de l'image ft (fractionnaire) sur le squelette de Dale, mélangée à sa pose actuelle avec le poids w
    static void ApplyPose(Dancer d, Anim a, float ft, float w)
    {
        int f0 = (int)ft, f1 = Mathf.Min(f0 + 1, a.frames - 1);
        float k = ft - f0;
        var fr = d.frame.rotation;
        if (d.bones[0] != null)
        {
            var hp = Vector3.Lerp(a.hips[f0], a.hips[f1], k) * d.scale;
            d.bones[0].position = Vector3.Lerp(d.bones[0].position, d.frame.TransformPoint(hp), w);
        }
        for (int i = 0; i < Map.Length; i++)
        {
            var b = d.bones[i];
            if (b == null || !a.has[i]) continue;
            var q = fr * Quaternion.Slerp(a.rot[f0, i], a.rot[f1, i], k);
            if (d.corr != null) q *= d.corr[i];
            b.rotation = Quaternion.Slerp(b.rotation, q, w);
        }
        // Les jambes de Dale n'ont pas les proportions du squelette TME : jambes fléchies, ses pieds passeraient sous
        // le sol. On remonte le corps si ses pieds descendent plus bas qu'au début de l'emote (jamais vers le bas)
        if (d.bones[0] != null)
        {
            float sink = d.footRest - LowestFoot(d);
            if (sink > 0f) d.bones[0].position += d.frame.TransformVector(Vector3.up * sink);
        }
    }

#if DEBUG
    // Diagnostic (DanceBake) : positions des articulations de Dale (repère du personnage) aux images demandées, avec le
    // même calcul qu'en jeu, sur un squelette quelconque (personnage du menu) ; sa pose est remise ensuite
    internal static List<Vector3[]> DalePoses(Transform rig, Emote e, int[] frames)
    {
        var a = Load(e);
        if (a == null) return null;
        var d = new Dancer { frame = rig.parent, bones = new Transform[Map.Length] };
        for (int i = 0; i < Map.Length; i++) d.bones[i] = Deep(rig, Map[i].dst);
        var saved = new List<(Transform t, Vector3 p, Quaternion r)>();
        foreach (var t in rig.GetComponentsInChildren<Transform>(true)) saved.Add((t, t.localPosition, t.localRotation));
        d.scale = a.rest.y != 0f ? d.frame.InverseTransformPoint(d.bones[0].position).y / a.rest.y : 1f;
        d.footRest = LowestFoot(d);
        d.corr = Corrections(d);
        var res = new List<Vector3[]>();
        // Torsion des membres (rotation d'un os sur son axe par rapport à son parent, depuis la pose de repos) : TME,
        // Dale avec la correction actuelle, Dale avec l'ancienne (bras : directions seulement). Maximum sur les images
        var restD = DaleRest(d);
        var joints = new[] { 6, 7, 8, 10, 11, 12, 14, 15, 18, 19 };
        var parent = new int[Map.Length];
        for (int i = 0; i < parent.Length; i++) parent[i] = Array.IndexOf(Child, i);
        var twT = new float[Map.Length]; var twD = new float[Map.Length]; var twOld = new float[Map.Length];
        var oldCorr = Corrections(d, true);
        float Twist(Quaternion p, Quaternion c, Quaternion pr, Quaternion cr)
        {
            var delta = Quaternion.Inverse(Quaternion.Inverse(pr) * cr) * (Quaternion.Inverse(p) * c);
            if (delta.w < 0f) { delta.x = -delta.x; delta.y = -delta.y; delta.z = -delta.z; delta.w = -delta.w; }
            return Mathf.Abs(2f * Mathf.Atan2(delta.y, delta.w) * Mathf.Rad2Deg);   // os Rigify : axe y
        }
        try
        {
            res.Add(Joints(d));   // repos
            foreach (var f in frames)
            {
                int fi = Mathf.Min(f, a.frames - 1);
                d.corr = oldCorr;
                ApplyPose(d, a, fi, 1f);
                var oldRot = new Quaternion[Map.Length];
                for (int i = 0; i < Map.Length; i++) if (d.bones[i] != null) oldRot[i] = Quaternion.Inverse(d.frame.rotation) * d.bones[i].rotation;
                d.corr = Corrections(d);
                ApplyPose(d, a, fi, 1f);
                res.Add(Joints(d));
                foreach (var i in joints)
                {
                    int p = parent[i];
                    if (p < 0 || d.bones[i] == null || d.bones[p] == null) continue;
                    if (tmeRest != null && tmeRest[i] != default) twT[i] = Mathf.Max(twT[i], Twist(a.rot[fi, p], a.rot[fi, i], tmeRest[p], tmeRest[i]));
                    if (restD[i] == null || restD[p] == null) continue;
                    var fr = Quaternion.Inverse(d.frame.rotation);
                    twD[i] = Mathf.Max(twD[i], Twist(fr * d.bones[p].rotation, fr * d.bones[i].rotation, restD[p].Value, restD[i].Value));
                    twOld[i] = Mathf.Max(twOld[i], Twist(oldRot[p], oldRot[i], restD[p].Value, restD[i].Value));
                }
            }
            var sb = new System.Text.StringBuilder();
            foreach (var i in joints) sb.Append($" {Map[i].dst} {twT[i]:0}/{twD[i]:0}/{twOld[i]:0}");
            Plugin.L.LogInfo($"[DANCE] torsions max {e.id} (TME / Dale / Dale avant) :{sb}");
        }
        finally { foreach (var (t, p, r) in saved) if (t != null) { t.localPosition = p; t.localRotation = r; } }
        return res;
    }

    static Vector3[] Joints(Dancer d)
    {
        var j = new Vector3[Map.Length];
        for (int i = 0; i < j.Length; i++) j[i] = d.bones[i] != null ? d.frame.InverseTransformPoint(d.bones[i].position) : Vector3.zero;
        return j;
    }
#endif

    internal static void LateTick()
    {
        if (dancers.Count == 0) return;
        List<uint> done = null;
        foreach (var (id, d) in dancers)
        {
            if (d.body == null || d.frame == null) { Finish(d); (done ??= new()).Add(id); continue; }
            float t = Time.time - d.start;
            var a = d.anim;
            // Emote jouée une fois : à la fin, le danseur repasse debout. L'état (chez lui, synchronisé) ne suffit pas :
            // l'animateur du joueur se pilote par déclencheurs et garderait la danse du jeu. On lui demande "repos" chez
            // tout le monde, puis on fond notre dernière image dans son retour au repos.
            if (a != null && a.mode == EndMode.Once && !d.ended && t >= a.Length && d.pc == null) { d.ended = true; if (d.stopAt < 0f) { d.stopAt = Time.time; Finish(d); } }
            if (a != null && a.mode == EndMode.Once && !d.ended && t >= a.Length)
            {
                d.ended = true;
                var before = d.pc.targetState;
                if (d.local && d.state >= 0 && d.pc.targetState == d.state) d.pc.SetState(Idle);
                var animator = d.pc.animator ?? d.pc.GetComponentInChildren<Animator>(true);
                string idle = ButtCopy.AnimName(d.pc, Player.StateMachineLogic.States.Idle), dance = ButtCopy.AnimName(d.pc, Player.StateMachineLogic.States.Dancing);
                if (animator != null)
                {
                    if (!string.IsNullOrEmpty(dance)) animator.ResetTrigger(dance);
                    if (!string.IsNullOrEmpty(idle)) animator.SetTrigger(idle);
                }
                Plugin.L.LogInfo($"[DANCE] fin de l'emote : état {before} -> {d.pc.targetState}, déclencheurs repos '{idle}' / danse '{dance}'");
                if (d.stopAt < 0f) { d.stopAt = Time.time; Finish(d); }
            }
            // Fin : le jeu a quitté l'état de l'emote. Le jeu laisse danser en avançant (sa danse continue) : on garde la
            // nôtre aussi. Sans état suivi par le jeu, l'emote s'arrête quand le joueur bouge
            if (d.stopAt < 0f && t > 0.6f)
            {
                var moved = d.body.position - d.startPos; moved.y = 0f;
                if (d.state >= 0 ? d.pc != null && d.pc.targetState != d.state : moved.magnitude > 0.25f) { d.stopAt = Time.time; Finish(d); }
            }
            // La musique suit le danseur ; coupée pendant une réunion si le danseur ou nous sommes dans la salle de réunion
            var at = d.body.position + Vector3.up;
            bool mute = (d.intro != null || d.loop != null) && (!ModSettings.EmoteMusic || MeetingMute(d.body.position));
            if (d.intro != null) { d.intro.transform.position = at; d.intro.mute = mute; }
            if (d.loop != null) { d.loop.transform.position = at; d.loop.mute = mute; }
            float w = Mathf.Clamp01(t / Fade);
            if (d.stopAt >= 0f) { w = Mathf.Min(w, 1f - (Time.time - d.stopAt) / Fade); if (w <= 0f) { (done ??= new()).Add(id); continue; } }
            if (a == null) continue;
            float ft = FrameAt(a, t);
            int f0 = (int)ft, f1 = Mathf.Min(f0 + 1, a.frames - 1);
            float k = ft - f0;
            var fr = d.frame.rotation;
            ApplyPose(d, a, ft, w);
            if (d.bones[4] != null) { d.head = d.bones[4].rotation; d.headW = w; d.headFrame = Time.frameCount; }
            // Accessoire : à l'endroit de la main de Dale (déjà placée par la danse ci-dessus), avec l'orientation de la main
            // TME (celle de Dale a reçu sa correction d'os, l'accessoire tournerait avec), à la taille de la main de Dale
            var hand = d.prop != null ? d.bones[a.propHand] : null;
            if (hand != null)
            {
                var p = d.prop.transform;
                var hq = Quaternion.Slerp(a.rot[f0, a.propHand], a.rot[f1, a.propHand], k);
                p.localPosition = d.frame.InverseTransformPoint(hand.position) + hq * (Vector3.Lerp(a.propPos[f0], a.propPos[f1], k) * d.propSize);
                p.localRotation = hq * Quaternion.Slerp(a.propRot[f0], a.propRot[f1], k);
                p.localScale = Vector3.Lerp(a.propScale[f0], a.propScale[f1], k) * d.propSize;
            }
        }
        if (done != null) foreach (var id in done) dancers.Remove(id);
    }

    // Le jeu tourne la tête du joueur vers son regard (PlayerController.LateUpdate : angles du regard, jusqu'à 40° en
    // hauteur et 90° de côté, AJOUTÉS à la rotation locale de la tête). S'il passe après notre danse, ce regard
    // s'ajoute à la tête de l'animation (tête trop levée) : on remet celle de la danse, au poids de la danse
    [HarmonyPatch(typeof(PlayerController), nameof(PlayerController.LateUpdate))]
    [HarmonyPostfix]
    static void AfterPlayerLateUpdate(PlayerController __instance)
    {
        if (dancers.Count == 0 || __instance == null || !dancers.TryGetValue(__instance.netId, out var d)) return;
        if (d.headFrame != Time.frameCount || d.bones[4] == null) return;   // notre danse passe après le jeu cette image
        d.bones[4].rotation = Quaternion.Slerp(d.bones[4].rotation, d.head, d.headW);
    }

    // ===================== Réunion : pas de musique dans la salle =====================
    // Seul l'hôte connaît l'état de la partie : il redit "réunion en cours" toutes les 3 s (valable 8 s chez les
    // clients, au cas où le "fin" se perde) et "fin" dès qu'elle se termine
    static float meetingUntil = -1f, nextMeetingSignal;
    static bool serverMeeting;
    static Room.RoomController meetingRoom;

    // Appelé par RoleKit chaque image, sur le serveur
    internal static void ServerTick(GameManager gm)
    {
        var via = WhiteBoardController.instance;
        if (via == null) return;
        bool m = gm.IsState(GameStates.Meeting);
        if (m == serverMeeting && (!m || Time.time < nextMeetingSignal)) return;
        serverMeeting = m;
        nextMeetingSignal = Time.time + 3f;
        NetSignal.Send(via, m ? MeetingOnSignal : MeetingOffSignal);
    }

    static bool MeetingMute(Vector3 dancer)
    {
        if (Time.time >= meetingUntil) return false;
        var board = WhiteBoardController.instance;
        if (board == null) return false;
        if (meetingRoom == null) meetingRoom = Rooms.Of(board);
        bool In(Vector3 p)
        {
            if (meetingRoom == null) return Vector3.Distance(p, board.transform.position) < 6f;   // salle introuvable : près du tableau
            var r = Rooms.At(p + Vector3.up * 0.5f) ?? Rooms.At(p);
            return r != null && (r == meetingRoom || (!string.IsNullOrEmpty(r.roomName) && r.roomName == meetingRoom.roomName));
        }
        var me = NetworkClient.localPlayer;
        return In(dancer) || (me != null && In(me.transform.position));
    }

    // ===================== Copier l'emote d'un joueur (comme TooManyEmotes) =====================
    // Action sur un joueur qui danse une de nos emotes, à côté de la poignée de main et de la claque. Exécutée chez
    // celui qui interagit : il lance la même emote (achetée ou non), calée sur l'image du danseur, sans musique en double
    static Player.Scripts.PlayerInteractable syncWith;

    [HarmonyPatch(typeof(Player.Scripts.PlayerInteractable), nameof(Player.Scripts.PlayerInteractable.SetUpInitialAlternatives))]
    [HarmonyPostfix]
    static void AddCopy(Player.Scripts.PlayerInteractable __instance)
    {
        var alts = __instance.alternatives;
        if (alts == null) return;
        var target = __instance;
        alts.Add(new Props.Scripts.InteractionAlternative(CustomTaskPatches.Text("Copier l'emote", "Copy emote"), Props.Scripts.InteractionPermission.All,
            Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction<NetworkIdentity, NetworkConnectionToClient>>(
                new Action<NetworkIdentity, NetworkConnectionToClient>((_, _) => { Plugin.L.LogInfo($"[DANCE] copier : action sur {target?.name} (possible {CanCopy(target)})"); CopyFrom(target); })),
            false,
            Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<Il2CppSystem.Func<bool>>(new Func<bool>(() => CanCopy(target))),
            0f,
            Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction<float>>(new Action<float>(_ => { })),
            Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction<NetworkIdentity>>(new Action<NetworkIdentity>(_ => { })),
            false, false));
    }

    static bool CanCopy(Player.Scripts.PlayerInteractable target) =>
        target != null && target.netIdentity != NetworkClient.localPlayer && dancers.TryGetValue(target.netId, out var d)
        && d.stopAt < 0f && d.emote?.alt != null && d.anim != null;

    static void CopyFrom(Player.Scripts.PlayerInteractable target)
    {
        if (!CanCopy(target)) return;
        var ec = NetworkClient.localPlayer?.GetComponentInChildren<EmoteController>(true);
        if (ec == null) { Plugin.L.LogWarning("[DANCE] copie : EmoteController local introuvable"); return; }
        syncWith = target;
        try { ec.PlayEmote(dancers[target.netId].emote.alt); }   // passe par AfterPlayEmote, qui demande la copie à l'hôte
        finally { syncWith = null; }
    }

    // Hôte : l'emote que la cible danse en ce moment, lancée chez tout le monde pour le copieur
    static void ServerSync(NetworkIdentity copier, Player.Scripts.PlayerInteractable target)
    {
        if (copier == null || target == null || !dancers.TryGetValue(target.netId, out var d) || d.emote == null) return;
        int k = Array.IndexOf(All, d.emote);
        var via = NetSignal.PlayerInteractableOf(copier);
        if (k < 0 || via == null || target.netId >= (uint)(SyncSpan / 128f)) return;
        NetSignal.Send(via, SyncBase - (target.netId * 128f + k));
        Plugin.L.LogInfo($"[DANCE] {copier.name} copie {d.emote.id} de {target.name}");
    }

    // ===================== Pantin de test (menu debug, hôte) =====================
    // Un vrai joueur réseau sans client (prefab du joueur spawné par l'hôte, avec ton apparence) : même menu
    // d'interaction qu'un joueur (poignée de main, claque, "Copier l'emote"), même chemin réseau pour ses danses
    static GameObject puppet;
    static uint puppetId;

    internal static string TogglePuppet()
    {
        if (puppet != null)
        {
            if (dancers.TryGetValue(puppetId, out var d)) { Finish(d); dancers.Remove(puppetId); }
            NetworkServer.Destroy(puppet); puppet = null; puppetId = 0;
            return "Pantin retiré";
        }
        if (!NetworkServer.active) return "Pantin : hôte uniquement";
        var me = NetworkClient.localPlayer;
        if (me == null) return "Joueur local introuvable";
        var prefab = PlayerPrefab(me);
        if (prefab == null) return "Prefab du joueur introuvable (voir le log)";
        var fwd = me.transform.forward; fwd.y = 0f; fwd.Normalize();
        var go = UnityEngine.Object.Instantiate(prefab, me.transform.position + fwd * 1.8f, Quaternion.LookRotation(-fwd));
        go.name = "Pantin";
        var mine = me.GetComponent<PlayerController>()?.lobbyPlayer;
        var lp = go.GetComponent<Player.Lobby.LobbyPlayer>();
        if (lp != null)
        {
            lp.Networkusername = CustomTaskPatches.Text("Pantin", "Puppet");
            if (mine != null) lp.NetworkplayerCustomizationJson = mine.playerCustomizationJson;
        }
        NetworkServer.Spawn(go);
        puppet = go;
        puppetId = go.GetComponent<NetworkIdentity>().netId;
        // Apparence : la tienne
        try
        {
            var look = mine?.playerCustomization;
            var c = go.GetComponentInChildren<Player.Scripts.PlayerCustomizer>(true);
            if (look != null && c != null) c.Customize(look, mine.playerRole, false, false);
        }
        catch (Exception ex) { Plugin.L.LogWarning("[DANCE] pantin, apparence : " + ex.Message); }
        // Pas de client derrière : l'anti-triche du serveur le verrait "téléporté" et planterait en signalant sa connexion (nulle)
        foreach (var ac in go.GetComponentsInChildren<AntiCheat.PlayerMovementAntiCheat>(true)) ac.enabled = false;
        Plugin.L.LogInfo($"[DANCE] pantin spawné : {prefab.name}, netId {puppetId}, LobbyPlayer {(lp != null)}, PlayerInteractable {(NetSignal.PlayerInteractableOf(go.GetComponent<NetworkIdentity>()) != null)}");
        return "Pantin posé devant toi";
    }

    // Le prefab du joueur en partie : celui dont le joueur local est la copie ("Player(Clone)")
    static GameObject PlayerPrefab(NetworkIdentity me)
    {
        var nm = NetworkManager.singleton;
        if (nm == null) return null;
        string want = me.name.Replace("(Clone)", "").Trim();
        var names = new System.Text.StringBuilder();
        if (nm.playerPrefab != null) { names.Append(nm.playerPrefab.name).Append(" (playerPrefab) ; "); if (nm.playerPrefab.name == want) return nm.playerPrefab; }
        foreach (var p in nm.spawnPrefabs)
        {
            if (p == null) continue;
            names.Append(p.name).Append(" ; ");
            if (p.name == want) return p;
        }
        Plugin.L.LogWarning($"[DANCE] pantin : pas de prefab '{want}' parmi : {names}");
        return null;
    }

    // Le pantin n'a pas de LobbyPlayer : le calcul des actions "promouvoir / rétrograder assistant" plante (NullReference
    // dans GetAlternatives), ce qui annule toute interaction avec lui
    static bool IsPuppet(Player.Scripts.PlayerInteractable pi) => puppetId != 0 && pi != null && pi.netId == puppetId;

    [HarmonyPatch(typeof(Player.Scripts.PlayerInteractable), nameof(Player.Scripts.PlayerInteractable.CanPromoteToAssistant))]
    [HarmonyPrefix]
    static bool BeforeCanPromote(Player.Scripts.PlayerInteractable __instance, ref bool __result) { if (!IsPuppet(__instance)) return true; __result = false; return false; }

    [HarmonyPatch(typeof(Player.Scripts.PlayerInteractable), nameof(Player.Scripts.PlayerInteractable.CanDemoteFromAssistant))]
    [HarmonyPrefix]
    static bool BeforeCanDemote(Player.Scripts.PlayerInteractable __instance, ref bool __result) { if (!IsPuppet(__instance)) return true; __result = false; return false; }

    static Player.Scripts.PlayerInteractable PuppetInteractable() =>
        puppet == null ? null : NetSignal.PlayerInteractableOf(puppet.GetComponent<NetworkIdentity>());

    internal static string PuppetDance()
    {
        if (puppet == null) { var r = TogglePuppet(); if (puppet == null) return r; }
        var pi = PuppetInteractable();
        if (pi == null) return "PlayerInteractable du pantin introuvable";
        var rnd = new System.Random();
        for (int n = 0; n < 20; n++)
        {
            int i = rnd.Next(All.Length);
            if (All[i].alt == null || Load(All[i]) == null) continue;
            NetSignal.Send(pi, PlaySignal - i);
            return $"Le pantin danse : {All[i].title}";
        }
        return "Aucune emote chargée";
    }

    internal static string CopyPuppet()
    {
        var pi = PuppetInteractable();
        if (pi == null || !CanCopy(pi)) return "Le pantin ne danse pas";
        CopyFrom(pi);
        return "Copie du pantin";
    }

    internal static Transform Deep(Transform t, string name)
    {
        foreach (var x in t.GetComponentsInChildren<Transform>(true)) if (x.name == name) return x;
        return null;
    }
}
