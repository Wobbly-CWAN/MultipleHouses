// Run S (mode "space", with Multiple Houses): the fair share per area. A house on the island, then the trip to Space through
// the game's own scene load (no rocket, requirements or cutscene), Space's houses against the mod's table, its share of a
// 4-player split, its own sign screen (Space_BuyHouse) with the home switch and button, and the island's list untouched.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MHSelfTest
{
    public partial class SelfTest
    {
        private bool _space;

        private static Type LimitType => AccessTools.TypeByName("MultipleHouses.Limit");
        private static int AreaLimit() => (int)AccessTools.Property(LimitType, "AreaLimit").GetValue(null, null);
        private static int HousesHere() => (int)AccessTools.Method(LimitType, "HousesHere").Invoke(null, null);
        private static string[] AreaScenes() => (string[])AccessTools.Field(LimitType, "AreaScenes").GetValue(null);
        private static int[] AreaHouses() => (int[])AccessTools.Field(LimitType, "AreaHouses").GetValue(null);
        private static string LimitLabel(int v) =>
            (string)AccessTools.Method(AccessTools.TypeByName("MultipleHouses.Plugin"), "LimitLabel").Invoke(null, new object[] { v });

        // The menu's choices, in order, and what their labels must read for the table's house counts.
        private static readonly int[] MenuChoices = { 1, 2, 3, -4, -3, -2, 0 };

        private static string ExpectedLabel(int v, int[] table)
        {
            if (v == 0) return "No limit";
            if (v == 1) return "1 (normal game)";
            if (v < 0) return $"{-v} players ({Math.Max(1, table[0] / -v)}/{Math.Max(1, table[1] / -v)})";
            return v.ToString();
        }

        // The choices' labels and the allowed values: shared by run A (on the island) and run S (in Space).
        private void CheckMenuValues(string where)
        {
            var table = AreaHouses();
            var labels = MenuChoices.Select(LimitLabel).ToArray();
            var want = MenuChoices.Select(v => ExpectedLabel(v, table)).ToArray();
            L.LogInfo($"[mhtest] {where}: the menu's choices: {string.Join(" / ", labels)}");
            Check($"{where}: the menu's choices read 1, 2, 3, the shares (island/Space), no limit", labels.SequenceEqual(want), string.Join(" / ", labels) + " (expected " + string.Join(" / ", want) + ")");
            var allowed = (AcceptableValueBase)Activator.CreateInstance(AccessTools.TypeByName("MultipleHouses.LimitValues"));
            var yes = new[] { 0, 1, 100, -2, -3, -4 }; var no = new[] { -1, -5, 101 };
            Check($"{where}: allowed values are 0 to 100 and -2 to -4", yes.All(v => allowed.IsValid(v)) && no.All(v => !allowed.IsValid(v)));
        }

        // Rendered text the button covers, in the screen's space. Other buttons' labels are left to the overlap checks.
        private static List<string> CoveredText(UIPlayerBasedHouseBuyHouse ui, Button b)
        {
            var root = ui.transform;
            var mine = RootRect(root, (RectTransform)b.transform);
            var hits = new List<string>();
            foreach (var t in ui.GetComponentsInChildren<TMP_Text>(false))
            {
                if (!t || string.IsNullOrEmpty(t.text) || t.GetComponentInParent<Button>()) continue;
                t.ForceMeshUpdate();
                var bounds = t.textBounds;
                if (bounds.size.x <= 0.01f) continue;
                Vector3 a = root.InverseTransformPoint(t.transform.TransformPoint(bounds.min)), c = root.InverseTransformPoint(t.transform.TransformPoint(bounds.max));
                var r = Rect.MinMaxRect(Mathf.Min(a.x, c.x), Mathf.Min(a.y, c.y), Mathf.Max(a.x, c.x), Mathf.Max(a.y, c.y));
                float o = Overlap(mine, r);
                L.LogInfo($"[mhtest] text '{t.name}' rendered at {r} ('{t.text.Replace("\n", " ").Substring(0, Math.Min(40, t.text.Length))}'), overlap with '{b.name}' {o:F1}");
                if (o > 2f) hits.Add($"{t.name} ({o:F0} units)");
            }
            return hits;
        }

        private static Rect RootRect(Transform root, RectTransform rt)
        {
            var c = new Vector3[4]; rt.GetWorldCorners(c);
            var p = c.Select(x => root.InverseTransformPoint(x)).ToArray();
            return Rect.MinMaxRect(p.Min(x => x.x), p.Min(x => x.y), p.Max(x => x.x), p.Max(x => x.y));
        }

        private IEnumerator Shot(string name)
        {
            var sd = SkipDialogs(); while (sd.MoveNext()) yield return sd.Current;
            Directory.CreateDirectory(_shots);
            var path = System.IO.Path.Combine(_shots, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(1.5f);
            Check("screenshot " + name, File.Exists(path));
        }

        private static List<Guid> IslandList(PlayerController pc)
        {
            var w = pc.GetPlayerPersistentData()?.HousesData?.worldHouses;
            var entry = w == null ? null : w.Find(x => x.GetSceneName() == AreaScenes()[0]);
            return entry?.GetHousesGUID() ?? new List<Guid>();
        }

        // Any houses in the area whose signs can be found, nearest names first; Space's signs all have their own screen.
        private IEnumerator PickAny(PlayerController pc, int want)
        {
            _h.Clear();
            foreach (var h in Houses().OrderBy(x => x.name, StringComparer.Ordinal))
            {
                if (_h.Count >= want) yield break;
                var it = FindSign(pc, h); while (it.MoveNext()) yield return it.Current;
                L.LogInfo($"[mhtest] Space house '{Path(h.transform)}' price {h.GetHousePrice()}: sign {(_found ? Path(_found.transform) : "none")}, standard screen {(_found ? StandardScreen(_found).ToString() : "-")}");
                if (_found) _h.Add(h);
            }
        }

        // ---------------- Run S ----------------

        private IEnumerator RunSpace()
        {
            SaveGameManager.onPreSave += () => { _saves++; _lastSave = Time.time; };
            var pc = PC();
            Check("local player found", pc);
            if (!pc) yield break;
            var patches = AccessTools.TypeByName("MultipleHouses.Patches");
            bool active = patches != null && (bool)AccessTools.Property(patches, "Active").GetValue(null, null);
            Check("the mod's patches are in", active);
            if (!active) yield break;
            var scenes = AreaScenes(); var table = AreaHouses();

            // The island: one house, under a 4-player share.
            Check("the island's scene is the table's first area", SceneManager.GetActiveScene().name == scenes[0], SceneManager.GetActiveScene().name);
            Check("island: the houses counted match the table", HousesHere() == table[0], $"{HousesHere()} counted, {table[0]} in the table");
            yield return Run(SetLimit(-4));
            Check("island, 4 players: the limit is its houses / 4", AreaLimit() == Math.Max(1, table[0] / 4), AreaLimit().ToString());
            pc.GetPlayerControllerEmployment().UpdateMoney(500000 - Money(pc));
            yield return new WaitForSecondsRealtime(1f);
            yield return Run(PickHouses(pc, 1, h => true));
            Check("an island house with the standard sign screen", _h.Count == 1);
            if (_h.Count < 1) yield break;
            var I1 = _h[0]; Guid gi = I1.GetHouseGUID();
            yield return Run(BuyUI(pc, I1));
            OwnedIs(pc, "island: first house bought", I1);

            // The trip: the game's own scene load, as the rocket's transition ends.
            _space = false;
            L.LogInfo("[mhtest] loading Space");
            UnitySingleton<GameInstance>.Instance.Load(LoadScene.Space);
            float t0 = Time.realtimeSinceStartup;
            while (!(_space && SceneManager.GetActiveScene().name == scenes[1]))
            {
                if (Time.realtimeSinceStartup - t0 > 180f) { Check("Space loads", false, SceneManager.GetActiveScene().name); yield break; }
                yield return null;
            }
            L.LogInfo($"[mhtest] Space loaded after {Time.realtimeSinceStartup - t0:F0} s, waiting for the player and the houses");
            yield return new WaitForSecondsRealtime(20f);
            t0 = Time.realtimeSinceStartup;
            int last = -1; float stableSince = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 60f)
            {
                int n = HousesHere();
                if (n != last) { last = n; stableSince = Time.realtimeSinceStartup; }
                if (PC() && n > 0 && Time.realtimeSinceStartup - stableSince > 5f) break;
                yield return new WaitForSecondsRealtime(1f);
            }
            pc = PC();
            Check("player found in Space", pc);
            if (!pc) yield break;
            var sd = SkipDialogs(); while (sd.MoveNext()) yield return sd.Current;

            // Space: the world's settings came along, its houses match the table, its own share.
            var world = (ModdingToolkit.WorldConfigFile)AccessTools.Field(AccessTools.TypeByName("MultipleHouses.Plugin"), "World").GetValue(null);
            Check("Space: this world's settings are still loaded, the limit still 4 players", world.IsLoaded && LimitSetting().Value == -4, $"loaded {world.IsLoaded}, limit {LimitSetting().Value}");
            Check("Space's scene is the table's second area", SceneManager.GetActiveScene().name == scenes[1], SceneManager.GetActiveScene().name);
            L.LogInfo($"[mhtest] Space: {HousesHere()} houses: {string.Join(", ", Houses().Select(h => h.name).ToArray())}");
            Check("Space: the houses counted match the table", HousesHere() == table[1] && Houses().Count == table[1], $"{HousesHere()} counted, {Houses().Count} in the manager, {table[1]} in the table");
            int share = Math.Max(1, table[1] / 4);
            Check("Space, 4 players: the limit is its houses / 4", AreaLimit() == share, $"{AreaLimit()} (expected {share})");
            CheckMenuValues("Space");
            Check("Space: no house owned here yet", Owned(pc).Count == 0, Names(Owned(pc)));
            Check("Space: the island's house is still in the island's list", IslandList(pc).Contains(gi), IslandList(pc).Count.ToString());
            // Space has its own money (Space.dll's SpacePlayerControllerEmployment keeps it in its own save data).
            L.LogInfo($"[mhtest] Space money on arrival: {Money(pc)}");
            pc.GetPlayerControllerEmployment().UpdateMoney(50000 - Money(pc));
            yield return new WaitForSecondsRealtime(1f);
            Money(pc, 50000, "Space: money given (Space has its own)");

            yield return Run(PickAny(pc, share + 1));
            Check($"Space: {share + 1} houses with signs", _h.Count == share + 1, string.Join(", ", _h.Select(h => h.name).ToArray()));
            if (_h.Count < share + 1) yield break;
            var S = _h.ToList();
            int m = Money(pc);

            // The first Space house: home here, no switch (as on the island).
            yield return Run(BuyUI(pc, S[0]));
            OwnedIs(pc, "Space: first house bought", S[0]);
            Money(pc, m -= S[0].GetHousePrice(), "Space: first house paid");
            Check("Space, first house: no home switch", _toggleLabel == null, _toggleLabel);

            // The rest up to the share: the switch on Space's own screen, placed and reachable.
            for (int i = 1; i < share; i++)
            {
                if (i == 1)
                {
                    yield return Run(Open(pc, S[i]));
                    var tg = Clone(_ui);
                    Check("Space: the sign screen is Space's own", _ui && _ui.name.StartsWith("Space_BuyHouse"), _ui ? _ui.name : "none");
                    Check("Space, second house: the switch, at No", tg && tg.gameObject.activeInHierarchy && tg.interactable && Label(tg) == "Make this my home: No", tg ? $"'{Label(tg)}' interactable {tg.interactable}" : "no switch");
                    if (tg)
                    {
                        var sell = _ui.sellButton; var back = _ui.cancelButton; var buy = _ui.buyButton;
                        var rt = LocalRect((RectTransform)tg.transform); var rs = LocalRect((RectTransform)sell.transform); var rk = LocalRect((RectTransform)back.transform);
                        var bg = _ui.transform.Find("Background") as RectTransform;
                        L.LogInfo($"[mhtest] Space switch rect {rt}, sell {rs}, back {rk}, buy {LocalRect((RectTransform)buy.transform)}, background {(bg ? LocalRect(bg).ToString() : "none")}");
                        Check("Space: switch doesn't overlap Sell, Back or Buy", Overlap(rt, rs) < 2f && Overlap(rt, rk) < 2f && Overlap(rt, LocalRect((RectTransform)buy.transform)) < 2f, $"{Overlap(rt, rs):F1} / {Overlap(rt, rk):F1} units");
                        Check("Space: switch sits inside the panel", bg && LocalRect(bg).Contains(rt.min) && LocalRect(bg).Contains(rt.max));
                        var covered = CoveredText(_ui, tg);
                        Check("Space: switch covers no text", covered.Count == 0, string.Join("; ", covered.ToArray()));
                        Check("Space: cursor Back up -> switch, switch down -> Back", back.FindSelectableOnUp() == tg && tg.FindSelectableOnDown() == back, $"{N(back.FindSelectableOnUp())} / {N(tg.FindSelectableOnDown())}");
                        Check("Space: cursor switch right -> Buy, Buy up -> switch", tg.FindSelectableOnRight() == buy && buy.FindSelectableOnUp() == tg, $"{N(tg.FindSelectableOnRight())} / {N(buy.FindSelectableOnUp())}");
                        foreach (var s in _ui.GetComponentsInChildren<Selectable>(false))
                            L.LogInfo($"[mhtest] Space walk from {s.name}: R {N(s.FindSelectableOnRight())} L {N(s.FindSelectableOnLeft())} U {N(s.FindSelectableOnUp())} D {N(s.FindSelectableOnDown())}");
                        yield return Run(Shot("space-buy-switch"));
                    }
                    yield return Run(CloseScreen(pc));
                }
                yield return Run(BuyUI(pc, S[i]));
                Check($"Space, house {i + 1}: the switch was there, at No", _toggleLabel == "Make this my home: No", _toggleLabel);
                Money(pc, m -= S[i].GetHousePrice(), $"Space: house {i + 1} paid");
            }
            OwnedIs(pc, $"Space: {share} houses owned", S.Take(share).ToArray());
            Check("Space: home stays the first Space house", pc.GetPlayerControllerUnlocker().GetLastHouseBrought() == S[0], Names(Owned(pc)));

            // One more: the notice, with Space's own number.
            int p0 = PromptWatch.Count;
            yield return Run(BuyUI(pc, S[share]));
            Check("Space, over the share: the mod's notice with Space's number", PromptWatch.Count == p0 + 1 && PromptWatch.Buttons == 1 && PromptWatch.Text.Contains($"You own {share} houses here, and this world allows {share}"), PromptWatch.Text);
            Check("Space, at the share: no home switch", _toggleLabel == null, _toggleLabel);
            PromptWatch.Press(0);
            yield return new WaitForSecondsRealtime(1f);
            OwnedIs(pc, "Space: no house over the share", S.Take(share).ToArray());
            Money(pc, m, "Space: no money taken over the share");

            // An owned Space house that isn't home: the "Make this my home" button on Space's screen.
            yield return Run(Open(pc, S[1]));
            var b = Clone(_ui);
            Check("Space, owned house: 'Make this my home' button", b && b.gameObject.activeInHierarchy && b.interactable && Label(b) == "Make this my home", b ? $"'{Label(b)}' interactable {b.interactable}" : "no button");
            if (b)
            {
                var sell = _ui.sellButton; var back = _ui.cancelButton;
                var rb = LocalRect((RectTransform)b.transform);
                Check("Space: home button doesn't overlap Sell or Back", Overlap(rb, LocalRect((RectTransform)sell.transform)) < 2f && Overlap(rb, LocalRect((RectTransform)back.transform)) < 2f);
                var covered = CoveredText(_ui, b);
                Check("Space: home button covers no text", covered.Count == 0, string.Join("; ", covered.ToArray()));
                Check("Space: cursor Sell left -> home, Back up -> home", sell.FindSelectableOnLeft() == b && back.FindSelectableOnUp() == b, $"{N(sell.FindSelectableOnLeft())} / {N(back.FindSelectableOnUp())}");
                yield return Run(Shot("space-home-button"));
            }
            yield return Run(CloseScreen(pc));

            Check("Space: the island's list is unchanged", IslandList(pc).Count == 1 && IslandList(pc).Contains(gi), IslandList(pc).Count.ToString());
            yield return Run(SaveNow());
            L.LogInfo($"[mhtest] run S ends in Space with [{Names(Owned(pc))}], island [{IslandList(pc).Count}], money {Money(pc)}");
        }
    }
}
