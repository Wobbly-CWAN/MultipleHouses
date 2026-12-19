// The client's part of each case: ClientStep (asked by the host) and ClientCases (when the host runs no test, pairing E).
// Every step does its own checks here, named "MH-xx client: ..." ("client P2" for the split-screen player), with what it saw in
// the detail, and reports what the host needs (the list order, the money) on the report channel.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MHNetTest
{
    public partial class NetTest
    {
        private static string Who(int player) => player > 0 ? $"client P{player + 1}" : "client";

        private static List<string> NameList(IEnumerable<Guid> gs) =>
            NamesOf(gs).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();

        protected override IEnumerator ClientStep(string name, string arg, int player, Action<string> detail)
        {
            var a = Args(arg);
            var pc = LocalPc(player);
            string verb = name.Split(' ')[0];
            bool needsPc = verb == "passive" || verb == "sync" || verb == "buy" || verb == "directbuy" || verb == "home" || verb == "sell" || verb == "save"
                || verb == "after-rejoin" || verb == "pre14" || verb == "post14" || verb == "spacemoney" || verb == "snap";
            if (needsPc && !pc) { Check($"client: local player {player + 1} exists for '{name}'", false); yield break; }
            switch (verb)
            {
                case "limit": yield return CLimit(a); break;
                case "passive": yield return CPassive(pc, a); break;
                case "sync": yield return CSync(pc, player, a, detail); break;
                case "buy": yield return CBuy(pc, player, a, detail); break;
                case "directbuy": yield return CDirectBuy(pc, player, a, detail); break;
                case "home": yield return CHome(pc, player, a, detail); break;
                case "sell": yield return CSell(pc, player, a, detail); break;
                case "joinp2": yield return CJoinP2(a); break;
                case "dropp2": yield return CDropP2(a); break;
                case "save": yield return CSave(pc, a); break;
                case "after-rejoin": yield return CAfterRejoin(pc, a); break;
                case "pre14": yield return CPre14(pc, a); break;
                case "post14": yield return CPost14(pc, a); break;
                case "vote": yield return CVote(a); break;
                case "inspace": yield return CInSpace(a); break;
                case "spacemoney": yield return CSpaceMoney(pc, a); break;
                case "snap": CSnap(pc, a); break;
                default: yield return base.ClientStep(name, arg, player, detail); break;
            }
        }

        /// <summary>Reports the player's list order and money under the key: what the host compares its own copy against.</summary>
        private static void CSnap(PlayerController pc, Dictionary<string, string> a)
        {
            string key = Get(a, "key", "snap");
            Say(key + ":snap", string.Join(",", NameList(Owned(pc))) + "|" + Money(pc));
        }

        // ================================================================== the limit and where this machine stands

        /// <summary>MH-01 and the limit changes: the host's HouseLimit has arrived and the mod plays by it.</summary>
        private IEnumerator CLimit(Dictionary<string, string> a)
        {
            string id = Get(a, "id");
            int want = int.Parse(a["limit"]);
            var hl = HouseLimit();
            if (hl == null) { C(id, "client", "Multiple Houses is loaded here (HouseLimit found)", false); yield break; }
            var o = new Outcome();
            yield return Until(() => hl.Value == want, 10f, o);
            C(id, "client", $"HouseLimit.Value is {want}, the host's value", hl.Value == want, $"{hl.Value} after {o.Seconds:F1} s");
            if (Get(a, "active", "1") == "1")
            {
                C(id, "client", "Limit.Active is true", LimitActive(), $"{LimitActive()}");
                C(id, "client", "Net.HostHasMod(cwan.multiplehouses) is true", Net.HostHasMod(ModGuid), $"{Net.HostHasMod(ModGuid)}, host toolkit {Net.HostToolkit}");
            }
        }

        /// <summary>MH-22: the host has the toolkit but not the mod: values are here (default 1) and the mod stays out of the way.</summary>
        private IEnumerator CPassive(PlayerController pc, Dictionary<string, string> a)
        {
            string id = Get(a, "id");
            var hl = HouseLimit();
            var w = MhWorld();
            C(id, "client", "the world values are loaded with the default limit 1, from a host that has the toolkit but not the mod",
                w != null && w.IsLoaded && hl != null && hl.Value == 1, $"loaded {w?.IsLoaded}, limit {hl?.Value}");
            C(id, "client", "Net.HostHasMod is false", !Net.HostHasMod(ModGuid), $"{Net.HostHasMod(ModGuid)}, host toolkit {Net.HostToolkit}");
            C(id, "client", "Limit.Active is false", !LimitActive(), $"{LimitActive()}");
            int cap = MaxCountBeforeAdd(pc);
            C(id, "client", "MaxCountBeforeAdd is int.MaxValue here (the host caps)", cap == int.MaxValue, $"{cap}");
            yield break;
        }

        /// <summary>Waits until this player's own list is the one the host just set up (the game sends it on to the owner).</summary>
        private IEnumerator CSync(PlayerController pc, int player, Dictionary<string, string> a, Action<string> detail)
        {
            string id = Get(a, "id");
            var want = Get(a, "owned").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            var o = new Outcome();
            yield return Until(() => NameList(Owned(pc)).SequenceEqual(want), 15f, o);
            var have = NameList(Owned(pc));
            C(id, Who(player), $"its own list matches what the host set up ({want.Count} houses)", o.Ok, $"[{string.Join(",", have)}] expected [{string.Join(",", want)}]");
            detail($"money {Money(pc)}");
            CSnap(pc, new Dictionary<string, string> { ["key"] = "sync" + player });
        }

        // ================================================================== the buy screen

        /// <summary>
        /// MH-02, 03, 05, 08, 09, 13, 20, 22, 24, 25: one purchase through the sign screen. expect=ok (the house arrives, the
        /// toggle is there; toggle=1 ticks it; home=&lt;house&gt; is the home afterwards, or homeNew=1 the new house), limit
        /// (the mod's notice at the limit, allows=&lt;n&gt;), sell (the game's own sell prompt, no toggle), told (MH-13: the house
        /// arrives, or the buyer is told why).
        /// </summary>
        private IEnumerator CBuy(PlayerController pc, int player, Dictionary<string, string> a, Action<string> detail)
        {
            string id = Get(a, "id"), key = Get(a, "key", id), house = a["house"], expect = Get(a, "expect", "ok");
            string who = Who(player);
            var o = new Outcome();
            yield return EnterSign(pc, house, o);
            C(id, who, $"the sign screen of {house} opens", o.Ok);
            var h = HouseNamed(house);
            if (!o.Ok || !h) { Say(key + ":snap", "|-1"); yield break; }
            var ui = ScreenOf(pc);
            var before = Owned(pc);
            int moneyBefore = Money(pc), promptsBefore = Prompts.Count, buysBefore = BuysSent.Count, mark = _log.Count, price = h.GetHousePrice();
            var toggle = HomeControl(ui);
            bool wantToggle = expect == "ok" || expect == "told";
            if (wantToggle && before.Count >= 1)
            {
                C(id, who, "the home toggle is on the screen, at No", toggle && LabelOf(toggle) == "Make this my home: No", toggle ? $"'{LabelOf(toggle)}'" : "none");
                if (toggle && Get(a, "toggle") == "1")
                {
                    toggle.onClick.Invoke();
                    yield return Wait(0.3f);
                    C(id, who, "pressing the toggle makes it Yes", LabelOf(toggle) == "Make this my home: Yes", $"'{LabelOf(toggle)}'");
                }
            }
            else if (wantToggle) C(id, who, "no toggle on a first house (it's home anyway)", !toggle, toggle ? $"'{LabelOf(toggle)}'" : "none");
            else C(id, who, expect == "limit" ? "no toggle at the limit" : "no toggle: this is the game's own screen", !toggle, toggle ? $"'{LabelOf(toggle)}'" : "none");

            ui.buyButton.onClick.Invoke();
            switch (expect)
            {
                case "ok":
                {
                    yield return Until(() => Owned(pc).Contains(h.GetHouseGUID().ToGuid()), 15f, o);
                    var now = Owned(pc);
                    C(id, who, $"{house} arrives in its list", o.Ok, $"{before.Count} -> {now.Count} houses [{string.Join(",", NameList(now))}] after {o.Seconds:F1} s");
                    yield return Wait(3f);   // the mod's keep-home reorder and save run when the host's unlock arrives
                    now = Owned(pc);
                    if (Get(a, "count") != "") C(id, who, $"it owns {Get(a, "count")} houses", now.Count == int.Parse(Get(a, "count")), $"{now.Count}");
                    string homeName = Get(a, "home");
                    if (homeName != "" || Get(a, "homeNew") == "1")
                    {
                        var want = Get(a, "homeNew") == "1" ? h : HouseNamed(homeName);
                        bool ok = want && now.Count > 0 && now[now.Count - 1] == want.GetHouseGUID().ToGuid();
                        C(id, who, Get(a, "homeNew") == "1" ? $"the new house {house} is home (last in its list)" : $"home is still {homeName} (last in its list)", ok, $"last is {(now.Count > 0 ? NameList(now.Skip(now.Count - 1)).FirstOrDefault() : "none")}; list [{string.Join(",", NameList(now))}]");
                    }
                    var m = new Outcome();
                    yield return Until(() => Money(pc) == moneyBefore - price, 10f, m);
                    C(id, who, $"its money fell by the price, {price}", m.Ok, $"{moneyBefore} -> {Money(pc)}");
                    var closed = new Outcome();
                    yield return Until(() => !ScreenOf(pc), 10f, closed);
                    C(id, who, "the screen closed after the buy", closed.Ok, $"{closed.Seconds:F1} s");
                    break;
                }
                case "limit":
                {
                    yield return Until(() => Prompts.Count > promptsBefore, 8f, o);
                    var rec = Prompts.Count > promptsBefore ? Prompts[Prompts.Count - 1] : null;
                    string allows = Get(a, "allows");
                    C(id, who, $"the \"House limit reached\" prompt shows, saying the world allows {allows}",
                        rec != null && rec.Title == "House limit reached" && rec.Text.Contains($"allows {allows}"), rec == null ? "no prompt" : $"'{rec.Title}' / '{rec.Text}'");
                    C(id, who, "the prompt is in this player's view and not another local player's",
                        rec != null && Of(rec, pc) && BasicPrompt(pc)?.IsShowing() == true && LocalPcs().Where(p => p != pc).All(p => BasicPrompt(p)?.IsShowing() != true),
                        rec == null ? "no prompt" : $"for player {(rec.Pc ? rec.Pc.GetLocalPlayerid() + 1 : 0)}; showing here {BasicPrompt(pc)?.IsShowing()}");
                    C(id, who, "no RPC_SERVER_PLAYER_BUY was sent", BuysSent.Count == buysBefore, $"{BuysSent.Count - buysBefore} sent");
                    if (Get(a, "island") != "") C(id, who, $"the island list is unchanged ({Get(a, "island")} houses)", OwnedIn(pc, "WobblyIsland").Count == int.Parse(Get(a, "island")), $"[{string.Join(",", NameList(OwnedIn(pc, "WobblyIsland")))}]");
                    yield return ClickPrompt(pc, 0);
                    yield return Wait(1f);
                    break;
                }
                case "sell":
                {
                    yield return Until(() => Prompts.Count > promptsBefore, 8f, o);
                    var rec = Prompts.Count > promptsBefore ? Prompts[Prompts.Count - 1] : null;
                    C(id, who, "the game's own sell prompt shows (two buttons, not the mod's notice)",
                        rec != null && rec.Buttons == 2 && rec.Title != "House limit reached" && !rec.Text.Contains("this world allows"), rec == null ? "no prompt" : $"'{rec.Title}' / '{rec.Text}' ({rec.Buttons} buttons)");
                    if (rec != null) yield return ClickPrompt(pc, 0);   // the first button is No
                    yield return Wait(1f);
                    break;
                }
                case "told":
                {
                    var t = new Outcome();
                    yield return Until(() => Owned(pc).Contains(h.GetHouseGUID().ToGuid()) || Prompts.Count > promptsBefore || FeedLines(pc).Count > 0, 12f, t);
                    bool arrived = Owned(pc).Contains(h.GetHouseGUID().ToGuid());
                    bool told = Prompts.Count > promptsBefore || FeedLines(pc).Count > 0 || _log.Since(mark).Any(l => l.Contains("[notice]"));
                    C(id, who, $"the house arrives, or the buyer is told why not (S-MH1)", arrived || told,
                        $"arrived {arrived}, prompt {Prompts.Count > promptsBefore}, feed [{Join(FeedLines(pc))}], list [{string.Join(",", NameList(Owned(pc)))}], money {moneyBefore} -> {Money(pc)}");
                    break;
                }
            }
            if (expect != "ok")
            {
                var now = Owned(pc);
                if (expect != "told")
                {
                    C(id, who, "its list is unchanged", now.SequenceEqual(before), $"[{string.Join(",", NameList(now))}]");
                    C(id, who, "its money is unchanged", Money(pc) == moneyBefore, $"{moneyBefore} -> {Money(pc)}");
                }
            }
            detail($"{house}: {expect}, list [{string.Join(",", NameList(Owned(pc)))}], money {Money(pc)}");
            yield return CloseScreen(pc);
            CSnap(pc, new Dictionary<string, string> { ["key"] = key });
        }

        /// <summary>
        /// MH-04, 20, 25: the sign's Buy for a house without the screen, as the game's RPC to the host. expect=granted (a house, the
        /// price paid) or refused (nothing changes; s1=1 also asks that the buyer is told why, S-MH1).
        /// </summary>
        private IEnumerator CDirectBuy(PlayerController pc, int player, Dictionary<string, string> a, Action<string> detail)
        {
            string id = Get(a, "id"), key = Get(a, "key", id), house = a["house"], expect = Get(a, "expect", "refused");
            string who = Who(player);
            BuyHouseSign sign = null;
            yield return Until(() => { sign = SignOf(HouseNamed(house)); return sign && sign.GetBuyableHouse(); }, 40f);
            var h = HouseNamed(house);
            C(id, who, $"the sign of {house} is here", sign && h);
            if (!sign || !h) { Say(key + ":snap", "|-1"); yield break; }
            var before = Owned(pc);
            int moneyBefore = Money(pc), promptsBefore = Prompts.Count, buysBefore = BuysSent.Count, mark = _log.Count, price = h.GetHousePrice();
            sign.Buy(pc);
            C(id, who, "the buy went to the host as RPC_SERVER_PLAYER_BUY", BuysSent.Count == buysBefore + 1, $"{BuysSent.Count - buysBefore} sent");
            var o = new Outcome();
            if (expect == "granted")
            {
                yield return Until(() => Owned(pc).Contains(h.GetHouseGUID().ToGuid()), 15f, o);
                var now = Owned(pc);
                C(id, who, $"{house} arrives in its list", o.Ok, $"{before.Count} -> {now.Count} houses [{string.Join(",", NameList(now))}]");
                var m = new Outcome();
                yield return Until(() => Money(pc) == moneyBefore - price, 10f, m);
                C(id, who, $"its money fell by the price, {price}", m.Ok, $"{moneyBefore} -> {Money(pc)}");
            }
            else
            {
                yield return Wait(6f);
                var now = Owned(pc);
                C(id, who, "its list is unchanged", now.SequenceEqual(before), $"[{string.Join(",", NameList(now))}]");
                C(id, who, "its money is unchanged", Money(pc) == moneyBefore, $"{moneyBefore} -> {Money(pc)}");
                bool told = Prompts.Count > promptsBefore || FeedLines(pc).Count > 0 || _log.Since(mark).Any(l => l.Contains("[notice]"));
                Info($"{id}: after the refusal the client saw a prompt {Prompts.Count > promptsBefore}, feed [{Join(FeedLines(pc))}]");
                if (Get(a, "s1") == "1")
                    C(id, who, "the buyer is told why the house wasn't bought: a prompt, a feed line or a notice (S-MH1)", told,
                        $"prompt {Prompts.Count > promptsBefore}, feed [{Join(FeedLines(pc))}], notice in the log {_log.Since(mark).Any(l => l.Contains("[notice]"))}");
            }
            detail($"{house}: {expect}, list [{string.Join(",", NameList(Owned(pc)))}], money {Money(pc)}");
            CSnap(pc, new Dictionary<string, string> { ["key"] = key });
        }

        /// <summary>MH-06: "Make this my home" on an owned house's sign: that house goes last, the game saves, the "New home" prompt shows.</summary>
        private IEnumerator CHome(PlayerController pc, int player, Dictionary<string, string> a, Action<string> detail)
        {
            string id = Get(a, "id"), key = Get(a, "key", id), house = a["house"];
            string who = Who(player);
            var o = new Outcome();
            yield return EnterSign(pc, house, o);
            C(id, who, $"the sign screen of {house} opens", o.Ok);
            var h = HouseNamed(house);
            if (!o.Ok || !h) yield break;
            var ui = ScreenOf(pc);
            var button = HomeControl(ui);
            C(id, who, "the sign of an owned house that isn't home has the \"Make this my home\" button", button && LabelOf(button) == "Make this my home" && button.interactable,
                button ? $"'{LabelOf(button)}' interactable {button.interactable}" : "none");
            if (!button) yield break;
            int savesBefore = _saves, promptsBefore = Prompts.Count;
            button.onClick.Invoke();
            var list = new Outcome();
            yield return Until(() => { var l = Owned(pc); return l.Count > 0 && l[l.Count - 1] == h.GetHouseGUID().ToGuid(); }, 10f, list);
            C(id, who, $"{house} is last in its list (home)", list.Ok, $"[{string.Join(",", NameList(Owned(pc)))}]");
            var saved = new Outcome();
            yield return Until(() => _saves > savesBefore, 20f, saved);
            C(id, who, "a save ran on this machine", saved.Ok, $"{_saves - savesBefore} saves in {saved.Seconds:F1} s");
            var p = new Outcome();
            yield return Until(() => Prompts.Count > promptsBefore, 8f, p);
            var rec = Prompts.Count > promptsBefore ? Prompts[Prompts.Count - 1] : null;
            C(id, who, "the \"New home\" prompt shows in this player's view", rec != null && rec.Title == "New home" && Of(rec, pc) && BasicPrompt(pc)?.IsShowing() == true,
                rec == null ? "no prompt" : $"'{rec.Title}' for player {(rec.Pc ? rec.Pc.GetLocalPlayerid() + 1 : 0)}");
            if (rec != null) yield return ClickPrompt(pc, 0);
            yield return CloseScreen(pc);
            detail($"list [{string.Join(",", NameList(Owned(pc)))}]");
            CSnap(pc, new Dictionary<string, string> { ["key"] = key });
        }

        /// <summary>MH-10: sells an owned house at its sign (Sell, then the game's confirm).</summary>
        private IEnumerator CSell(PlayerController pc, int player, Dictionary<string, string> a, Action<string> detail)
        {
            string id = Get(a, "id"), key = Get(a, "key", id), house = a["house"];
            string who = Who(player);
            var o = new Outcome();
            yield return EnterSign(pc, house, o);
            C(id, who, $"the sign screen of {house} opens", o.Ok);
            var h = HouseNamed(house);
            if (!o.Ok || !h) yield break;
            var ui = ScreenOf(pc);
            var before = Owned(pc);
            int moneyBefore = Money(pc), sell = h.GetHouseSellPrice(), price = h.GetHousePrice();
            ui.sellButton.onClick.Invoke();
            yield return ClickPrompt(pc, 0, null, 10f);   // the game's confirm: Sell first
            var gone = new Outcome();
            yield return Until(() => !Owned(pc).Contains(h.GetHouseGUID().ToGuid()), 15f, gone);
            var now = Owned(pc);
            C(id, who, $"{house} is gone from its list", gone.Ok, $"[{string.Join(",", NameList(now))}]");
            var m = new Outcome();
            yield return Until(() => Money(pc) == moneyBefore + sell, 10f, m);
            C(id, who, $"its money rose by the sell price, {sell} (half of {price})", m.Ok && sell == price / 2, $"{moneyBefore} -> {Money(pc)}; sell {sell}, price {price}");
            var rest = before.Where(g => g != h.GetHouseGUID().ToGuid()).ToList();
            C(id, who, "the other houses are still in its list, in order", now.SequenceEqual(rest), $"[{string.Join(",", NameList(now))}] expected [{string.Join(",", NameList(rest))}]");
            if (before.Count > 0 && before[before.Count - 1] != h.GetHouseGUID().ToGuid())
                C(id, who, "home is unchanged (the sold house wasn't home)", now.Count > 0 && now[now.Count - 1] == before[before.Count - 1], $"last is {NameList(now.Skip(Math.Max(0, now.Count - 1))).FirstOrDefault()}");
            yield return CloseScreen(pc);
            detail($"list [{string.Join(",", NameList(now))}], money {Money(pc)}");
            CSnap(pc, new Dictionary<string, string> { ["key"] = key });
        }

        // ================================================================== split-screen, saving, leaving

        private IEnumerator CJoinP2(Dictionary<string, string> a)
        {
            string id = Get(a, "id");
            var o = new Outcome();
            yield return JoinLocalPlayer(o);
            C(id, "client", "a second local player joins (split-screen) and has its own viewport", o.Ok && LocalPcs().Count == 2, $"{LocalPcs().Count} local players; {ViewportRects()}");
        }

        private IEnumerator CDropP2(Dictionary<string, string> a)
        {
            yield return DropJoinedPlayers();
            C(Get(a, "id"), "client", "the second local player drops out again", LocalPcs().Count == 1, $"{LocalPcs().Count} local players");
        }

        /// <summary>Saves as the game does on its own (a forced save), and waits for it, so the list on disk is the one in play.</summary>
        private IEnumerator CSave(PlayerController pc, Dictionary<string, string> a)
        {
            int before = _saves;
            yield return Wait(11f);   // a save within 10 s of the last one is skipped
            SaveGameManager.Instance.ForceSaveNextFrame();
            var o = new Outcome();
            yield return Until(() => _saves > before, 20f, o);
            C(Get(a, "id"), "client", "the game saved this machine's list before it left", o.Ok, $"{_saves - before} saves in {o.Seconds:F1} s");
            yield return Wait(3f);
            CSnap(pc, new Dictionary<string, string> { ["key"] = Get(a, "key", "save") });
        }

        /// <summary>MH-07: after the rejoin, the same houses, the limit again, and the character where the chosen home is.</summary>
        private IEnumerator CAfterRejoin(PlayerController pc, Dictionary<string, string> a)
        {
            string id = Get(a, "id");
            var want = Get(a, "owned").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            var o = new Outcome();
            yield return Until(() => NameList(Owned(pc)).Count == want.Count, 20f, o);
            var have = NameList(Owned(pc));
            C(id, "client", $"it owns the same {want.Count} houses after the rejoin, in the same order", have.SequenceEqual(want), $"[{string.Join(",", have)}] expected [{string.Join(",", want)}]");
            string homeName = Get(a, "home");
            var home = HouseNamed(homeName);
            var spawns = home && home.spawnPoints != null ? home.spawnPoints.Where(s => s && s.transform).Select(s => s.transform.position).ToList() : new List<Vector3>();
            float d = spawns.Count == 0 ? float.MaxValue : spawns.Min(s => Vector3.Distance(s, Pos(pc)));
            C(id, "client", $"it spawned at the home it chose, {homeName} (within 15 m of its spawn point)", d < 15f, $"player at {V(Pos(pc))}, {d:F1} m from {spawns.Count} spawn points");
            int want2 = int.Parse(Get(a, "limit", "3"));
            var hl = HouseLimit();
            var l = new Outcome();
            yield return Until(() => hl != null && hl.Value == want2 && LimitActive(), 15f, l);
            C(id, "client", $"HouseLimit arrived again ({want2}) and Limit.Active is true", l.Ok, $"{hl?.Value}, active {LimitActive()}, after {l.Seconds:F1} s");
            CSnap(pc, new Dictionary<string, string> { ["key"] = Get(a, "key", "rejoin") });
        }

        private static int _pre14Money;
        private static List<Guid> _pre14List;

        /// <summary>MH-14: notes what the client has, then sends the buy and returns at once; the host takes the client out the next moment.</summary>
        private IEnumerator CPre14(PlayerController pc, Dictionary<string, string> a)
        {
            string house = a["house"];
            BuyHouseSign sign = null;
            yield return Until(() => { sign = SignOf(HouseNamed(house)); return sign && sign.GetBuyableHouse(); }, 40f);
            if (!sign) { C(Get(a, "id"), "client", $"the sign of {house} is here", false); yield break; }
            _pre14Money = Money(pc); _pre14List = Owned(pc);
            Say("pre14:price", HouseNamed(house).GetHousePrice().ToString());
            sign.Buy(pc);
            Say("pre14:sent", "1");
        }

        private IEnumerator CPost14(PlayerController pc, Dictionary<string, string> a)
        {
            string id = Get(a, "id"), house = a["house"];
            var h = HouseNamed(house);
            yield return Wait(5f);
            bool has = h && Owned(pc).Contains(h.GetHouseGUID().ToGuid());
            int price = h ? h.GetHousePrice() : 0;
            int charged = _pre14Money - Money(pc);
            C(id, "client", "after the rejoin the house and the charge are both there, or neither", has == (charged == price) && (has || charged == 0),
                $"house {has}, charged {charged} of {price} (money {_pre14Money} -> {Money(pc)}), list [{string.Join(",", NameList(Owned(pc)))}] was [{string.Join(",", NameList(_pre14List ?? new List<Guid>()))}]");
            CSnap(pc, new Dictionary<string, string> { ["key"] = "post14" });
        }

        // ================================================================== Space (toolkit 0.4.5 API: only the current pairing runs it)

        /// <summary>The trip's vote: waits for this player's prompt ("X wants to travel") and answers Yes (the first button).</summary>
        private IEnumerator CVote(Dictionary<string, string> a)
        {
            var pc = LocalPc(0);
            var o = new Outcome();
            yield return ClickPrompt(pc, 0, o, 40f);
            C(Get(a, "id", "MH-11"), "client", "the host's trip vote shows and Yes is answered", o.Ok, $"{o.Seconds:F1} s; last prompt '{(Prompts.Count > 0 ? Prompts[Prompts.Count - 1].Title + " / " + Prompts[Prompts.Count - 1].Text : "none")}'");
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static bool KindIs(string kind) => ModWorld.Kind.ToString() == kind;

        private IEnumerator CInSpace(Dictionary<string, string> a)
        {
            string id = Get(a, "id", "MH-11"), kind = Get(a, "kind", "Space");
            var o = new Outcome();
            yield return Until(() => KindIs(kind) && LocalPc(0) && LocalPc(0).GetPlayerCharacter() && Houses().Count > 0, 240f, o);
            C(id, "client", $"this machine is in the {kind} world with a character and its houses", o.Ok, $"{ModWorld.Kind}, scene {SceneManager.GetActiveScene().name}, {Houses().Count} houses, {o.Seconds:F0} s");
            yield return Wait(15f);
            yield return SkipDialogs();
            var hl = HouseLimit();
            C(id, "client", "the world's limit is still here", hl != null && hl.Value == int.Parse(Get(a, "limit", "-4")), $"{hl?.Value}");
        }

        /// <summary>Space has its own money: a local UpdateMoney on this player, as the plan says.</summary>
        private IEnumerator CSpaceMoney(PlayerController pc, Dictionary<string, string> a)
        {
            int want = int.Parse(Get(a, "money", "50000"));
            var emp = pc.GetPlayerControllerEmployment();
            emp.UpdateMoney(want - emp.GetLocalMoney());
            yield return Wait(1f);
            C(Get(a, "id", "MH-11"), "client", $"Space money is set locally to {want}", Money(pc) == want, $"{Money(pc)}");
            CSnap(pc, new Dictionary<string, string> { ["key"] = "spacemoney" });
        }

        // ================================================================== pairing E: the host runs no test (a vanilla host)

        protected override IEnumerator ClientCases()
        {
            var pc = LocalPc(0);
            string id = "MH-23";
            if (!OnIsland(out var where)) { Check("MH-00 client: this machine is on the island in free roam", false, where); yield break; }
            if (Net.HostToolkit == PeerState.Present)
            {
                // A host with the toolkit but without this test: the mod's own state is MH-22's, the rest needs the host's part.
                id = "MH-22";
                if (ModHere()) yield return CPassive(pc, new Dictionary<string, string> { ["id"] = id });
                yield break;
            }
            if (!ModHere()) { Skip($"{id} client: a vanilla host, with this mod's patches in", "Multiple Houses isn't installed or its patches are off here"); yield break; }
            var w = MhWorld();
            C(id, "client", "Net.HostToolkit is Absent (the host has no toolkit)", Net.HostToolkit == PeerState.Absent, $"{Net.HostToolkit}");
            C(id, "client", "the world values are not loaded (IsLoaded false)", w != null && !w.IsLoaded, $"{w?.IsLoaded}");
            C(id, "client", "Limit.Active is false", !LimitActive(), $"{LimitActive()}");
            C(id, "client", "Net.HostHasMod is false", !Net.HostHasMod(ModGuid), $"{Net.HostHasMod(ModGuid)}");
            int cap = MaxCountBeforeAdd(pc);
            C(id, "client", "MaxCountBeforeAdd is int.MaxValue here (it never matters: the host decides)", cap == int.MaxValue, $"{cap}");

            // The vanilla screen and the direct buy need a sign in reach: the host's stage plugin moves this player to one
            // ([Stage] Spots, see the report). A buy with two houses owned is the vanilla host charging for a house it won't record.
            var houses = Houses();
            var near = houses.Select(h => new { h, s = SignOf(h) }).Where(x => x.s && Vector3.Distance(x.s.transform.position, Pos(pc)) < 30f).OrderBy(x => Vector3.Distance(x.s.transform.position, Pos(pc))).FirstOrDefault();
            Info($"{id}: player at {V(Pos(pc))}, owns {Owned(pc).Count}, money {Money(pc)}; nearest sign {(near == null ? "none within 30 m" : near.h.name + " " + V(near.s.transform.position))}");
            if (near == null) { Skip($"{id} client: the screen and the direct buy", "no sign within 30 m: stage this player at a sign with [Stage] Spots on the vanilla host"); yield break; }
            var o = new Outcome();
            yield return EnterSign(pc, near.h.name, o);
            var ui = ScreenOf(pc);
            C(id, "client", "the sign screen opens and is the vanilla one (no home toggle)", o.Ok && !HomeControl(ui), o.Ok ? $"toggle '{LabelOf(HomeControl(ui))}'" : "no screen");
            yield return CloseScreen(pc);
            if (Owned(pc).Count < 2) { Skip($"{id} client: the direct buy with two houses owned", $"this character owns {Owned(pc).Count}; it needs 2 in its save slot"); yield break; }
            var target = houses.Select(h => new { h, s = SignOf(h) }).FirstOrDefault(x => x.s && x.s.GetBuyableHouse() && !Owned(pc).Contains(x.h.GetHouseGUID().ToGuid()));
            if (target == null) { Skip($"{id} client: the direct buy", "no unowned house sign loaded here"); yield break; }
            int money0 = Money(pc), n0 = Owned(pc).Count;
            target.s.Buy(pc);
            yield return Wait(6f);
            // Recorded, not asserted: the vanilla host charges and refuses; this mod can't prevent it on a host without it.
            Info($"{id}: direct buy of {target.h.name} with {n0} owned on a vanilla host: houses {n0} -> {Owned(pc).Count}, money {money0} -> {Money(pc)} (price {target.h.GetHousePrice()})");
            Check($"{id} client: recorded: the vanilla host's answer to a third house (see the log line)", true, $"houses {n0} -> {Owned(pc).Count}, money {money0} -> {Money(pc)}");
        }
    }
}
