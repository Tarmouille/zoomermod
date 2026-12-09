#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DaleMod;

// Debug seulement : convertit les animations des emotes (Dance.All) depuis le mod Lethal Company TooManyEmotes
// installé sur cette machine, une fois au lancement s'il en manque, dans le dossier Assets\emotes du jeu (à recopier
// dans DaleMod\Assets\emotes pour les livrer). Format DMEMO3 : nombre d'os, images, première image de la boucle, images
// par seconde, fin (Dance.EndMode), accessoire ou non, hanches au repos, puis par image la position des hanches, la
// rotation de chaque os (repère du squelette) et, avec un accessoire, position / rotation / échelle de son modèle dans
// le repère de la main qui le tient (son numéro d'os suit le drapeau "accessoire" dans l'en-tête).
// Une emote TME en deux parties (<nom>_start puis <nom>_loop) est mise bout à bout : le début, puis la boucle.
// Fin : boucle si l'animation TME boucle ; sinon pose tenue pour les "..._pose", et emote terminée pour les autres.
// Emotes d'autres packs (Emote.pack, add-ons de TME) : animations humanoïdes elles aussi, jouées sur le même squelette TME.
// Accessoire : dans TME il est posé à la racine du squelette et animé par sa propre animation (même nom que lui).
static class DanceBake
{
    const float Fps = 30f;
    static bool done;

    internal static void Tick()
    {
        if (Time.realtimeSinceStartup < 5f) return;
        if (!done)
        {
            done = true;
            var missing = new List<Dance.Emote>();
            foreach (var e in Dance.All) if (!File.Exists(Dance.AnimFile(e))) missing.Add(e);
            if (missing.Count > 0) Bake(missing);
        }
        if (Time.frameCount % 60 == 0) Dump();
    }

    // ===================== Comparaison des squelettes (diagnostic) =====================
    // BepInEx\dance_dump.txt (un id d'emote par ligne) : positions des articulations du squelette TME et de Dale (repère
    // du personnage) au repos puis à 6 images de chaque emote -> BepInEx\dance_dump\<id>.csv, dessinées par
    // tools/draw_dance_dump.py. Attend qu'un personnage soit à l'écran (menu de personnalisation, partie).
    static string DumpList => Path.Combine(BepInEx.Paths.BepInExRootPath, "dance_dump.txt");

    static void Dump()
    {
        if (!File.Exists(DumpList)) return;
        Transform rig = null;
        foreach (var t in Object.FindObjectsOfType<Transform>())
            if (t.name == "metarig" && t.Find("spine") != null && t.gameObject.activeInHierarchy) { rig = t; break; }
        if (rig == null) return;
        var ids = new List<string>(File.ReadAllLines(DumpList));
        File.Delete(DumpList);
        var outDir = Path.Combine(BepInEx.Paths.BepInExRootPath, "dance_dump");
        Directory.CreateDirectory(outDir);
        string dir = null;
        foreach (var d in TmeFolders()) { dir = d; break; }
        if (dir == null) return;
        var bundles = new List<IntPtr>();
        var packs = new Dictionary<string, IntPtr>();
        IntPtr misc = IntPtr.Zero;
        GameObject sk = null;
        try
        {
            misc = OpenBundle(Path.Combine(dir, "misc"));
            sk = Object.Instantiate(Asset<GameObject>(misc, "humanoid_skeleton"), new Vector3(0f, -500f, 0f), Quaternion.identity);
            var anim = sk.GetComponent<Animator>();
            if (anim != null) { anim.runtimeAnimatorController = null; anim.applyRootMotion = false; }
            var root = sk.transform;
            var bones = new Transform[Dance.Map.Length];
            for (int i = 0; i < bones.Length; i++) bones[i] = Dance.Deep(root, Dance.Map[i].src);
            Vector3[] Tme() { var j = new Vector3[bones.Length]; for (int i = 0; i < j.Length; i++) j[i] = bones[i] != null ? root.InverseTransformPoint(bones[i].position) : Vector3.zero; return j; }
            var rest = Tme();
            WriteSkeleton(root, bones);
            foreach (var f in Directory.GetFiles(dir, "emotes_*")) { var b = OpenBundle(f); if (b != IntPtr.Zero) bundles.Add(b); }
            foreach (var raw in ids)
            {
                var id = raw.Trim();
                var e = Array.Find(Dance.All, x => x.id == id);
                var a = e != null ? Dance.Load(e) : null;
                if (a == null) { Plugin.L.LogWarning("[DANCE] comparaison : emote inconnue ou sans animation : " + id); continue; }
                var frames = new int[6];
                for (int i = 0; i < frames.Length; i++) frames[i] = (a.frames - 1) * i / (frames.Length - 1);
                var dale = Dance.DalePoses(rig, e, frames);
                Clips(e, bundles, packs, out var start, out var loop);
                if (loop == null) continue;
                var tme = new List<Vector3[]> { rest };
                foreach (var f in frames)
                {
                    if (f < a.loopStart && start != null) start.SampleAnimation(sk, f / Fps);
                    else loop.SampleAnimation(sk, Mathf.Min((f - a.loopStart) / Fps, loop.length));
                    tme.Add(Tme());
                }
                using var w = new StreamWriter(Path.Combine(outDir, id + ".csv"));
                w.WriteLine("squelette;image;os;x;y;z");
                void Write(string who, List<Vector3[]> poses)
                {
                    for (int p = 0; p < poses.Count; p++)
                        for (int i = 0; i < poses[p].Length; i++)
                            w.WriteLine(FormattableString.Invariant($"{who};{(p == 0 ? -1 : frames[p - 1])};{i};{poses[p][i].x};{poses[p][i].y};{poses[p][i].z}"));
                }
                Write("tme", tme);
                if (dale != null) Write("dale", dale);
                Plugin.L.LogInfo($"[DANCE] comparaison {id} écrite ({rig.root.name})");
            }
        }
        catch (Exception ex) { Plugin.L.LogError("[DANCE] comparaison : " + ex); }
        finally
        {
            if (sk != null) Object.Destroy(sk);
            foreach (var b in bundles) try { AssetBundle.Unload_Injected(b, true); } catch { }
            foreach (var b in packs.Values) if (b != IntPtr.Zero) try { AssetBundle.Unload_Injected(b, true); } catch { }
            if (misc != IntPtr.Zero) try { AssetBundle.Unload_Injected(misc, true); } catch { }
        }
    }

    // Squelette TME au repos (avant toute animation) : par os, direction vers l'os suivant dans le repère de l'os (nulle
    // en bout de chaîne) et orientation dans le repère du squelette (Dance.Corrections)
    static void WriteSkeleton(Transform root, Transform[] bones)
    {
        var lines = new List<string>();
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] == null) continue;
            int j = Dance.Child[i];
            var v = j >= 0 && bones[j] != null ? Quaternion.Inverse(bones[i].rotation) * (bones[j].position - bones[i].position) : Vector3.zero;
            var q = Quaternion.Inverse(root.rotation) * bones[i].rotation;
            lines.Add(FormattableString.Invariant($"{i};{v.x};{v.y};{v.z};{q.x};{q.y};{q.z};{q.w}"));
        }
        File.WriteAllLines(Dance.SkeletonFile, lines);
    }

    static string[] ModRoots()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new[]
        {
            Path.Combine(appData, "Thunderstore Mod Manager", "DataFolder", "LethalCompany"),
            Path.Combine(appData, "r2modmanPlus-local", "LethalCompany"),
            Path.Combine(appData, "com.kesomannen.gale", "lethal-company"),
            @"C:\Program Files (x86)\Steam\steamapps\common\Lethal Company\BepInEx\plugins",
        };
    }

    // Bundle d'un autre pack d'emotes (Emote.pack : fin de son chemin), cherché dans les profils des gestionnaires de mods
    static string PackFile(string pack)
    {
        var suffix = pack.Replace('/', Path.DirectorySeparatorChar);
        foreach (var root in ModRoots())
        {
            if (!Directory.Exists(root)) continue;
            string[] found;
            try { found = Directory.GetFiles(root, Path.GetFileName(suffix), SearchOption.AllDirectories); } catch { continue; }
            foreach (var f in found) if (f.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return f;
        }
        return null;
    }

    // Animations d'une emote : début (ou null) et boucle, depuis TME ou depuis son pack (ouvert une fois, gardé dans packs)
    static void Clips(Dance.Emote e, List<IntPtr> tme, Dictionary<string, IntPtr> packs, out AnimationClip start, out AnimationClip loop)
    {
        if (e.pack == null)
        {
            start = Find(tme, e.tme + "_start");
            loop = Find(tme, e.tme + "_loop") ?? Find(tme, e.tme);
            return;
        }
        if (!packs.TryGetValue(e.pack, out var b))
        {
            var f = PackFile(e.pack);
            b = f != null ? OpenBundle(f) : IntPtr.Zero;
            packs[e.pack] = b;
            Plugin.L.LogInfo($"[DANCE] pack {e.pack} : {f ?? "introuvable"}");
        }
        start = b != IntPtr.Zero && e.start != null ? Asset<AnimationClip>(b, e.start) : null;
        loop = b != IntPtr.Zero ? Asset<AnimationClip>(b, e.tme) : null;
    }

    static IEnumerable<string> TmeFolders()
    {
        foreach (var root in ModRoots())
        {
            if (!Directory.Exists(root)) continue;
            string[] found;
            try { found = Directory.GetFiles(root, "misc", SearchOption.AllDirectories); } catch { continue; }
            foreach (var f in found)
                if (f.Contains("TooManyEmotes") && File.Exists(Path.Combine(Path.GetDirectoryName(f), "emotes_0"))) yield return Path.GetDirectoryName(f);
        }
    }

    // Le moteur renvoie une poignée GC (Unmarshal.UnmarshalUnityObject<T> est générique, introuvable dans le jeu)
    static Il2CppSystem.Object FromHandle(IntPtr h)
    {
        if (h == IntPtr.Zero) return null;
        var gc = UnityEngine.Bindings.Unmarshal.FromIntPtrUnsafe(h);
        var o = gc.Target;
        gc.Free();
        return o;
    }

    // AssetBundle.LoadFromFile / LoadAsset de l'interop passent le nom par un ReadOnlySpan absent du jeu
    // (MissingMethodException) : on appelle directement les fonctions du moteur avec le texte épinglé.
    // Le type AssetBundle n'est pas connu de l'interop dans ce jeu : on garde le pointeur natif du paquet
    static unsafe IntPtr OpenBundle(string path)
    {
        IntPtr h;
        fixed (char* c = path)
        {
            var span = new UnityEngine.Bindings.ManagedSpanWrapper(c, path.Length);
            h = AssetBundle.LoadFromFile_Internal_Injected(ref span, 0u, 0ul);
        }
        var o = FromHandle(h);
        return o == null ? IntPtr.Zero : new Object(o.Pointer).m_CachedPtr;
    }

    static unsafe T Asset<T>(IntPtr b, string name) where T : Object
    {
        IntPtr h;
        fixed (char* c = name)
        {
            var span = new UnityEngine.Bindings.ManagedSpanWrapper(c, name.Length);
            h = AssetBundle.LoadAsset_Internal_Injected(b, ref span, Il2CppInterop.Runtime.Il2CppType.Of<T>());
        }
        return FromHandle(h)?.TryCast<T>();
    }

    static AnimationClip Find(List<IntPtr> bundles, string name)
    {
        foreach (var b in bundles) { var c = Asset<AnimationClip>(b, name); if (c != null) return c; }
        return null;
    }

    static void Bake(List<Dance.Emote> emotes)
    {
        string dir = null;
        foreach (var d in TmeFolders()) { dir = d; break; }
        if (dir == null) { Plugin.L.LogWarning("[DANCE] TooManyEmotes introuvable sur cette machine : pas de conversion"); return; }
        Plugin.L.LogInfo($"[DANCE] conversion de {emotes.Count} emotes depuis {dir}");
        var bundles = new List<IntPtr>();
        var packs = new Dictionary<string, IntPtr>();
        IntPtr misc = IntPtr.Zero;
        GameObject sk = null;
        try
        {
            misc = OpenBundle(Path.Combine(dir, "misc"));
            if (misc == IntPtr.Zero) { Plugin.L.LogWarning("[DANCE] misc illisible"); return; }
            var prefab = Asset<GameObject>(misc, "humanoid_skeleton");
            if (prefab == null) { Plugin.L.LogWarning("[DANCE] squelette TME introuvable"); return; }
            foreach (var f in Directory.GetFiles(dir, "emotes_*")) { var b = OpenBundle(f); if (b != IntPtr.Zero) bundles.Add(b); }
            var props = OpenBundle(Path.Combine(dir, "emote_props"));
            if (props != IntPtr.Zero) bundles.Add(props);

            sk = Object.Instantiate(prefab, new Vector3(0f, -500f, 0f), Quaternion.identity);
            var anim = sk.GetComponent<Animator>();
            if (anim != null) { anim.runtimeAnimatorController = null; anim.applyRootMotion = false; }
            var root = sk.transform;
            var bones = new Transform[Dance.Map.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i] = Dance.Deep(root, Dance.Map[i].src);
                if (bones[i] == null) Plugin.L.LogWarning("[DANCE] os source manquant : " + Dance.Map[i].src);
            }
            if (bones[0] == null) return;
            WriteSkeleton(root, bones);
            Vector3 rest = root.InverseTransformPoint(bones[0].position);
            Directory.CreateDirectory(Path.GetDirectoryName(Dance.AnimFile(emotes[0])));

            foreach (var e in emotes)
            {
                Clips(e, bundles, packs, out var start, out var loop);
                if (loop == null) { Plugin.L.LogWarning($"[DANCE] {e.tme} introuvable {(e.pack != null ? "dans " + e.pack : "dans TME")}"); continue; }
                var mode = loop.isLooping ? Dance.EndMode.Loop : e.tme.EndsWith("_pose") ? Dance.EndMode.Hold : Dance.EndMode.Once;
                GameObject prop = null; AnimationClip propClip = null; Transform propMesh = null;
                if (e.prop != null)
                {
                    var pf = props != IntPtr.Zero ? Asset<GameObject>(props, e.prop) : null;
                    propClip = props != IntPtr.Zero ? Asset<AnimationClip>(props, e.prop) : null;
                    if (pf != null)
                    {
                        // Posé comme TME : à la racine du squelette, sans décalage ni rotation (le modèle du carton est tourné de
                        // 180° dans son prefab)
                        prop = Object.Instantiate(pf, root, false);
                        prop.transform.localPosition = Vector3.zero;
                        prop.transform.localRotation = Quaternion.identity;
                        // Animation : même nom que l'objet, LoadAsset ne la trouve pas ; on la prend dans son animateur
                        var pa = prop.GetComponent<Animator>();
                        if (propClip == null && pa?.runtimeAnimatorController != null)
                            foreach (var c in pa.runtimeAnimatorController.animationClips) if (c != null && (propClip == null || c.name == e.prop)) propClip = c;
                        if (pa != null) pa.runtimeAnimatorController = null;
                        propMesh = prop.GetComponentInChildren<MeshFilter>(true)?.transform;
                    }
                    Plugin.L.LogInfo($"[DANCE] accessoire {e.prop} : modèle {(pf != null)}, maillage {propMesh?.name}, animation {(propClip != null ? $"{propClip.name} {propClip.length:0.00} s" : "absente")}");
                }
                int startFrames = start != null ? Mathf.CeilToInt(start.length * Fps) : 0;
                int loopFrames = Mathf.CeilToInt(loop.length * Fps) + 1;   // dernière image = retour au début de la boucle
                void Sample(AnimationClip c, float t)
                {
                    c.SampleAnimation(sk, Mathf.Min(t, c.length));
                    if (propMesh != null && propClip != null) propClip.SampleAnimation(prop, Mathf.Min(t, propClip.length));
                }
                // Main qui tient l'accessoire : la plus proche en moyenne quand il est visible. Il est enregistré par
                // rapport à elle, pour suivre la main de Dale malgré des proportions différentes de celles du squelette TME
                int hand = -1;
                if (propMesh != null)
                {
                    int l = Array.FindIndex(Dance.Map, m => m.src == "hand.L"), r = Array.FindIndex(Dance.Map, m => m.src == "hand.R");
                    float dl = 0f, dr = 0f;
                    for (int f = 0; f < loopFrames; f += 3)
                    {
                        Sample(loop, f / Fps);
                        if (propMesh.lossyScale.sqrMagnitude < 1e-6f) continue;
                        dl += Vector3.Distance(propMesh.position, bones[l].position);
                        dr += Vector3.Distance(propMesh.position, bones[r].position);
                    }
                    hand = dl < dr ? l : r;
                }
                using (var w = new BinaryWriter(File.Create(Dance.AnimFile(e))))
                {
                    w.Write("DMEMO3"); w.Write(bones.Length); w.Write(startFrames + loopFrames); w.Write(startFrames); w.Write(Fps);
                    w.Write((byte)mode); w.Write(propMesh != null);
                    if (propMesh != null) w.Write(hand);
                    w.Write(rest.x); w.Write(rest.y); w.Write(rest.z);
                    void Frame(AnimationClip c, float t)
                    {
                        Sample(c, t);
                        var p = root.InverseTransformPoint(bones[0].position);
                        w.Write(p.x); w.Write(p.y); w.Write(p.z);
                        foreach (var b in bones)
                        {
                            var q = b != null ? Quaternion.Inverse(root.rotation) * b.rotation : Quaternion.identity;
                            w.Write(b != null); w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w);
                        }
                        if (propMesh == null) return;
                        // Dans le repère de la main (rotation de la main, unités du squelette)
                        var h = bones[hand];
                        var hq = Quaternion.Inverse(root.rotation) * h.rotation;
                        var pp = Quaternion.Inverse(hq) * (root.InverseTransformPoint(propMesh.position) - root.InverseTransformPoint(h.position));
                        var pq = Quaternion.Inverse(h.rotation) * propMesh.rotation;
                        var ps = propMesh.lossyScale; var rs = root.lossyScale;
                        w.Write(pp.x); w.Write(pp.y); w.Write(pp.z);
                        w.Write(pq.x); w.Write(pq.y); w.Write(pq.z); w.Write(pq.w);
                        w.Write(ps.x / rs.x); w.Write(ps.y / rs.y); w.Write(ps.z / rs.z);
                    }
                    for (int f = 0; f < startFrames; f++) Frame(start, f / Fps);
                    for (int f = 0; f < loopFrames; f++) Frame(loop, f / Fps);
                }
                if (prop != null) Object.Destroy(prop);
                Plugin.L.LogInfo($"[DANCE] {e.id} converti : début {(start != null ? $"{start.length:0.00} s" : "aucun")}, boucle {loop.length:0.00} s, fin {mode}{(propMesh != null ? $", accessoire dans {Dance.Map[hand].src}" : "")}");
            }
        }
        catch (Exception ex) { Plugin.L.LogError("[DANCE] conversion : " + ex); }
        finally
        {
            if (sk != null) Object.Destroy(sk);
            foreach (var b in bundles) try { AssetBundle.Unload_Injected(b, true); } catch { }
            foreach (var b in packs.Values) if (b != IntPtr.Zero) try { AssetBundle.Unload_Injected(b, true); } catch { }
            if (misc != IntPtr.Zero) try { AssetBundle.Unload_Injected(misc, true); } catch { }
        }
    }
}
#endif
