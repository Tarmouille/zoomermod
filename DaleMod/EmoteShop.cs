using System;
using System.Collections.Generic;
using Computer.Scripts.System;
using GameManagement;
using GameManagement.StateMachine;
using HarmonyLib;
using Il2CppSystem.FileSystem;
using Il2CppSystem.FileSystemInstances;
using Mirror;
using Player.Lobby;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DaleMod;

// Boutique d'emotes sur les PC du bureau. Les emotes musicales (roue H, Dance.Emotes) s'achètent avec des points
// gagnés pendant la partie, perdus à la fin (rien n'est sauvegardé). Les emotes sans musique (roue G) et Company Jig
// sont offertes. En Debug, tout peut être débloqué (menu F7).
// - Points (par joueur, comptés par l'hôte) : salaire à la minute + prime par tâche terminée. Manager, assistant et
//   janitor n'ont qu'une tâche à la fois : prime plus grosse (et meilleur salaire pour le manager).
// - Chaque joueur a ses 6 emotes proposées, tirées parmi celles qu'il n'a pas, renouvelées à chaque réunion.
// - Prix et chances par rareté, raretés reprises de TooManyEmotes (fichiers emotes_0..3 = commune..légendaire).
// Réseau : l'hôte diffuse toutes les 2 s, via le PlayerInteractable de chaque joueur, ses points, ses emotes et la
// graine de son tirage (signaux porteurs d'un nombre, NetSignal.OnRange) ; chacun calcule les 6 emotes de la même façon.
// Les clics sur un PC sont rejoués chez tous les joueurs (RpcClick) : la fenêtre se construit pareil partout, et
// l'hôte valide lui-même un achat quand il voit le clic.
static class EmoteShop
{
    // ===================== Réglages =====================
    const float SalaryPerMinute = 5f, ManagerSalaryPerMinute = 7f;
    const int TaskBonus = 5, OneTaskRoleBonus = 20;   // manager, assistant, janitor : une tâche à la fois
    const int Offers = 6;
    static readonly string[] RarityFr = { "Commune", "Rare", "Épique", "Légendaire" }, RarityEn = { "Common", "Rare", "Epic", "Legendary" };
    static readonly int[] Price = { 50, 100, 200, 300 };
    static readonly int[] Odds = { 10, 40, 45, 5 };   // chances (sur 100) par rareté, pour chaque emote proposée
    internal static readonly string[] RarityColor = { "#b0b0b0", "#4da6ff", "#b45cff", "#ffa31a" };
    // Mêmes couleurs en valeurs (ColorUtility.TryParseHtmlString est cassé dans le jeu : Span absent de l'interop)
    static readonly Color[] RarityRgb = { new(0.69f, 0.69f, 0.69f), new(0.30f, 0.65f, 1f), new(0.71f, 0.36f, 1f), new(1f, 0.64f, 0.10f) };

    // Rareté TME de chaque emote musicale (ou la nôtre pour celles des autres packs) (-1 : offerte)
    static readonly Dictionary<string, int> Rarity = new()
    {
        ["dance_moves"] = 0, ["feelin_royal"] = 0,
        ["broke_up"] = 1, ["firework"] = 1, ["go_with_the_flow"] = 1, ["im_diamond"] = 1, ["jubi_slide"] = 1, ["macarena"] = 1,
        ["made_you_look"] = 1, ["miku_miku_beam"] = 1, ["mine"] = 1, ["say_so"] = 1, ["starting_prance"] = 1, ["stuck"] = 1, ["work_it_out"] = 1,
        ["all_i_want_for_christmas"] = 2, ["apt"] = 2, ["bad_guy"] = 2, ["best_mates"] = 2, ["build_up"] = 2, ["bye_bye_bye"] = 2,
        ["california_gurls"] = 2, ["dont_start_now"] = 2, ["get_hot"] = 2, ["hey_now"] = 2, ["intensity"] = 2, ["kindness_punk"] = 2,
        ["never_gonna_give"] = 2, ["poki"] = 2, ["rebellious"] = 2, ["smug_dance"] = 2, ["the_dance_laroi"] = 2, ["the_spark"] = 2,
        ["get_down"] = 3, ["sexy_saxophone"] = 3,
        // Autres packs (pas de rareté chez eux) : choisies par nous
        ["oiiaa_cat"] = 1, ["oiiaa_cat_moving"] = 1, ["what_is_love"] = 1, ["tokatoka"] = 1, ["dare"] = 1,
        ["2_phut_hon"] = 2, ["bling_bang_born"] = 2, ["chipi_chapa"] = 2, ["caffeinated"] = 2, ["carson"] = 2, ["devilspawn"] = 2,
        ["chika"] = 3, ["virtual_insanity"] = 3,
        ["company_jig"] = -1,
    };

    internal static int RarityOf(Dance.Emote e) => Rarity.TryGetValue(e.id, out var r) ? r : 1;
    internal static int PriceOf(Dance.Emote e) => RarityOf(e) < 0 ? 0 : Price[RarityOf(e)];

    // Debug : tout débloquer pour soi (menu F7)
    internal static bool DebugUnlockAll;

    // ===================== État d'un joueur (chez tout le monde ; fait foi chez l'hôte) =====================
    sealed class Shop
    {
        public float points; public ulong owned; public int seed = -1;
        public int[] offers = new int[0];   // indices dans Dance.Emotes
        public int sentPoints = -1, sentSeed = -1; public ulong sentOwned = ulong.MaxValue;
    }
    static readonly Dictionary<uint, Shop> shops = new();   // netId du joueur -> boutique

    static Shop Of(uint netId) => shops.TryGetValue(netId, out var s) ? s : shops[netId] = new Shop();

    // Emote utilisable par le joueur local
    internal static bool Unlocked(Dance.Emote e)
    {
        if (DebugUnlockAll || RarityOf(e) < 0 || Array.IndexOf(Dance.Emotes, e) < 0) return true;
        var me = NetworkClient.localPlayer;
        return me != null && shops.TryGetValue(me.netId, out var s) && (s.owned & Bit(e)) != 0;
    }

    static ulong Bit(Dance.Emote e) => 1UL << Array.IndexOf(Dance.Emotes, e);

    // Les 6 emotes proposées : rareté tirée selon Odds, puis une emote de cette rareté, ni possédée ni déjà proposée
    static int[] Roll(int seed, ulong owned)
    {
        var rnd = new System.Random(seed);
        var picks = new List<int>();
        for (int n = 0; n < Offers; n++)
        {
            int roll = rnd.Next(100), rar = 0;
            for (int acc = 0; rar < Odds.Length; rar++) { acc += Odds[rar]; if (roll < acc) break; }
            // Rareté épuisée : la plus proche qui a encore des emotes
            int pick = -1;
            for (int d = 0; d < 4 && pick < 0; d++)
                foreach (var r in new[] { rar - d, rar + d })
                {
                    if (r < 0 || r > 3 || pick >= 0) continue;
                    var pool = new List<int>();
                    for (int i = 0; i < Dance.Emotes.Length; i++)
                        if (RarityOf(Dance.Emotes[i]) == r && (owned & (1UL << i)) == 0 && !picks.Contains(i)) pool.Add(i);
                    if (pool.Count > 0) pick = pool[rnd.Next(pool.Count)];
                }
            if (pick < 0) break;   // tout est déjà acheté ou proposé
            picks.Add(pick);
        }
        return picks.ToArray();
    }

    // ===================== Réseau =====================
    const float PointsBase = -2_000_000f, SeedBase = -5_000_000f;
    // Emotes possédées : 18 bits par signal (un float garde les entiers exacts jusqu'à 2^24), 3 groupes = 54 emotes au plus
    static readonly float[] OwnedBase = { -3_000_000f, -4_000_000f, -6_000_000f };
    const int Span = 999_999, GroupBits = 18;
    const ulong GroupMask = (1UL << GroupBits) - 1;

    internal static void Register()
    {
        Meetings.Started += OnMeetingStarted;
        NetSignal.OnRange(PointsBase - Span, PointsBase, (it, v) => { var s = Of(it.netId); if (!NetworkServer.active) s.points = PointsBase - v; });
        for (int g = 0; g < OwnedBase.Length; g++)
        {
            float b = OwnedBase[g]; int shift = g * GroupBits;
            NetSignal.OnRange(b - Span, b, (it, v) => { var s = Of(it.netId); if (!NetworkServer.active) s.owned = (s.owned & ~(GroupMask << shift)) | ((ulong)(b - v) << shift); });
        }
        NetSignal.OnRange(SeedBase - Span, SeedBase, (it, v) =>
        {
            var s = Of(it.netId);
            int seed = (int)(SeedBase - v);
            if (NetworkServer.active || seed == s.seed) return;
            s.seed = seed;
            s.offers = Roll(seed, s.owned);   // les emotes possédées sont envoyées avant la graine
        });
    }

    // ===================== Hôte : points, tirages, achats =====================
    static float lastSalary = -1f, nextBroadcast;
    static readonly System.Random hostRnd = new();

    internal static void ServerTick(GameManager gm)
    {
        if (gm == null) return;
        if (gm.IsState(GameStates.WaitingForPlayerConnections)) { if (shops.Count > 0) { shops.Clear(); Plugin.L.LogInfo("[SHOP] nouvelle partie : points remis à zéro"); } lastSalary = -1f; return; }
        bool playing = gm.IsState(GameStates.InGame) || gm.IsState(GameStates.Meeting);
        float dt = lastSalary < 0f ? 0f : Time.time - lastSalary;
        lastSalary = Time.time;
        foreach (var pc in Object.FindObjectsOfType<Player.PlayerController>())
        {
            var lp = pc.lobbyPlayer;
            if (pc.netIdentity == null || lp == null || lp.playerRole == PlayerRole.None) continue;
            var s = Of(pc.netId);
            if (s.seed < 0) Reroll(s);
            if (playing && !lp.isFired) s.points += dt / 60f * (lp.playerRole == PlayerRole.Manager ? ManagerSalaryPerMinute : SalaryPerMinute);
        }
        if (Time.time >= nextBroadcast) { nextBroadcast = Time.time + 2f; Broadcast(false); }
    }

    static void Reroll(Shop s)
    {
        s.seed = hostRnd.Next(Span);
        s.offers = Roll(s.seed, s.owned);
    }

    // Nouvelles emotes proposées à chaque réunion
    internal static void OnMeetingStarted(GameManager gm)
    {
        foreach (var s in shops.Values) Reroll(s);
        Broadcast(true);
        Plugin.L.LogInfo("[SHOP] réunion : nouvelles emotes proposées");
    }

    static void Broadcast(bool force)
    {
        foreach (var (netId, s) in shops)
        {
            if (!NetworkServer.spawned.TryGetValue(netId, out var id) || id == null) continue;
            var pi = NetSignal.PlayerInteractableOf(id);
            if (pi == null) continue;
            int pts = Mathf.Clamp((int)s.points, 0, Span);
            bool periodic = Time.frameCount % 5 == 0;   // tout renvoyer de temps en temps (joueurs arrivés en cours)
            if (force || periodic || pts != s.sentPoints) { NetSignal.Send(pi, PointsBase - pts); s.sentPoints = pts; }
            if (force || periodic || s.owned != s.sentOwned)
            {
                for (int g = 0; g < OwnedBase.Length; g++) NetSignal.Send(pi, OwnedBase[g] - (float)((s.owned >> (g * GroupBits)) & GroupMask));
                s.sentOwned = s.owned;
            }
            if (force || periodic || s.seed != s.sentSeed) { NetSignal.Send(pi, SeedBase - s.seed); s.sentSeed = s.seed; }
        }
    }

    // Tâche terminée (commande reçue par l'hôte) : prime
    [HarmonyPatch(typeof(Player.Tasks.TaskController), nameof(Player.Tasks.TaskController.InvokeUserCode_CmdCompleteTask__NetworkIdentity__NetworkConnectionToClient))]
    [HarmonyPostfix]
    static void AfterCompleteTask(NetworkConnectionToClient senderConnection)
    {
        var id = senderConnection?.identity;
        var lp = id?.GetComponent<Player.PlayerController>()?.lobbyPlayer;
        if (id == null || lp == null) return;
        bool oneTask = lp.playerRole == PlayerRole.Manager || lp.playerRole == PlayerRole.Janitor || lp.subRole == SubRole.Assistant;
        int bonus = oneTask ? OneTaskRoleBonus : TaskBonus;
        Of(id.netId).points += bonus;
        Plugin.L.LogInfo($"[SHOP] tâche terminée par {lp.username} : +{bonus} points");
    }

    // Debug (hôte) : points pour tester la boutique
    internal static string DebugAddPoints(int n)
    {
        var me = NetworkClient.localPlayer;
        if (!NetworkServer.active || me == null) return "Réservé à l'hôte, en partie";
        Of(me.netId).points += n;
        return $"+{n} points";
    }

    static void Buy(ComputerController pc, int slot)
    {
        if (!NetworkServer.active) return;   // seul l'hôte valide ; les autres attendent sa diffusion
        var player = UserOf(pc);
        if (player == null) return;
        var s = Of(player.netId);
        if (slot >= s.offers.Length) return;
        var e = Dance.Emotes[s.offers[slot]];
        ulong bit = 1UL << s.offers[slot];
        if ((s.owned & bit) != 0) return;
        if (s.points < PriceOf(e)) { Plugin.L.LogInfo($"[SHOP] {player.name} : pas assez de points pour {e.id}"); return; }
        s.points -= PriceOf(e);
        s.owned |= bit;
        Broadcast(true);
        Plugin.L.LogInfo($"[SHOP] {player.name} achète {e.id} ({PriceOf(e)} points, reste {(int)s.points})");
    }

    // ===================== Icône sur le bureau (tous les PC, chez tous les joueurs) =====================
    const string IconLabel = "Emotes", WindowName = "DaleMod_EmoteShop";
    static readonly HashSet<IntPtr> iconTried = new();
    static Sprite icon;
    static float nextTick;

    internal static void Tick()
    {
        if (Time.unscaledTime >= nextTick)
        {
            nextTick = Time.unscaledTime + 0.5f;
            EnsureIcons();
            // Retour au lobby : les points de la partie sont perdus (chez l'hôte : ServerTick)
            if (!NetworkServer.active && shops.Count > 0 && GameManager.instance != null && GameManager.instance.IsState(GameStates.WaitingForPlayerConnections)) shops.Clear();
        }
        Frame();
    }

    static void EnsureIcons()
    {
        foreach (var pc in Object.FindObjectsOfType<ComputerController>())
        {
            var fs = pc.GetComponentInChildren<FileSystemManager>(true);
            if (fs?.root == null || !iconTried.Add(fs.Pointer)) continue;
            var all = new List<FsObject>();
            PcMod.Walk(fs.root, all);
            FsObject template = null;
            bool present = false;
            foreach (var o in all)
            {
                if (o.label == IconLabel) { present = true; break; }
                if (!PcMod.Contains(o, "notepad") && !PcMod.Contains(o, "meow")) continue;
                if (template == null || PcMod.Safe(() => o.directory?.name).IndexOf("desk", StringComparison.OrdinalIgnoreCase) >= 0) template = o;
            }
            if (present || template?.directory?.contents == null) continue;
            try
            {
                if (icon == null) icon = KeepAlive.Pin(ModAssets.LoadSprite("zoomer.png"));
                var dir = template.directory;
                // Même fichier que le modèle (le clic est de toute façon intercepté : OnIconClick), label à nous
                var copy = new File(template.GetFileName(), IconLabel) { label = IconLabel, icon = icon ?? template.icon, directory = dir };
                dir.contents.Add(copy);
                fs.onFsObjectChanged?.Invoke();
                foreach (var d in Object.FindObjectsOfType<Computer.Desktop.Desktop>())
                    if (d.fileSystemManager != null && d.fileSystemManager.Pointer == fs.Pointer) d.UpdateDesktop();
            }
            catch (Exception e) { Plugin.L.LogError("[SHOP] icône : " + e); }
        }
    }

    // Clic sur notre icône (rejoué chez tous) : notre fenêtre au lieu de l'app du modèle
    [HarmonyPatch(typeof(DesktopIcon), nameof(DesktopIcon.OnCursorClick))]
    [HarmonyPrefix]
    static bool OnIconClick(DesktopIcon __instance)
    {
        if (__instance.fsObject?.label != IconLabel) return true;
        var pc = __instance.GetComponentInParent<ComputerController>(true);
        if (pc != null) Open(pc);
        return false;
    }

    // Joueur assis à ce PC (celui qui clique)
    static NetworkIdentity UserOf(ComputerController pc)
    {
        var user = pc?.user;
        if (user == null) return null;
        foreach (var p in Object.FindObjectsOfType<Player.PlayerController>())
            if (p.lobbyPlayer != null && p.lobbyPlayer.Pointer == user.Pointer) return p.netIdentity;
        return null;
    }

    // ===================== Fenêtre =====================
    sealed class View
    {
        public ComputerController pc; public GameObject go; public Window.ApplicationWindow win; public int tries;
        public Transform root; public TMPro.TextMeshProUGUI header; public Image[] rows; public TMPro.TextMeshProUGUI[] names, prices;
        public float[] lastClick = new float[Offers];
    }
    static readonly List<View> views = new();

    static void Open(ComputerController pc)
    {
        var wm = PopupSpam.FindWindowManager(pc);
        if (wm == null) { Plugin.L.LogWarning("[SHOP] gestionnaire de fenêtres introuvable"); return; }
        for (int i = 0; i < wm.windowParent.childCount; i++)   // déjà ouverte : au premier plan
        {
            var c = wm.windowParent.GetChild(i);
            if (c.name == WindowName) { c.SetAsLastSibling(); return; }
        }
        var template = PopupSpam.FindTemplate(pc);
        if (template == null) { Plugin.L.LogWarning("[SHOP] bloc-notes introuvable"); return; }
        var go = Object.Instantiate(template.gameObject, wm.windowParent);
        go.name = WindowName;
        go.transform.SetAsLastSibling();
        var exe = go.GetComponent<Executable>();
        if (exe != null) exe.fileName = WindowName;
        views.Add(new View { pc = pc, go = go });
    }

    static void Frame()
    {
        for (int i = views.Count - 1; i >= 0; i--)
        {
            var v = views[i];
            if (v.pc == null || v.go == null) { views.RemoveAt(i); continue; }
            if (v.header == null)
            {
                v.win ??= v.go.GetComponentInChildren<Window.ApplicationWindow>(true) ?? v.go.GetComponent<Executable>()?.applicationWindow;
                if (v.win?.content == null || ++v.tries < 3) { if (v.tries > 120) views.RemoveAt(i); continue; }   // laisse le jeu initialiser le bloc-notes
                Build(v);
            }
            Refresh(v);
        }
    }

    static TMPro.TextMeshProUGUI Text(Transform parent, string name, TMPro.TMP_FontAsset font, Vector2 min, Vector2 max, TMPro.TextAlignmentOptions align, float maxSize)
    {
        var t = new GameObject(name);
        t.transform.SetParent(parent, false);
        var rt = t.AddComponent<RectTransform>();
        rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = new Vector2(8, 2); rt.offsetMax = new Vector2(-8, -2);
        var tmp = t.AddComponent<TMPro.TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.enableAutoSizing = true; tmp.fontSizeMin = 8; tmp.fontSizeMax = maxSize;
        tmp.alignment = align;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        tmp.richText = true;
        return tmp;
    }

    static void Build(View v)
    {
        var win = v.win;
        var title = CustomTaskPatches.Text("Boutique d'emotes", "Emote shop");
        win.windowTitle = title;
        if (win.title != null) win.title.text = title;
        if (win.topMenu != null) win.topMenu.SetActive(false);
        var content = win.content;
        for (int c = 0; c < content.childCount; c++) content.GetChild(c).gameObject.SetActive(false);
        var font = win.title != null ? win.title.font : null;

        var root = new GameObject("DaleMod_ShopRoot");
        root.transform.SetParent(content, false);
        var rrt = root.AddComponent<RectTransform>();
        rrt.anchorMin = Vector2.zero; rrt.anchorMax = Vector2.one; rrt.offsetMin = Vector2.zero; rrt.offsetMax = Vector2.zero;
        root.AddComponent<Image>().color = new Color(0.11f, 0.11f, 0.15f);
        v.root = root.transform;

        v.header = Text(root.transform, "Header", font, new Vector2(0f, 0.86f), new Vector2(1f, 1f), TMPro.TextAlignmentOptions.Center, 30);
        v.rows = new Image[Offers]; v.names = new TMPro.TextMeshProUGUI[Offers]; v.prices = new TMPro.TextMeshProUGUI[Offers];
        for (int i = 0; i < Offers; i++)
        {
            int slot = i;
            float top = 0.85f - i * 0.14f;
            var b = new GameObject("DaleMod_ShopRow" + i);
            b.transform.SetParent(root.transform, false);
            var brt = b.AddComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.03f, top - 0.125f); brt.anchorMax = new Vector2(0.97f, top);
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            v.rows[i] = b.AddComponent<Image>();
            var cb = b.AddComponent<CursorButton>();
            if (cb.OnClick == null) cb.OnClick = new UnityEngine.Events.UnityEvent();
            var view = v;
            cb.OnClick.AddListener((UnityEngine.Events.UnityAction)(() =>
            {
                // Un clic peut arriver deux fois de suite : un seul achat
                if (Time.unscaledTime - view.lastClick[slot] < 0.4f) return;
                view.lastClick[slot] = Time.unscaledTime;
                Buy(view.pc, slot);
            }));
            v.names[i] = Text(b.transform, "Name", font, new Vector2(0f, 0f), new Vector2(0.62f, 1f), TMPro.TextAlignmentOptions.Left, 26);
            v.prices[i] = Text(b.transform, "Price", font, new Vector2(0.6f, 0f), new Vector2(1f, 1f), TMPro.TextAlignmentOptions.Right, 24);
        }
        Plugin.L.LogInfo($"[SHOP] boutique ouverte sur le PC de {v.pc.user?.username ?? "?"}");
    }

    static void Refresh(View v)
    {
        // Le bloc-notes peut réactiver sa page blanche après coup (fin de son initialisation) : on la remasque, notre fond devant
        var content = v.root.parent;
        if (v.win != null && v.win.topMenu != null && v.win.topMenu.activeSelf) v.win.topMenu.SetActive(false);
        for (int c = 0; c < content.childCount; c++)
        {
            var child = content.GetChild(c);
            if (child != v.root && child.gameObject.activeSelf) child.gameObject.SetActive(false);
        }
        if (v.root.GetSiblingIndex() != content.childCount - 1) v.root.SetAsLastSibling();
        var player = UserOf(v.pc);
        var s = player != null && shops.TryGetValue(player.netId, out var sh) ? sh : null;
        int pts = s == null ? 0 : (int)s.points;
        v.header.text = CustomTaskPatches.Text(
            $"<b>{pts} points</b>\n<size=60%>Salaire + primes des tâches · nouvelles emotes à chaque réunion</size>",
            $"<b>{pts} points</b>\n<size=60%>Salary + task bonuses · new emotes at every meeting</size>");
        for (int i = 0; i < Offers; i++)
        {
            bool has = s != null && i < s.offers.Length;
            v.rows[i].gameObject.SetActive(has);
            if (!has) continue;
            var e = Dance.Emotes[s.offers[i]];
            int rar = Mathf.Max(0, RarityOf(e));
            bool owned = (s.owned & (1UL << s.offers[i])) != 0, afford = pts >= PriceOf(e);
            var col = RarityRgb[rar];
            v.rows[i].color = owned ? new Color(0.18f, 0.35f, 0.2f) : Color.Lerp(new Color(0.16f, 0.16f, 0.2f), col, afford ? 0.35f : 0.15f);
            v.names[i].text = $"{e.title}\n<size=60%><color={RarityColor[rar]}>{CustomTaskPatches.Text(RarityFr[rar], RarityEn[rar])}</color></size>";
            v.prices[i].text = owned ? CustomTaskPatches.Text("<color=#7dff8a>Achetée</color>", "<color=#7dff8a>Owned</color>")
                : afford ? CustomTaskPatches.Text($"Acheter · {PriceOf(e)} pts", $"Buy · {PriceOf(e)} pts")
                : $"<color=#888888>{PriceOf(e)} pts</color>";
        }
    }
}
