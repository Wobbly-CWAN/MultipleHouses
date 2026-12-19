// Run A (with Multiple Houses) and Run B (mod removed, on Run A's saves). Every step goes through the game's own sign
// screen: RequestEnter on the sign, then the screen's buttons. Helpers only yield waits, so Steps() catches their exceptions.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using ModdingToolkit;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MHSelfTest
{
    // The game's prompts, seen through a postfix on ShowPrompt (Ed's PromptPatch, one per edition: the actions array differs).
    internal static class PromptWatch
    {
        internal static int Count, Buttons;
        internal static string Title = "", Text = "";
        internal static UIPlayerBasedPromptBasicPrompt Last;

        internal static void Seen(UIPlayerBasedPromptBasicPrompt __instance, string title, string description, int buttons)
        {
            Count++; Title = title ?? ""; Text = description ?? ""; Last = __instance; Buttons = buttons;
            SelfTest.L.LogInfo($"[mhtest] prompt #{Count}: '{Title}' / '{Text.Replace("\n", " ")}' ({Buttons} buttons)");
        }

        // Presses a prompt button the way a click does (its action, then the prompt hides).
        internal static void Press(int i)
        {
            var list = Last ? Ed.PromptButtons(Last) : null;
            if (list == null || i >= list.Count || !list[i]) return;
            var b = list[i].GetComponentInChildren<Button>();
            if (b) b.onClick.Invoke();
        }
    }

    public partial class SelfTest
    {
        private static readonly string[] Candidates = { "House_1", "BigHouseRed", "Bungalow", "BigHouse", "BigHouseBlue", "BigHouseYellow", "House_3 (1)" };
        private readonly List<BuyableHouse> _h = new List<BuyableHouse>();
        private BuyHouseSign _found;
        private UIPlayerBasedHouseBuyHouse _ui;
        private int _saves;
        private float _lastSave = -100f;   // Time.time of the last save's start
        private bool _loaded;

        private static BuyHouseSign SignOf(BuyableHouse h) =>
            !h ? null : h.houseSign ? h.houseSign : UnityEngine.Object.FindObjectsOfType<BuyHouseSign>().FirstOrDefault(s => s.GetBuyableHouse() == h);

        private static BuyableHouse ByGuid(Guid g) => Houses().FirstOrDefault(h => h.GetHouseGUID().ToGuid() == g);

        private static string Names(IEnumerable<Guid> gs) => string.Join(", ", gs.Select(g => ByGuid(g) ? ByGuid(g).name : g.ToString()));

        // Finds a house's sign, moving the player near the house first if its chunk isn't loaded.
        private IEnumerator FindSign(PlayerController pc, BuyableHouse h)
        {
            _found = SignOf(h);
            if (_found) yield break;
            var p = h.transform.position;
            if (Physics.Raycast(p + Vector3.up * 80f, Vector3.down, out var hit, 160f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
            pc.GetPlayerCharacter().SetPlayerPositionAndRotation(p + Vector3.up, Quaternion.identity, true);
            float t0 = Time.realtimeSinceStartup;
            while (!(_found = SignOf(h)) && Time.realtimeSinceStartup - t0 < 30f) yield return new WaitForSecondsRealtime(0.5f);
        }

        private IEnumerator PickHouses(PlayerController pc, int want, Func<BuyableHouse, bool> ok)
        {
            _h.Clear();
            foreach (var name in Candidates)
            {
                if (_h.Count >= want) yield break;
                var h = Houses().FirstOrDefault(x => x.name == name);
                if (!h || !ok(h)) continue;
                var it = FindSign(pc, h);
                while (it.MoveNext()) yield return it.Current;
                if (_found && StandardScreen(_found)) _h.Add(h);
                L.LogInfo($"[mhtest] candidate '{name}': sign {(_found ? _found.name : "none")}{(_found && !StandardScreen(_found) ? " (own screen, skipped)" : "")}");
            }
        }

        private IEnumerator CloseScreen(PlayerController pc)
        {
            var ui = OpenScreen();
            if (!ui) yield break;
            ui.houseSign.GetComponent<ActionEnterExitInteract>().RequestExit(pc);
            float t0 = Time.realtimeSinceStartup;
            while (OpenScreen() && Time.realtimeSinceStartup - t0 < 5f) yield return new WaitForSecondsRealtime(0.25f);
        }

        // Opens a house's sign screen through the game's own path. _ui is the screen, or null.
        private IEnumerator Open(PlayerController pc, BuyableHouse h)
        {
            _ui = null;
            var it = SkipDialogs(); while (it.MoveNext()) yield return it.Current;
            it = CloseScreen(pc); while (it.MoveNext()) yield return it.Current;
            it = FindSign(pc, h); while (it.MoveNext()) yield return it.Current;
            if (!_found) { Check($"sign of '{h.name}' found", false); yield break; }
            // The server refuses an enter while the player is still busy (just left another sign, landing after a
            // teleport), as in the normal game. Try a few times.
            for (int attempt = 1; attempt <= 4 && !_ui; attempt++)
            {
                // Space rebuilds a sign once a player is near it, so look it up again on every try and after the move.
                var live = SignOf(h);
                if (live) _found = live;
                if (!_found) { it = FindSign(pc, h); while (it.MoveNext()) yield return it.Current; if (!_found) break; }
                it = GoToSign(pc, _found); while (it.MoveNext()) yield return it.Current;
                if (SceneManager.GetActiveScene().name != "WobblyIsland")
                {
                    yield return new WaitForSecondsRealtime(3f);
                    live = SignOf(h);
                    L.LogInfo($"[mhtest] '{h.name}' sign after the move: {(live ? live.GetInstanceID().ToString() : "none")} (was {(_found ? _found.GetInstanceID().ToString() : "destroyed")}), network object {(live && live.networkObject != null)}");
                    if (live) _found = live;
                    if (!_found) continue;
                }
                it = Enter(pc, _found); while (it.MoveNext()) yield return it.Current;
                _ui = OpenScreen();
                if (!_ui)
                {
                    L.LogInfo($"[mhtest] '{h.name}' sign didn't open (attempt {attempt}); driver {Driver(_found)}");
                    yield return new WaitForSecondsRealtime(2f);
                }
            }
            if (!_ui) Check($"sign screen of '{h.name}' opens", false);
        }

        // Who the game thinks is using the sign. Its chain (the sign's interact action's vehicle info) can be null.
        private static string Driver(BuyHouseSign sign)
        {
            try { var d = sign.GetDriverController(); return d ? d.name : "none"; }
            catch (Exception e) { return "unknown (" + e.GetType().Name + ")"; }
        }

        // Presses Buy on a house's sign screen and leaves the screen closed.
        // The home toggle's label when Buy was pressed, or null when the screen had none.
        private string _toggleLabel;

        private IEnumerator BuyUI(PlayerController pc, BuyableHouse h, bool tick = false)
        {
            _toggleLabel = null;
            var it = Open(pc, h); while (it.MoveNext()) yield return it.Current;
            if (!_ui) yield break;
            var t = Clone(_ui);
            if (t && tick) t.onClick.Invoke();
            _toggleLabel = t && t.gameObject.activeInHierarchy ? Label(t) : null;
            L.LogInfo($"[mhtest] pressing Buy at '{h.name}' (price {h.GetHousePrice()}), toggle {(_toggleLabel == null ? "none" : "'" + _toggleLabel + "'")}");
            _ui.buyButton.onClick.Invoke();
            yield return new WaitForSecondsRealtime(2f);
            if (PromptWatch.Last && PromptWatch.Last.gameObject.activeInHierarchy) L.LogInfo("[mhtest] a prompt is up");
            it = CloseScreen(pc); while (it.MoveNext()) yield return it.Current;
        }

        private IEnumerator SaveNow()
        {
            // 1.0.0.3 skips any save within 10 s of the last one, even a forced one: wait that out first.
            while (Time.time - _lastSave < 10.5f) yield return new WaitForSecondsRealtime(0.25f);
            int before = _saves;
            SaveGameManager.Instance.ForceSaveNextFrame();
            float t0 = Time.realtimeSinceStartup;
            while (_saves == before && Time.realtimeSinceStartup - t0 < 20f) yield return new WaitForSecondsRealtime(0.25f);
            Check("the game saved", _saves > before);
            yield return new WaitForSecondsRealtime(3f);
        }

        // Main menu, then the same world again (read from disk). _loaded tells whether it came back.
        private IEnumerator Reload()
        {
            _loaded = false;
            _island = _docks = _menu = false;
            WobblyNetworkManager.Instance?.Disconnect();
            UnitySingleton<GameInstance>.Instance.Load(LoadScene.MainMenu);
            float t0 = Time.realtimeSinceStartup;
            while (!_menu) { if (Time.realtimeSinceStartup - t0 > 120f) { Check("main menu loads", false); yield break; } yield return null; }
            yield return new WaitForSecondsRealtime(3f);
            _answeredTutorial = false;
            Ed.Play(_slot.Value);
            t0 = Time.realtimeSinceStartup;
            while (!(_island && _docks)) { if (Time.realtimeSinceStartup - t0 > 180f) { Check("island loads again", false); yield break; } AnswerTutorial(); yield return null; }
            yield return new WaitForSecondsRealtime(20f);
            var it = SkipDialogs(); while (it.MoveNext()) yield return it.Current;
            _loaded = true;
        }

        // The game's mission dialogs ("Press X to continue", e.g. after buying the first house) cover the screen.
        // Pressing continue sets these two; do the same until none is showing.
        private IEnumerator SkipDialogs()
        {
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 30f)
            {
                var open = UnityEngine.Object.FindObjectsOfType<UIPlayerBasedMissionDialog>().Where(d => d && d.gameObject.activeInHierarchy && d.IsShowing()).ToList();
                // The first-house mission's picture pages (vanilla, once a house is owned): last page, then hide, which
                // is what the final press leads to; the mission waits for the screen to stop showing.
                var pages = UnityEngine.Object.FindObjectsOfType<UIMissionCutscenePages>().Where(c => c && c.gameObject.activeInHierarchy && c.IsShowing()).ToList();
                if (open.Count == 0 && pages.Count == 0) yield break;
                foreach (var d in open) { d.bFinishedTyping = true; d.bNextRequested = true; }
                foreach (var c in pages) { c.currentPageIndex = c.pages?.Length ?? 0; c.Hide(); }
                L.LogInfo($"[mhtest] pressed continue on {open.Count} mission dialog(s) and {pages.Count} cutscene(s)");
                yield return new WaitForSecondsRealtime(1f);
            }
        }

        // Where the player started, against the house's spawn points.
        private void CheckSpawn(PlayerController pc, BuyableHouse h, string what)
        {
            var pos = Pos(pc);
            var pts = Spawns(h).Where(s => s).Select(s => s.transform.position).ToList();
            float d = pts.Count == 0 ? float.MaxValue : pts.Min(p => Vector3.Distance(p, pos));
            Check(what, d < 12f, $"player at {V(pos)}, {d:F1} m from '{h.name}' spawn point");
        }

        private static Button Clone(UIPlayerBasedHouseBuyHouse ui)
        {
            // The mod's button is the toolkit's copy of Sell (ModUI.CloneButton), a child of the sign screen named "<label> (ModdingToolkit)".
            if (!ui) return null;
            foreach (Transform t in ui.transform)
                if (t.name.EndsWith(" (ModdingToolkit)", StringComparison.Ordinal) && t.GetComponent<Button>()) return t.GetComponent<Button>();
            return null;
        }

        private static string Label(Button b) => b ? b.GetComponentInChildren<TMP_Text>(true)?.text ?? "" : "";

        private static float Overlap(Rect a, Rect b) =>
            Mathf.Min(Mathf.Max(0f, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin)), Mathf.Max(0f, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin)));

        private static Rect LocalRect(RectTransform rt) { var r = rt.rect; r.position += (Vector2)rt.localPosition; return r; }

        private void Money(PlayerController pc, int expected, string what) => Check(what, Money(pc) == expected, $"{Money(pc)} (expected {expected})");

        private void OwnedIs(PlayerController pc, string what, params BuyableHouse[] expected)
        {
            var o = Owned(pc);
            bool ok = o.Count == expected.Length && expected.All(h => o.Contains(h.GetHouseGUID().ToGuid()));
            Check(what, ok, $"[{Names(o)}]");
        }

        private WorldSetting<int> LimitSetting() =>
            (WorldSetting<int>)AccessTools.Field(AccessTools.TypeByName("MultipleHouses.Plugin"), "HouseLimit").GetValue(null);

        private IEnumerator SetLimit(int v)
        {
            LimitSetting().Value = v;
            yield return new WaitForSecondsRealtime(0.5f);
            Check($"this world's limit set to {v}", LimitSetting().Value == v);
        }

        private IEnumerator Run(IEnumerator it) { while (it.MoveNext()) yield return it.Current; }

        // ---------------- Run A ----------------

        private IEnumerator RunA()
        {
            // onPreSave: the start of a save, on every build (1.0.0.3 has no onPostSave). The write finishes over the next frames.
            Ed.OnPreSave(() => { _saves++; _lastSave = Time.time; });
            var pc = PC();
            Check("local player found", pc);
            if (!pc) yield break;
            var patches = AccessTools.TypeByName("MultipleHouses.Patches");
            bool active = patches != null && (bool)AccessTools.Property(patches, "Active").GetValue(null, null);
            Check("the mod's patches are in", active);
            if (!active) yield break;
            if (GameInfo.Flavour == BuildFlavour.GamePass) yield return Run(ResetCloudSlot(pc, "at the start"));
            Check("this world's limit starts at 1", LimitSetting().Value == 1, LimitSetting().Value.ToString());
            Check("player starts with no house", Owned(pc).Count == 0, Names(Owned(pc)));

            // The menu's choices: 1, 2, 3, a fair share for 4, 3 or 2 players (island/Space), no limit. Any number from the console.
            var scenes = AreaScenes(); var table = AreaHouses();
            L.LogInfo($"[mhtest] area '{SceneManager.GetActiveScene().name}': {HousesHere()} houses; table {string.Join(", ", scenes.Select((a, i) => a + " " + table[i]).ToArray())}");
            Check("the island is the table's first area", SceneManager.GetActiveScene().name == scenes[0], SceneManager.GetActiveScene().name);
            Check("the houses here are counted, as many as the table says", HousesHere() == Houses().Count && HousesHere() == table[0], $"{HousesHere()} counted, {Houses().Count} in the manager, {table[0]} in the table");
            CheckMenuValues("island");
            yield return Run(SetLimit(-3));
            Check("3 players on the island: its houses / 3", AreaLimit() == table[0] / 3, AreaLimit().ToString());
            yield return Run(SetLimit(7));
            Check("a console number is the limit as it is", AreaLimit() == 7, AreaLimit().ToString());
            yield return Run(SetLimit(1));

            yield return Run(PickHouses(pc, 5, h => true));
            Check("5 houses with the standard sign screen", _h.Count == 5, string.Join(", ", _h.Select(h => h.name)));
            if (_h.Count < 5) yield break;
            BuyableHouse H1 = _h[0], H2 = _h[1], H3 = _h[2], H4 = _h[3];
            Guid g1 = H1.GetHouseGUID().ToGuid(), g2 = H2.GetHouseGUID().ToGuid(), g3 = H3.GetHouseGUID().ToGuid(), g4 = H4.GetHouseGUID().ToGuid(), g5 = _h[4].GetHouseGUID().ToGuid();
            pc.GetPlayerControllerEmployment().UpdateMoney(20000 - Money(pc));
            yield return new WaitForSecondsRealtime(1f);
            int m = Money(pc);
            Money(pc, 20000, "money set for the test");

            // 1. Limit 1: the normal game.
            yield return Run(BuyUI(pc, H1));
            OwnedIs(pc, "limit 1: first house bought", H1);
            Check("first house: no home toggle (it's home anyway)", _toggleLabel == null, _toggleLabel);
            Money(pc, m -= H1.GetHousePrice(), "limit 1: first house paid");
            int p0 = PromptWatch.Count;
            yield return Run(BuyUI(pc, H2));
            Check("limit 1, second house: the game's own sell prompt", PromptWatch.Count == p0 + 1 && PromptWatch.Buttons == 2 && !PromptWatch.Text.Contains("this world allows"), $"'{PromptWatch.Title}' ({PromptWatch.Buttons} buttons)");
            Check("limit 1: no home toggle (the game swaps houses)", _toggleLabel == null, _toggleLabel);
            PromptWatch.Press(0);   // No
            yield return new WaitForSecondsRealtime(1f);
            OwnedIs(pc, "limit 1: no second house", H1);
            Money(pc, m, "limit 1: no money taken");

            // 2. Limit 3: two more.
            yield return Run(SetLimit(3));
            yield return Run(BuyUI(pc, H2));
            OwnedIs(pc, "limit 3: second house bought", H1, H2);
            Money(pc, m -= H2.GetHousePrice(), "limit 3: second house paid");
            Check("second house: the toggle was there, at No", _toggleLabel == "Make this my home: No", _toggleLabel);
            Check("bought without the tick: home stays the first house", pc.GetPlayerControllerUnlocker().GetLastHouseBrought() == H1, Names(Owned(pc)));

            // The toggle on H3's sign: placement, the game's own cursor moves, a screenshot.
            yield return Run(Open(pc, H3));
            var tg = Clone(_ui);
            Check("third house's sign: the toggle, at No", tg && tg.gameObject.activeInHierarchy && tg.interactable && Label(tg) == "Make this my home: No", tg ? $"'{Label(tg)}' interactable {tg.interactable}" : "no toggle");
            if (tg)
            {
                var sell = _ui.sellButton; var back = _ui.cancelButton; var buy = _ui.buyButton;
                var rt = LocalRect((RectTransform)tg.transform); var rs = LocalRect((RectTransform)sell.transform); var rk = LocalRect((RectTransform)back.transform);
                Check("toggle doesn't overlap Sell or Back", Overlap(rt, rs) < 2f && Overlap(rt, rk) < 2f, $"{Overlap(rt, rs):F1} / {Overlap(rt, rk):F1} units");
                Check("toggle is in Sell's row, above Back", Mathf.Abs(rt.center.y - rs.center.y) < 1f && Mathf.Abs(rt.center.x - rk.center.x) < 1f);
                var covered = CoveredText(_ui, tg);
                Check("toggle covers no text", covered.Count == 0, string.Join("; ", covered.ToArray()));
                Check("Sell is greyed out for a house you don't own", !sell.interactable);
                Check("cursor: Back up -> toggle", back.FindSelectableOnUp() == tg, N(back.FindSelectableOnUp()));
                Check("cursor: toggle down -> Back", tg.FindSelectableOnDown() == back, N(tg.FindSelectableOnDown()));
                Check("cursor: toggle right -> Buy", tg.FindSelectableOnRight() == buy, N(tg.FindSelectableOnRight()));
                Check("cursor: Buy up -> toggle", buy.FindSelectableOnUp() == tg, N(buy.FindSelectableOnUp()));
                Check("cursor: Buy left -> Back, as in the game", buy.FindSelectableOnLeft() == back, N(buy.FindSelectableOnLeft()));
                tg.onClick.Invoke();
                Check("pressing the toggle flips it to Yes", Label(tg) == "Make this my home: Yes", Label(tg));
                var sd0 = SkipDialogs(); while (sd0.MoveNext()) yield return sd0.Current;
                Directory.CreateDirectory(_shots);
                var tshot = System.IO.Path.Combine(_shots, "buy-toggle.png");
                ScreenCapture.CaptureScreenshot(tshot);
                yield return new WaitForSecondsRealtime(1.5f);
                Check("screenshot of the buy screen", File.Exists(tshot));
            }
            yield return Run(CloseScreen(pc));
            yield return Run(BuyUI(pc, H3, tick: true));
            OwnedIs(pc, "limit 3: third house bought", H1, H2, H3);
            Money(pc, m -= H3.GetHousePrice(), "limit 3: third house paid");
            Check("the toggle was ticked (a fresh screen starts at No)", _toggleLabel == "Make this my home: Yes", _toggleLabel);
            Check("bought with the tick: the third house is home", pc.GetPlayerControllerUnlocker().GetLastHouseBrought() == H3, Names(Owned(pc)));

            // 3. A fourth: the notice.
            p0 = PromptWatch.Count;
            yield return Run(BuyUI(pc, H4));
            Check("limit 3, fourth house: the mod's notice", PromptWatch.Count == p0 + 1 && PromptWatch.Buttons == 1 && PromptWatch.Text.Contains("You own 3 houses here, and this world allows 3."), PromptWatch.Text);
            Check("at the limit: no home toggle", _toggleLabel == null, _toggleLabel);
            PromptWatch.Press(0);
            yield return new WaitForSecondsRealtime(1f);
            OwnedIs(pc, "limit 3: no fourth house", H1, H2, H3);
            Money(pc, m, "limit 3: no money taken for the fourth");

            // 4. Past the screen: the sign's Buy straight to the host (P3).
            yield return Run(FindSign(pc, H4));
            if (_found) _found.Buy(pc);
            yield return new WaitForSecondsRealtime(2f);
            OwnedIs(pc, "limit 3: direct buy refused", H1, H2, H3);
            Money(pc, m, "limit 3: no money taken by the direct buy");

            // 5. Sell the middle house at its sign.
            yield return Run(Open(pc, H2));
            if (_ui)
            {
                p0 = PromptWatch.Count;
                _ui.sellButton.onClick.Invoke();
                yield return new WaitForSecondsRealtime(1f);
                Check("sell asks first", PromptWatch.Count == p0 + 1 && PromptWatch.Buttons == 2, PromptWatch.Title);
                PromptWatch.Press(0);   // Sell
                yield return new WaitForSecondsRealtime(2f);
                yield return Run(CloseScreen(pc));
            }
            OwnedIs(pc, "sold the middle house; the others stay", H1, H3);
            Money(pc, m += H2.GetHouseSellPrice(), "sale paid half the price");
            var mgr = Ed.PlayerHouses(UnitySingleton<BuyableHouseManager>.Instance, pc);
            Check("the house manager doesn't list the sold house", mgr == null || !mgr.Contains(g2), mgr == null ? "no entry" : Names(mgr));
            pc.ClientSendPersistentData();   // what a clothes change does
            yield return new WaitForSecondsRealtime(2f);
            mgr = Ed.PlayerHouses(UnitySingleton<BuyableHouseManager>.Instance, pc);
            Check("after a resend the sold house is still not owned", !pc.GetPlayerControllerUnlocker().IsHouseUnlocked(H2) && (mgr == null || !mgr.Contains(g2)), mgr == null ? "no entry" : Names(mgr));

            // 6. Home, A/B. Home is H3 (ticked when bought); a reload must start there.
            Check("home is still the third house", pc.GetPlayerControllerUnlocker().GetLastHouseBrought() == H3);
            yield return Run(SaveNow());
            yield return Run(Reload());
            if (!_loaded) yield break;
            pc = PC();
            H1 = ByGuid(g1); H2 = ByGuid(g2); H3 = ByGuid(g3); H4 = ByGuid(g4);
            Check("houses found again after the reload", pc && H1 && H2 && H3 && H4);
            if (!pc || !H1 || !H3) yield break;
            CheckSpawn(pc, H3, "reload: started at the house ticked when bought (control)");
            Money(pc, m, "reload: money kept");
            OwnedIs(pc, "reload: houses kept", H1, H3);

            yield return Run(Open(pc, H3));
            var b = Clone(_ui);
            Check("home's sign: button says it's home and can't be pressed", b && Label(b) == "This is your home" && !b.interactable, b ? $"'{Label(b)}' interactable {b.interactable}" : "no button");
            yield return Run(Open(pc, H1));
            b = Clone(_ui);
            Check("other house's sign: 'Make this my home' button", b && b.gameObject.activeInHierarchy && b.interactable && Label(b) == "Make this my home", b ? $"'{Label(b)}' interactable {b.interactable}" : "no button");
            if (b)
            {
                // 9. Placement and the game's own cursor moves (FindSelectableOn*, as PlayerEventSystem does).
                var sell = _ui.sellButton; var back = _ui.cancelButton; var buy = _ui.buyButton;
                var rb = LocalRect((RectTransform)b.transform); var rs = LocalRect((RectTransform)sell.transform); var rk = LocalRect((RectTransform)back.transform);
                var bg = _ui.transform.Find("Background") as RectTransform;
                L.LogInfo($"[mhtest] home button rect {rb}, sell {rs}, back {rk}, background {(bg ? LocalRect(bg).ToString() : "none")}");
                // Vanilla's Sell and Buy touch with half a unit of overlap; allow 2.
                Check("home button doesn't overlap Sell or Back", Overlap(rb, rs) < 2f && Overlap(rb, rk) < 2f, $"{Overlap(rb, rs):F1} / {Overlap(rb, rk):F1} units");
                Check("home button sits inside the panel", bg && LocalRect(bg).Contains(rb.min) && LocalRect(bg).Contains(rb.max));
                Check("home button is in Sell's row, above Back", Mathf.Abs(rb.center.y - rs.center.y) < 1f && Mathf.Abs(rb.center.x - rk.center.x) < 1f);
                var hcovered = CoveredText(_ui, b);
                Check("home button covers no text", hcovered.Count == 0, string.Join("; ", hcovered.ToArray()));
                Check("cursor: Sell left -> home", sell.FindSelectableOnLeft() == b, N(sell.FindSelectableOnLeft()));
                Check("cursor: home right -> Sell", b.FindSelectableOnRight() == sell, N(b.FindSelectableOnRight()));
                Check("cursor: Back up -> home", back.FindSelectableOnUp() == b, N(back.FindSelectableOnUp()));
                Check("cursor: home down -> Back", b.FindSelectableOnDown() == back, N(b.FindSelectableOnDown()));
                Check("cursor: Buy still reaches Sell and Back", buy.FindSelectableOnUp() == sell && buy.FindSelectableOnLeft() == back);
                foreach (var s in _ui.GetComponentsInChildren<Selectable>(false))
                    L.LogInfo($"[mhtest] walk from {s.name}: R {N(s.FindSelectableOnRight())} L {N(s.FindSelectableOnLeft())} U {N(s.FindSelectableOnUp())} D {N(s.FindSelectableOnDown())}");
                var sd = SkipDialogs(); while (sd.MoveNext()) yield return sd.Current;
                Directory.CreateDirectory(_shots);
                var shot = System.IO.Path.Combine(_shots, "home-button.png");
                ScreenCapture.CaptureScreenshot(shot);
                yield return new WaitForSecondsRealtime(1.5f);
                Check("screenshot of the sign screen", File.Exists(shot));

                int s0 = _saves; p0 = PromptWatch.Count;
                b.onClick.Invoke();
                yield return new WaitForSecondsRealtime(1f);
                Check("pressing it makes this house home", pc.GetPlayerControllerUnlocker().GetLastHouseBrought() == H1, Names(Owned(pc)));
                Check("pressing it shows the new-home notice", PromptWatch.Count == p0 + 1 && PromptWatch.Buttons == 1 && PromptWatch.Title == "New home");
                Check("the button now says it's home", Label(b) == "This is your home" && !b.interactable);
                Check("Sell and Back keep their own arrows again", sell.FindSelectableOnLeft() == back && back.FindSelectableOnUp() == sell, $"{N(sell.FindSelectableOnLeft())} / {N(back.FindSelectableOnUp())}");
                var shot2 = System.IO.Path.Combine(_shots, "home-set.png");
                ScreenCapture.CaptureScreenshot(shot2);
                yield return new WaitForSecondsRealtime(1.5f);
                PromptWatch.Press(0);
                float t0 = Time.realtimeSinceStartup;
                while (_saves == s0 && Time.realtimeSinceStartup - t0 < 10f) yield return new WaitForSecondsRealtime(0.25f);
                Check("pressing it saved the game", _saves > s0);
                yield return new WaitForSecondsRealtime(3f);
            }
            yield return Run(CloseScreen(pc));
            yield return Run(Reload());
            if (!_loaded) yield break;
            pc = PC();
            H1 = ByGuid(g1); H2 = ByGuid(g2); H3 = ByGuid(g3); H4 = ByGuid(g4);
            if (!pc || !H1) yield break;
            CheckSpawn(pc, H1, "reload: started at the chosen home");
            Check("reload: the chosen house is still home", pc.GetPlayerControllerUnlocker().GetLastHouseBrought() == H1, Names(Owned(pc)));

            // 7. Lower the limit with 3 owned: nothing lost, the notice both times.
            Check("limit kept with the world", LimitSetting().Value == 3, LimitSetting().Value.ToString());
            yield return Run(BuyUI(pc, H2));
            OwnedIs(pc, "limit 3: bought the sold house again", H1, H2, H3);
            Money(pc, m -= H2.GetHousePrice(), "limit 3: paid for it");
            Check("bought without the tick: the chosen home stays", pc.GetPlayerControllerUnlocker().GetLastHouseBrought() == H1, Names(Owned(pc)));
            yield return Run(SetLimit(2));
            p0 = PromptWatch.Count;
            yield return Run(BuyUI(pc, H4));
            Check("limit 2 with 3 owned: the notice", PromptWatch.Count == p0 + 1 && PromptWatch.Buttons == 1 && PromptWatch.Text.Contains("fewer than 2"), PromptWatch.Text);
            PromptWatch.Press(0);
            yield return new WaitForSecondsRealtime(1f);
            yield return Run(SetLimit(1));
            p0 = PromptWatch.Count;
            yield return Run(BuyUI(pc, H4));
            Check("limit 1 with 3 owned: the notice, not the game's sell prompt", PromptWatch.Count == p0 + 1 && PromptWatch.Buttons == 1 && PromptWatch.Text.Contains("this world allows 1"), PromptWatch.Text);
            PromptWatch.Press(0);
            yield return new WaitForSecondsRealtime(1f);
            OwnedIs(pc, "lower limits: no house lost or gained", H1, H2, H3);
            Money(pc, m, "lower limits: no money taken");

            // 8. No limit.
            yield return Run(SetLimit(0));
            yield return Run(BuyUI(pc, H4));
            OwnedIs(pc, "no limit: fourth house bought", H1, H2, H3, H4);
            Money(pc, m -= H4.GetHousePrice(), "no limit: fourth house paid");
            Check("no limit, no tick: home stays", pc.GetPlayerControllerUnlocker().GetLastHouseBrought() == H1, Names(Owned(pc)));

            // Under the limit but short of money: the game's own not-enough-money prompt, one frame later, and no house.
            var H5 = ByGuid(g5);   // house objects are rebuilt on each load
            pc.GetPlayerControllerEmployment().UpdateMoney(-Money(pc));
            yield return new WaitForSecondsRealtime(1f);
            Money(pc, 0, "money emptied");
            p0 = PromptWatch.Count;
            yield return Run(BuyUI(pc, H5));
            Check("no money: the game's not-enough-money prompt", PromptWatch.Count == p0 + 1 && PromptWatch.Buttons == 1 && !PromptWatch.Text.Contains("this world allows"), $"'{PromptWatch.Title}' ({PromptWatch.Buttons} buttons)");
            PromptWatch.Press(0);
            yield return new WaitForSecondsRealtime(1f);
            OwnedIs(pc, "no money: no fifth house", H1, H2, H3, H4);
            Money(pc, 0, "no money: still none");
            pc.GetPlayerControllerEmployment().UpdateMoney(m);
            yield return new WaitForSecondsRealtime(1f);
            Money(pc, m, "money given back");
            yield return Run(SaveNow());
            L.LogInfo($"[mhtest] run A ends with [{Names(Owned(pc))}], home '{(pc.GetPlayerControllerUnlocker().GetLastHouseBrought() ? pc.GetPlayerControllerUnlocker().GetLastHouseBrought().name : "none")}', money {Money(pc)}");
            if (GameInfo.Flavour == BuildFlavour.GamePass)
            {
                yield return Run(ResetCloudSlot(pc, "at the end"));
                yield return Run(SaveNow());
            }
        }

        // Game Pass plays a cloud slot the runner can't put back (D93), which other tests play too: run A starts and leaves it
        // with no house on the island and the limit at 1. Steam runs start from the copy's own saves and get them back after.
        private IEnumerator ResetCloudSlot(PlayerController pc, string when)
        {
            var own = Owned(pc);
            int limit = LimitSetting().Value;
            if (own.Count == 0 && limit == 1) yield break;
            L.LogInfo($"[mhtest] Game Pass cloud slot {when}: [{Names(own)}], limit {limit}; unlocking the houses and setting the limit to 1");
            LimitSetting().Value = 1;
            var u = pc.GetPlayerControllerUnlocker();
            var scene = SceneManager.GetActiveScene();
            foreach (var g in own) u.LockHouse(scene, g.ToGame());
            yield return new WaitForSecondsRealtime(1f);
        }

        // ---------------- Run B ----------------

        private IEnumerator RunB()
        {
            var pc = PC();
            Check("local player found", pc);
            if (!pc) yield break;
            Check("Multiple Houses isn't loaded", AccessTools.TypeByName("MultipleHouses.Plugin") == null);
            var owned = Owned(pc).ToList();
            var unlocker = pc.GetPlayerControllerUnlocker();
            var home = unlocker.GetLastHouseBrought();
            Check("all four houses still owned", owned.Count == 4 && owned.All(g => ByGuid(g) && unlocker.IsHouseUnlocked(ByGuid(g))), Names(owned));
            if (home) CheckSpawn(pc, home, "started at home (the last in the list)");
            int m = Money(pc);

            yield return Run(PickHouses(pc, 1, h => !owned.Contains(h.GetHouseGUID().ToGuid())));
            if (_h.Count == 1)
            {
                int p0 = PromptWatch.Count;
                yield return Run(BuyUI(pc, _h[0]));
                Check("buying a fifth: the game's own sell prompt", PromptWatch.Count == p0 + 1 && PromptWatch.Buttons == 2 && !PromptWatch.Text.Contains("this world allows"), $"'{PromptWatch.Title}' ({PromptWatch.Buttons} buttons)");
                PromptWatch.Press(0);   // No
                yield return new WaitForSecondsRealtime(1f);
                Check("no fifth house", Owned(pc).Count == 4, Names(Owned(pc)));
            }
            else Check("found an unowned house to try", false);

            var sellIt = owned.Select(ByGuid).FirstOrDefault(h => h && h != home);
            if (!sellIt) { Check("a house to sell", false); yield break; }
            yield return Run(Open(pc, sellIt));
            if (_ui)
            {
                Check("no home button without the mod", !Clone(_ui));
                _ui.sellButton.onClick.Invoke();
                yield return new WaitForSecondsRealtime(1f);
                PromptWatch.Press(0);   // Sell
                yield return new WaitForSecondsRealtime(2f);
                yield return Run(CloseScreen(pc));
            }
            Check("selling one at its sign works", Owned(pc).Count == 3 && !Owned(pc).Contains(sellIt.GetHouseGUID().ToGuid()), Names(Owned(pc)));
            Check("the sale paid", Money(pc) == m + sellIt.GetHouseSellPrice(), $"{Money(pc)} (expected {m + sellIt.GetHouseSellPrice()})");
        }
    }
}
