// MHSelfTest: throwaway in-game test for Multiple Houses. Loads a save slot by itself (solo, offline), drives the house
// signs through the game's own paths, logs one PASS/FAIL line per check, then quits. Never released.
// Mode "probe": lists houses and signs, opens one sign's screen and logs its buttons, layout and navigation.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MHSelfTest
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(ModdingToolkitPlugin.PluginGuid, MyPluginInfo.TOOLKIT_MIN)]
    public partial class SelfTest : ToolkitMod
    {
        internal static ManualLogSource L;
        private ConfigEntry<int> _slot;
        private ConfigEntry<bool> _quit;
        private ConfigEntry<string> _mode;
        private bool _started, _island, _docks, _menu;
        private int _pass, _fail;
        private string _shots;

        private void Awake()
        {
            L = Log;
            _slot = BindConfig("Test", "SaveSlot", 5, "Save slot to load.");
            _quit = BindConfig("Test", "QuitWhenDone", true, "Quit the game after the checks.");
            _mode = BindConfig("Test", "Mode", "probe", "probe, a (with the mod), b (mod removed), space (the trip to Space, with the mod), shots or off.");
            _shots = System.IO.Path.Combine(Paths.BepInExRootPath, "mhshots");
        }

        protected override void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "MainMenu") { _menu = true; if (!_started) { _started = true; StartCoroutine(Run()); } }
            if (scene.name == "WobblyIsland") _island = true;
            if (scene.name == "WobblyIsland_Docks") _docks = true;
            if (scene.name == "Space") _space = true;
        }

        private IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(3f);
            var signIn = SignIn(); while (signIn.MoveNext()) yield return signIn.Current;
            float t0 = Time.realtimeSinceStartup;
            while (SaveGameManager.Instance == null || SaveGameManager.Instance.GetSaveInfoData() == null)
            {
                if (Time.realtimeSinceStartup - t0 > 60f) { Check("save info loads", false); Finish(); yield break; }
                yield return null;
            }
            if (_mode.Value == "off")
            {
                // A game version the mod doesn't support: its patches must be out, decided at startup.
                var patches = HarmonyLib.AccessTools.TypeByName("MultipleHouses.Patches");
                Check("the mod is loaded", patches != null);
                bool active = patches != null && (bool)HarmonyLib.AccessTools.Property(patches, "Active").GetValue(null, null);
                Check("the mod switched itself off on this game version", patches != null && !active);
                var h = HarmonyLib.Harmony.GetAllPatchedMethods().Where(m => HarmonyLib.Harmony.GetPatchInfo(m)?.Owners.Contains("cwan.multiplehouses") == true).Select(m => m.DeclaringType?.Name + "." + m.Name).ToList();
                Check("none of its patches are left in", h.Count == 0, string.Join(", ", h));
                Finish();
                yield break;
            }
            L.LogInfo($"[mhtest] mode {_mode.Value}, loading save slot {_slot.Value}");
            Ed.Play(_slot.Value);
            t0 = Time.realtimeSinceStartup;
            while (!(_island && _docks))
            {
                if (Time.realtimeSinceStartup - t0 > 180f) { Check("island loads", false); Finish(); yield break; }
                AnswerTutorial();
                yield return null;
            }
            L.LogInfo("[mhtest] island loaded, waiting for chunks and the player");
            yield return new WaitForSecondsRealtime(20f);
            if (_mode.Value == "a") yield return Steps(RunA(), "run A");
            else if (_mode.Value == "b") yield return Steps(RunB(), "run B");
            else if (_mode.Value == "space") yield return Steps(RunSpace(), "run S");
            else if (_mode.Value == "shots") yield return Steps(Shots(), "shots");
            else yield return Steps(Probe(), "probe");
            Finish();
        }

        // Runs a step sequence, turning an exception into a failed check instead of a stopped test. Nested step
        // sequences (a yielded IEnumerator) run here too, so their exceptions are caught the same way.
        internal IEnumerator Steps(IEnumerator root, string what)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var top = stack.Peek();
                bool more;
                try { more = top.MoveNext(); } catch (Exception e) { Check(what + " ran without exceptions", false, e.ToString()); yield break; }
                if (!more) { stack.Pop(); continue; }
                if (top.Current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return top.Current;
            }
        }

        // ---- Game Pass: the sign-in and the tutorial question ----

        // Game Pass starts at "Press any key" and the Xbox sign-in; the save list comes after it. The lines are the test kit's
        // ("sign-in: waiting at the title screen", "sign-in: done"): the runner's sign-in watcher reads them to click through.
        private IEnumerator SignIn()
        {
            if (GameInfo.Flavour != BuildFlavour.GamePass) yield break;
            float t0 = Time.realtimeSinceStartup, lastNote = -100f;
            string state = null;
            while (Time.realtimeSinceStartup - t0 < 600f)
            {
                string now;
                try { now = Prompts.SignInShowing() ? "waiting at the title screen (Game Pass: press a key, then the Xbox window's Let's go)" : Prompts.LoadingSaveData() ? "loading the save data" : null; }
                catch (Exception e) { now = "the sign-in state can't be read: " + e.Message; }
                if (now == null) break;
                if (now != state || Time.realtimeSinceStartup - lastNote > 30f) { L.LogInfo($"sign-in: {now} ({Time.realtimeSinceStartup - t0:F0} s)"); state = now; lastNote = Time.realtimeSinceStartup; }
                yield return new WaitForSecondsRealtime(0.5f);
            }
            L.LogInfo(state == null ? "sign-in: done (already signed in)" : $"sign-in: done ({Time.realtimeSinceStartup - t0:F0} s)");
        }

        private bool _answeredTutorial;
        private float _tutorialSeen = -1f;

        // A slot that hasn't done the tutorial asks "do you want the tutorial?" when it's played: No, as a player who skips it.
        private void AnswerTutorial()
        {
            if (_answeredTutorial) return;
            try
            {
                if (!Prompts.GenericShowing()) { _tutorialSeen = -1f; return; }
                string text = Prompts.GenericText();
                if (Prompts.GenericButtons() != 2 || text.IndexOf("tutorial", StringComparison.OrdinalIgnoreCase) < 0) return;
                // The game's prompt buttons ignore clicks for a moment after they appear.
                if (_tutorialSeen < 0f) { _tutorialSeen = Time.realtimeSinceStartup; return; }
                if (Time.realtimeSinceStartup - _tutorialSeen < 0.5f) return;
                _answeredTutorial = true;
                bool clicked = Prompts.ClickGeneric(1);
                L.LogInfo($"[mhtest] the slot asks for the tutorial ('{text}'): answered No{(clicked ? "" : " (the click failed)")}");
            }
            catch (Exception e) { _answeredTutorial = true; L.LogWarning("[mhtest] reading the game's prompt failed: " + e.Message); }
        }

        // ---- game helpers ----

        internal static PlayerController PC() =>
            Ed.Items(UnitySingleton<GameInstance>.Instance.GetPlayerControllers()).FirstOrDefault(p => p && p.IsLocal());

        internal static List<Guid> Owned(PlayerController pc) =>
            Ed.Guids(pc.GetPlayerPersistentData()?.HousesData.GetHouses(SceneManager.GetActiveScene()));

        internal static int Money(PlayerController pc) => pc.GetPlayerControllerEmployment().GetLocalMoney();

        internal static List<BuyableHouse> Houses() => Ed.Items(UnitySingleton<BuyableHouseManager>.Instance.houses).Where(h => h).ToList();

        internal static List<PlayerCharacterSpawnPoint> Spawns(BuyableHouse h) => h.spawnPoints == null ? new List<PlayerCharacterSpawnPoint>() : h.spawnPoints.ToList();

        internal static Vector3 Pos(PlayerController pc) => pc.GetPlayerCharacter() ? pc.GetPlayerCharacter().GetPlayerPosition() : Vector3.zero;

        internal static string V(Vector3 v) => $"({v.x:F0}, {v.y:F0}, {v.z:F0})";

        internal static string Path(Transform t, Transform root = null)
        {
            var parts = new List<string>();
            for (; t && t != root; t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        private static bool StandardScreen(BuyHouseSign s) => s.overrideUIPrefab == null || !s.overrideUIPrefab.RuntimeKeyIsValid();

        // Moves the player next to a sign and waits until the sign knows its house (a physics trigger links them).
        private IEnumerator GoToSign(PlayerController pc, BuyHouseSign sign)
        {
            if (!sign) yield break;
            // The floor in front of the sign: from just above first (indoors, as in Space's hotel), else from high up.
            var p = sign.transform.position + sign.transform.forward * 2f;
            if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
            else if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out hit, 60f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
            pc.GetPlayerCharacter().SetPlayerPositionAndRotation(p + Vector3.up * 1f, Quaternion.LookRotation(-sign.transform.forward), true);
            L.LogInfo($"[mhtest] player moved to {V(p)} by sign '{Path(sign.transform)}'");
            float t0 = Time.realtimeSinceStartup;
            while (!sign.GetBuyableHouse() && Time.realtimeSinceStartup - t0 < 30f) yield return new WaitForSecondsRealtime(0.5f);
            L.LogInfo($"[mhtest] sign's house after {Time.realtimeSinceStartup - t0:F1} s: {(sign.GetBuyableHouse() ? sign.GetBuyableHouse().name : "none")}");
        }

        internal static UIPlayerBasedHouseBuyHouse OpenScreen() =>
            UnityEngine.Object.FindObjectsOfType<UIPlayerBasedHouseBuyHouse>().FirstOrDefault(u => u && u.gameObject.activeInHierarchy && u.houseSign);

        // Opens the sign's screen through the game's own path: enter the sign's interact action, which creates the screen and calls Show.
        private IEnumerator Enter(PlayerController pc, BuyHouseSign sign)
        {
            sign.GetComponent<ActionEnterExitInteract>().RequestEnter(pc);
            float t0 = Time.realtimeSinceStartup;
            while (!OpenScreen() && Time.realtimeSinceStartup - t0 < 10f) yield return new WaitForSecondsRealtime(0.25f);
            yield return new WaitForSecondsRealtime(1f);
        }

        // ---- probe ----

        private IEnumerator Probe()
        {
            var pc = PC();
            Check("local player found", pc);
            if (!pc) yield break;
            var owned = Owned(pc);
            L.LogInfo($"[mhtest] game {Application.version}, money {Money(pc)}, owned here: {owned.Count} [{string.Join(", ", owned)}], player at {V(Pos(pc))}");
            var houses = Houses();
            L.LogInfo($"[mhtest] {houses.Count} houses in BuyableHouseManager");
            foreach (var h in houses)
            {
                var sp = Spawns(h);
                L.LogInfo($"[mhtest] house '{Path(h.transform)}' guid {h.GetHouseGUID()} at {V(h.transform.position)} price {h.GetHousePrice()} sell {h.GetHouseSellPrice()} sign {(h.houseSign ? "'" + h.houseSign.name + "'" : "none")} spawns {sp.Count} scene {h.gameObject.scene.name} owned {owned.Contains(h.GetHouseGUID().ToGuid())}");
            }
            var signs = UnityEngine.Object.FindObjectsOfType<BuyHouseSign>(true);
            L.LogInfo($"[mhtest] {signs.Length} signs");
            foreach (var s in signs)
                L.LogInfo($"[mhtest] sign '{Path(s.transform)}' at {V(s.transform.position)} house {(s.GetBuyableHouse() ? s.GetBuyableHouse().name : "none")} standard screen {StandardScreen(s)} active {s.gameObject.activeInHierarchy} scene {s.gameObject.scene.name}");

            // An owned house's sign shows Sell; an unowned one shows Buy. Prefer an owned one (where the home button goes).
            var target = signs.Where(s => StandardScreen(s) && s.gameObject.activeInHierarchy)
                .OrderBy(s => s.GetBuyableHouse() && owned.Contains(s.GetBuyableHouse().GetHouseGUID().ToGuid()) ? 0 : 1)
                .ThenBy(s => Vector3.Distance(s.transform.position, Pos(pc))).FirstOrDefault();
            Check("a sign with the standard screen exists", target);
            if (!target) yield break;
            yield return GoToSign(pc, target);
            Check("sign linked to its house after the teleport", target.GetBuyableHouse());
            if (!target.GetBuyableHouse()) yield break;
            yield return Enter(pc, target);
            var ui = OpenScreen();
            Check("sign screen opened through RequestEnter", ui);
            if (!ui) yield break;
            DumpScreen(ui);
            Directory.CreateDirectory(_shots);
            var shot = System.IO.Path.Combine(_shots, "probe-sign.png");
            ScreenCapture.CaptureScreenshot(shot);
            yield return new WaitForSecondsRealtime(1.5f);
            Check("screenshot written", File.Exists(shot), shot);
            target.GetComponent<ActionEnterExitInteract>().RequestExit(pc);
            yield return new WaitForSecondsRealtime(1f);
            Check("screen closed after RequestExit", !OpenScreen());
        }

        internal static void DumpScreen(UIPlayerBasedHouseBuyHouse ui)
        {
            var root = ui.transform;
            L.LogInfo($"[mhtest] screen '{ui.name}' buy {(ui.buyButton ? ui.buyButton.name : "none")} sell {(ui.sellButton ? ui.sellButton.name : "none")} cancel {(ui.cancelButton ? ui.cancelButton.name : "none")}");
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                var rt = t as RectTransform;
                var lg = t.GetComponent<LayoutGroup>();
                var sel = t.GetComponent<Selectable>();
                var csf = t.GetComponent<ContentSizeFitter>();
                var le = t.GetComponent<LayoutElement>();
                var cg = t.GetComponent<CanvasGroup>();
                var tmp = t.GetComponent<TMPro.TMP_Text>();
                var comps = string.Join(",", t.GetComponents<Component>().Where(c => c && !(c is Transform)).Select(c => c.GetType().Name));
                L.LogInfo($"[mhtest] ui {Path(t, root.parent)} active {t.gameObject.activeSelf} [{comps}]"
                    + (rt ? $" pos {rt.anchoredPosition} size {rt.sizeDelta} rect {rt.rect.width:F0}x{rt.rect.height:F0} anchors {rt.anchorMin}-{rt.anchorMax} pivot {rt.pivot}" : "")
                    + (lg ? $" layout {lg.GetType().Name} pad {lg.padding} " + (lg is HorizontalOrVerticalLayoutGroup hv ? $"spacing {hv.spacing} ctrlW {hv.childControlWidth} ctrlH {hv.childControlHeight} expW {hv.childForceExpandWidth}" : "") : "")
                    + (csf ? $" fitter {csf.horizontalFit}/{csf.verticalFit}" : "")
                    + (le ? $" element min {le.minWidth}x{le.minHeight} pref {le.preferredWidth}x{le.preferredHeight} ignore {le.ignoreLayout}" : "")
                    + (cg ? $" canvasgroup interactable {cg.interactable}" : "")
                    + (tmp ? $" text '{tmp.text}' auto {tmp.enableAutoSizing}" : "")
                    + (sel ? $" selectable {sel.GetType().Name} interactable {sel.interactable} nav {sel.navigation.mode}"
                        + (sel.navigation.mode == Navigation.Mode.Explicit ? $" L {N(sel.navigation.selectOnLeft)} R {N(sel.navigation.selectOnRight)} U {N(sel.navigation.selectOnUp)} D {N(sel.navigation.selectOnDown)}" : "") : ""));
            }
            foreach (var s in root.GetComponentsInChildren<Selectable>(false))
                L.LogInfo($"[mhtest] walk from {s.name}: R {N(s.FindSelectableOnRight())} L {N(s.FindSelectableOnLeft())} U {N(s.FindSelectableOnUp())} D {N(s.FindSelectableOnDown())}");
            var es = ui.GetPlayerBasedUI() ? ui.GetPlayerBasedUI().GetComponentInChildren<PlayerEventSystem>(true) : null;
            L.LogInfo($"[mhtest] selected: {(es && es.currentSelectedObject ? es.currentSelectedObject.name : "unknown")}");
        }

        private static string N(Selectable s) => s ? s.name : "-";

        private void Finish()
        {
            L.LogInfo($"[mhtest] RESULT {(_fail == 0 ? "PASS" : "FAIL")}: {_pass} passed, {_fail} failed");
            if (_quit.Value) StartCoroutine(QuitSoon());
        }

        private IEnumerator QuitSoon()
        {
            yield return new WaitForSecondsRealtime(2f);
            Application.Quit();
        }

        internal void Check(string what, bool ok, string detail = "")
        {
            if (ok) _pass++; else _fail++;
            L.Log(ok ? LogLevel.Info : LogLevel.Error, $"[mhtest] {(ok ? "PASS" : "FAIL")} {what}{(string.IsNullOrEmpty(detail) ? "" : ": " + detail)}");
        }
    }
}

namespace MHSelfTest
{
    /// <summary>The game's prompts canvas on the main menu (as the test kit's KitPrompts reads it).</summary>
    internal static class Prompts
    {
        private static UIPromptsCanvas Canvas() => UnitySingleton<UIPromptsCanvas>.GetRawInstance();
        private static UIGenericPrompt Generic() { var c = Canvas(); return c ? c.GetComponentInChildren<UIGenericPrompt>(true) : null; }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        internal static bool SignInShowing() { var c = Canvas(); return c && c.IsShowingSignInPrompt(); }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        internal static bool LoadingSaveData() { var c = Canvas(); return c && c.IsShowingLoadingSaveDataPrompt(); }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        internal static bool GenericShowing() { var c = Canvas(); return c && c.IsShowingGeneric(); }

        internal static string GenericText()
        {
            var g = Generic();
            if (!g) return "";
            var parts = new List<string>();
            foreach (var t in g.GetComponentsInChildren<TMPro.TMP_Text>(false))
                if (t && !string.IsNullOrEmpty(t.text)) parts.Add(t.text.Trim());
            return string.Join(" | ", parts);
        }

        internal static int GenericButtons() { var g = Generic(); return g ? g.GetComponentsInChildren<Button>(false).Length : 0; }

        internal static bool ClickGeneric(int i)
        {
            var g = Generic();
            if (!g) return false;
            var bs = g.GetComponentsInChildren<Button>(false);
            if (i < 0 || i >= bs.Length) return false;
            bs[i].onClick.Invoke();
            return true;
        }
    }
}
