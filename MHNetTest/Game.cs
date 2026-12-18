// The test's reach into the mod (by name) and into the game (houses, signs, the sign screen, prompts).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ModdingToolkit;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MHNetTest
{
    public partial class NetTest
    {
        // ================================================================== Multiple Houses, by name

        private static BepInEx.PluginInfo ModInfo => BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(ModGuid, out var p) ? p : null;
        private static bool ModLoaded => ModInfo != null;
        private static Version ModVersion => ModInfo?.Metadata.Version ?? new Version(0, 0);
        private static Type MhType(string name) => ModInfo?.Instance?.GetType().Assembly.GetType("MultipleHouses." + name);

        private static bool ModPatchesOn()
        {
            var p = AccessTools.Property(MhType("Patches"), "Active");
            return p != null && (bool)p.GetValue(null, null);
        }

        /// <summary>The mod is installed and its patches are in (so it plays by the world's limit where the host has it too).</summary>
        private static bool ModHere() { try { return ModLoaded && ModPatchesOn(); } catch { return false; } }

        private static WorldSetting<int> HouseLimit() => AccessTools.Field(MhType("Plugin"), "HouseLimit")?.GetValue(null) as WorldSetting<int>;
        private static WorldConfigFile MhWorld() => AccessTools.Field(MhType("Plugin"), "World")?.GetValue(null) as WorldConfigFile;
        private static bool LimitActive() => AccessTools.Property(MhType("Limit"), "Active")?.GetValue(null, null) as bool? ?? false;
        private static int AreaLimit() => AccessTools.Property(MhType("Limit"), "AreaLimit")?.GetValue(null, null) as int? ?? -1;
        private static int MaxCountBeforeAdd(PlayerController pc) =>
            AccessTools.Method(MhType("Limit"), "MaxCountBeforeAdd")?.Invoke(null, new object[] { pc.GetPlayerControllerUnlocker() }) as int? ?? -1;

        // ================================================================== houses and signs

        private static List<BuyableHouse> Houses()
        {
            var m = UnitySingleton<BuyableHouseManager>.Instance;
            return m && m.houses != null ? m.houses.Where(h => h).ToList() : new List<BuyableHouse>();
        }

        private static BuyableHouse HouseNamed(string name) => Houses().FirstOrDefault(h => h.name == name);

        private static BuyHouseSign SignOf(BuyableHouse h) =>
            !h ? null : h.houseSign ? h.houseSign : UnityEngine.Object.FindObjectsOfType<BuyHouseSign>().FirstOrDefault(s => s && s.GetBuyableHouse() == h);

        private static bool StandardScreen(BuyHouseSign s) => s.overrideUIPrefab == null || !s.overrideUIPrefab.RuntimeKeyIsValid();

        /// <summary>The island's houses the owner's own test picks from first (the ones MHSelfTest uses), then every other by name.</summary>
        private static readonly string[] Candidates = { "House_1", "BigHouseRed", "Bungalow", "BigHouse", "BigHouseBlue", "BigHouseYellow", "House_3 (1)" };

        private static string NamesOf(IEnumerable<Guid> gs)
        {
            var houses = Houses();
            return string.Join(",", gs.Select(g => houses.FirstOrDefault(h => h.GetHouseGUID() == g)?.name ?? g.ToString().Substring(0, 8)));
        }

        /// <summary>A player's house list in the active scene, as this machine holds it (for a remote player on the host: the host's copy).</summary>
        private static List<Guid> Owned(PlayerController pc)
        {
            var l = pc ? pc.GetPlayerPersistentData()?.HousesData?.GetHouses(SceneManager.GetActiveScene()) : null;
            return l == null ? new List<Guid>() : l.ToList();
        }

        private static int Money(PlayerController pc) => pc ? pc.GetPlayerControllerEmployment().GetLocalMoney() : -1;

        /// <summary>The scene's house list for the other area ("WobblyIsland" or "Space"), as held on this machine.</summary>
        private static List<Guid> OwnedIn(PlayerController pc, string scene)
        {
            var w = pc ? pc.GetPlayerPersistentData()?.HousesData?.worldHouses : null;
            var e = w?.Find(x => x.GetSceneName() == scene);
            return e?.GetHousesGUID()?.ToList() ?? new List<Guid>();
        }

        private static List<PlayerController> OwnersOf(BuyableHouse h) => h && h.owners != null ? h.owners.Where(o => o).ToList() : new List<PlayerController>();

        private static Vector3 Pos(PlayerController pc) => CharacterPosition(pc);

        private static string V(Vector3 v) => $"({v.x:F0}, {v.y:F0}, {v.z:F0})";

        // ================================================================== watchers

        internal sealed class PromptRec { public string Title, Text; public int Buttons; public PlayerController Pc; public UIPlayerBasedPromptBasicPrompt Inst; }

        /// <summary>Whether the recorded prompt is this player's (the element's player, or the player's own basic prompt).</summary>
        private static bool Of(PromptRec r, PlayerController pc) => r.Pc == pc || (r.Inst && BasicPrompt(pc) == r.Inst);
        private static readonly List<PromptRec> Prompts = new List<PromptRec>();
        private static readonly List<PlayerController> BuysSent = new List<PlayerController>();

        private void PatchWatchers()
        {
            if (_harmony != null) return;
            _harmony = new Harmony("cwan.multiplehouses.nettest");
            var show = AccessTools.Method(typeof(UIPlayerBasedPromptBasicPrompt), "ShowPrompt", new[] { typeof(string), typeof(string), typeof(PromptButtonAction[]) });
            var buy = AccessTools.Method(typeof(BuyHouseSign), nameof(BuyHouseSign.Buy));
            _harmony.Patch(show, postfix: new HarmonyMethod(typeof(NetTest), nameof(PromptPostfix)));
            _harmony.Patch(buy, prefix: new HarmonyMethod(typeof(NetTest), nameof(BuyPrefix)));
        }

        private static void PromptPostfix(UIPlayerBasedPromptBasicPrompt __instance, string title, string description, PromptButtonAction[] actions)
        {
            var pc = __instance ? __instance.GetPlayerController() : null;
            Prompts.Add(new PromptRec { Title = title ?? "", Text = description ?? "", Buttons = actions?.Length ?? 0, Pc = pc, Inst = __instance });
            Info($"MH-00: prompt #{Prompts.Count} for {(pc ? "player " + (pc.GetLocalPlayerid() + 1) : "?")}: '{title}' / '{(description ?? "").Replace("\n", " ")}' ({actions?.Length ?? 0} buttons)");
        }

        /// <summary>Counts the buys that go out to the host as RPC_SERVER_PLAYER_BUY (the sign isn't the server's).</summary>
        private static void BuyPrefix(BuyHouseSign __instance, PlayerController playerController)
        {
            if (__instance.networkObject != null && !__instance.networkObject.IsServer()) BuysSent.Add(playerController);
        }

        // ================================================================== the sign screen, on the buyer's machine

        private static UIPlayerBasedHouseBuyHouse ScreenOf(PlayerController pc) =>
            UnityEngine.Object.FindObjectsOfType<UIPlayerBasedHouseBuyHouse>().FirstOrDefault(u => u && u.gameObject.activeInHierarchy && u.houseSign && u.GetPlayerController() == pc);

        /// <summary>The mod's home switch or button on a sign screen: the toolkit's copy of Sell on 1.0.2, hand-made on 1.0.1; found by its label.</summary>
        private static Button HomeControl(UIPlayerBasedHouseBuyHouse ui)
        {
            if (!ui) return null;
            foreach (var b in ui.GetComponentsInChildren<Button>(false))
            {
                var t = b.GetComponentInChildren<TMP_Text>(true)?.text ?? "";
                if (t.StartsWith("Make this my home", StringComparison.Ordinal) || t == "This is your home") return b;
            }
            return null;
        }

        private static string LabelOf(Button b) => b ? b.GetComponentInChildren<TMP_Text>(true)?.text ?? "" : "";

        private static IEnumerator CloseScreen(PlayerController pc)
        {
            var ui = ScreenOf(pc);
            if (!ui) yield break;
            ui.houseSign.GetComponent<ActionEnterExitInteract>().RequestExit(pc);
            yield return Until(() => !ScreenOf(pc), 6f);
        }

        /// <summary>
        /// Waits for the house's sign (found by the house's name) and its link to the house, then enters it as the player does
        /// (the host has stood the character at the sign). A few tries: the game refuses an enter while the player is still busy
        /// from a teleport, and Space rebuilds a sign once a player is near it. <paramref name="result"/> is ok with the screen up.
        /// </summary>
        private static IEnumerator EnterSign(PlayerController pc, string house, Outcome result)
        {
            result.Ok = false;
            yield return SkipDialogs();
            yield return CloseScreen(pc);
            for (int attempt = 1; attempt <= 5 && !ScreenOf(pc); attempt++)
            {
                BuyHouseSign sign = null;
                yield return Until(() => { var h = HouseNamed(house); sign = SignOf(h); return sign && sign.GetBuyableHouse(); }, 40f);
                if (!sign) { Info($"MH-00: no sign for '{house}' (attempt {attempt})"); continue; }
                sign.GetComponent<ActionEnterExitInteract>().RequestEnter(pc);
                yield return Until(() => ScreenOf(pc), 10f);
                if (!ScreenOf(pc)) { Info($"MH-00: the sign of '{house}' didn't open (attempt {attempt})"); yield return Wait(2f); }
            }
            yield return Wait(1f);   // the mod adds its switch in Show's postfix; the screen settles
            result.Ok = ScreenOf(pc);
        }

        /// <summary>Feed lines the toolkit shows a player (ModNotify's view under that player's canvas); empty on a toolkit without it.</summary>
        private static List<string> FeedLines(PlayerController pc)
        {
            try
            {
                var ext = pc ? pc.GetPlayerBasedUI()?.GetUIGameplayCanvas()?.GetExternalCanvas() : null;
                var view = ext ? ext.transform.Find($"ModNotify P{pc.GetLocalPlayerid() + 1} (ModdingToolkit)") : null;
                if (!view) return new List<string>();
                var lines = new List<string>();
                foreach (Transform t in view)
                {
                    if (!t.name.StartsWith("Feed ", StringComparison.Ordinal) || !t.gameObject.activeSelf) continue;
                    var tx = t.GetComponent<TMP_Text>();
                    if (tx && tx.color.a > 0.01f && !string.IsNullOrEmpty(tx.text)) lines.Add(tx.text);
                }
                return lines;
            }
            catch { return new List<string>(); }
        }

        private static string Join(IEnumerable<string> s) => string.Join("; ", s);

        // ================================================================== host side: placing the client at a sign

        private static Vector3 StandAt(BuyHouseSign sign)
        {
            var p = sign.transform.position + sign.transform.forward * 2f;
            if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
            else if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out hit, 60f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
            return p;
        }

        /// <summary>
        /// Host: stands the host's own character near the house (the sign's chunk must be loaded on the host, which decides every
        /// enter and buy) and the client's player at its sign. <paramref name="result"/> is ok when the client is there.
        /// </summary>
        private IEnumerator ToSign(int player, string house, Outcome result)
        {
            result.Ok = false;
            var h = HouseNamed(house);
            if (!h) { Info($"MH-00: no house '{house}' on the host"); yield break; }
            var hostPc = LocalPc(0);
            var hostChar = hostPc ? hostPc.GetPlayerCharacter() : null;
            var sign = SignOf(h);
            if (!sign)
            {
                var p = h.transform.position;
                if (Physics.Raycast(p + Vector3.up * 80f, Vector3.down, out var hit, 160f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
                if (hostChar) hostChar.SetPlayerPositionAndRotation(p + Vector3.up, Quaternion.identity, true);
                yield return Until(() => (sign = SignOf(h)) != null, 30f);
            }
            if (!sign) { Info($"MH-00: no sign for '{house}' on the host"); yield break; }
            yield return Until(() => sign && sign.GetBuyableHouse(), 30f);
            var stand = StandAt(sign);
            // The host's character beside the client's keeps the sign's chunk loaded here.
            if (hostChar) hostChar.SetPlayerPositionAndRotation(stand + sign.transform.right * 2.5f + Vector3.up, Quaternion.LookRotation(-sign.transform.forward), true);
            var o = new Outcome();
            var remote = Remote(player);
            if (remote == null) { Info("MH-00: no client player " + player); yield break; }
            yield return MoveRemotePlayer(remote, stand + Vector3.up, Quaternion.LookRotation(-sign.transform.forward), o, 3f, 40f);
            result.Ok = o.Ok;
        }

        /// <summary>Host: the client's n-th local player (null when there's none).</summary>
        private static ModPlayer Remote(int player)
        {
            if (ClientPlayers.Count > player && ClientPlayers[player] != null) return ClientPlayers[player];
            return player == 0 ? RemotePlayer : null;
        }

        private static PlayerController RemotePc(int player) => Remote(player)?.GameController as PlayerController;

        /// <summary>Host: picks <paramref name="n"/> houses with the standard sign screen, the owner's candidates first.</summary>
        private IEnumerator PickHouses(int n, List<string> into, bool standardOnly = true)
        {
            into.Clear();
            var order = Candidates.Concat(Houses().Select(h => h.name).Where(x => !Candidates.Contains(x)).OrderBy(x => x, StringComparer.Ordinal)).Distinct().ToList();
            var hostPc = LocalPc(0);
            foreach (var name in order)
            {
                if (into.Count >= n) yield break;
                var h = HouseNamed(name);
                if (!h) continue;
                var sign = SignOf(h);
                if (!sign)
                {
                    var p = h.transform.position;
                    if (Physics.Raycast(p + Vector3.up * 80f, Vector3.down, out var hit, 160f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
                    hostPc.GetPlayerCharacter().SetPlayerPositionAndRotation(p + Vector3.up, Quaternion.identity, true);
                    yield return Until(() => (sign = SignOf(h)) != null, 30f);
                }
                Info($"MH-00: candidate '{name}': sign {(sign ? sign.name : "none")}{(sign && !StandardScreen(sign) ? " (own screen, skipped)" : "")}");
                if (sign && (!standardOnly || StandardScreen(sign))) into.Add(name);
            }
        }

        // ================================================================== host side: state of the client's players

        /// <summary>Host: locks every house the player holds (as the host's copy has them), then unlocks <paramref name="owned"/> in order, and sets the money.</summary>
        private IEnumerator Prepare(string id, int player, IList<string> owned, int money = 500000)
        {
            var pc = RemotePc(player);
            if (!pc) { C(id, "host", $"the client's player {player + 1} has a controller", false); yield break; }
            var u = pc.GetPlayerControllerUnlocker();
            var scene = SceneManager.GetActiveScene();
            foreach (var g in Owned(pc)) u.LockHouse(scene, g);
            yield return Wait(0.3f);
            foreach (var n in owned)
            {
                var h = HouseNamed(n);
                if (h) u.UnlockHouse(scene, h.GetHouseGUID());
            }
            var emp = pc.GetPlayerControllerEmployment();
            emp.UpdateMoney(money - emp.GetLocalMoney());
            if (HasPartner) yield return StepFor(player, "sync", $"id={id};owned={string.Join(",", owned)}", 40f);
        }

        /// <summary>Host: frees the host's own character of houses, so "nobody else owns it" means what it says.</summary>
        private IEnumerator ClearHostHouses()
        {
            var pc = LocalPc(0);
            var u = pc ? pc.GetPlayerControllerUnlocker() : null;
            if (!u) yield break;
            var own = Owned(pc);
            if (own.Count == 0) yield break;
            Info($"MH-00: the host's own character owns {own.Count} houses; unlocking them for the test (the runner restores the save)");
            foreach (var g in own) u.LockHouse(SceneManager.GetActiveScene(), g);
            yield return Wait(0.5f);
        }
    }
}
