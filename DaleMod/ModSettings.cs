using UnityEngine;

namespace DaleMod;

// Réglages personnels du mod dans les options du jeu (GameSettingsManager) : choix Activé / Désactivé, valables chez
// soi seulement. Enregistrés dans PlayerPrefs : le jeu ne connaît pas ces réglages quand il charge ses options.
static class ModSettings
{
    sealed class Toggle
    {
        public string Key, Category, LabelFr, LabelEn, HintFr, HintEn;
        public Setting Setting;
        public float Saved = -1f;
        public bool On => (Setting != null ? Setting.Value : Saved >= 0f ? Saved : (Saved = PlayerPrefs.GetFloat(Key, 1f))) >= 0.5f;
    }

    static readonly Toggle Music = new()
    {
        Key = "dalemod.emotemusic", Category = "audio",
        LabelFr = "Musique des emotes (ZoomerMod)", LabelEn = "Emote music (ZoomerMod)",
        HintFr = "Désactivée : tu n'entends plus la musique des emotes dansées. Les autres joueurs l'entendent toujours.",
        HintEn = "Off: you no longer hear the music of dance emotes. Other players still hear it.",
    };

    static readonly Toggle Visual = new()
    {
        Key = "dalemod.visualfx", Category = "graphic",
        LabelFr = "Effets visuels (ZoomerMod)", LabelEn = "Visual effects (ZoomerMod)",
        HintFr = "Désactivé : plus de sang ni de caca (sur ton écran et dans le décor), d'eau ni de poudre d'extincteur sur ton écran. Chez toi seulement.",
        HintEn = "Off: no more blood or poop (on your screen and around the office), water or extinguisher powder on your screen. Only for you.",
    };

    static readonly Toggle[] All = { Music, Visual };

    internal static bool EmoteMusic => Music.On;
    internal static bool VisualEffects => Visual.On;

    static float nextCheck;
    static bool missingLogged;

    internal static string Localize(string key)
    {
        foreach (var t in All)
        {
            if (key == t.Key + ".label") return CustomTaskPatches.Text(t.LabelFr, t.LabelEn);
            if (key == t.Key + ".hint") return CustomTaskPatches.Text(t.HintFr, t.HintEn);
            if (key == t.Key + ".on") return CustomTaskPatches.Text("Activé", "On");
            if (key == t.Key + ".off") return CustomTaskPatches.Text("Désactivé", "Off");
        }
        return null;
    }

    // Chaque image (DebugMenu.Update), une vérification par seconde
    internal static void Tick()
    {
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 1f;
        var m = GameSettingsManager.instance;
        if (m?.categories == null) return;
        Setting model = null;
        foreach (var t in All) t.Setting = null;
        foreach (var c in m.categories)
            if (c?.Settings != null)
                foreach (var st in c.Settings)
                {
                    if (st == null) continue;
                    foreach (var t in All) if (st.Key == t.Key) t.Setting = st;
                    if (model == null && st.type == SettingType.MultiChoice && st.alternatives != null && st.alternatives.Count == 2) model = st;
                }
        foreach (var t in All)
        {
            if (t.Setting == null && !Add(m, t, model)) continue;
            if (t.Setting.Value != t.Saved)
            {
                t.Saved = t.Setting.Value;
                PlayerPrefs.SetFloat(t.Key, t.Saved);
                PlayerPrefs.Save();
                Plugin.L.LogInfo($"[SETTINGS] {t.Key} : {(t.On ? "activé" : "désactivé")}");
            }
        }
    }

    static bool Add(GameSettingsManager m, Toggle t, Setting model)
    {
        SettingCategory cat = null;
        foreach (var c in m.categories)
            if (c?.Settings != null && c.CategoryName != null && c.CategoryName.ToLowerInvariant().Contains(t.Category)) { cat = c; break; }
        if (cat == null || model == null)
        {
            if (!missingLogged)
            {
                missingLogged = true;
                var names = new System.Text.StringBuilder();
                foreach (var c in m.categories) names.Append(c?.CategoryName).Append(" ; ");
                Plugin.L.LogWarning($"[SETTINGS] {t.Key} : catégorie '{t.Category}' {(cat == null ? "introuvable" : "ok")}, modèle {(model == null ? "introuvable" : "ok")} ({names})");
            }
            return false;
        }
        var alts = new Il2CppSystem.Collections.Generic.List<SettingAlternative>();
        alts.Add(new SettingAlternative("off", t.Key + ".off"));
        alts.Add(new SettingAlternative("on", t.Key + ".on"));
        t.Setting = new Setting
        {
            Key = t.Key, label = t.Key + ".label", hint = t.Key + ".hint",
            type = SettingType.MultiChoice, alternatives = alts, roundTo = model.roundTo,
            additionalInfo = model.additionalInfo, presetName = model.presetName,
            Value = PlayerPrefs.GetFloat(t.Key, 1f),
        };
        cat.Settings.Add(t.Setting);
        t.Saved = t.Setting.Value;
        Plugin.L.LogInfo($"[SETTINGS] réglage '{t.Key}' ajouté à la catégorie {cat.CategoryName} (valeur {t.Saved})");
        return true;
    }
}
