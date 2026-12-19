// The host's cases. The host sets each case up (the client's list and money, through the game's own server calls), stands the
// client's player at the sign, asks the client for its part (Step/StepFor) and checks its own side: its copy of the client's list
// and money, the owners the game keeps on each house, the mod's "Refused a house" line.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHNetTest
{
    public partial class NetTest
    {
        private enum Pairing { None, A, B, C, D, F, G }

        private Pairing _pairing;
        private readonly List<string> _hs = new List<string>();   // the houses the cases use, in order
        private int _mark;
        private bool _signOk;
        private string _rList = "";
        private int _rMoney = -1;

        // ================================================================== before the client joins (late join)

        protected override IEnumerator HostBeforeJoin()
        {
            if (!ModHere()) yield break;
            var w = MhWorld();
            yield return Until(() => w != null && w.IsLoaded, 30f);
            var hl = HouseLimit();
            if (hl != null) hl.Value = 3;
            C("MH-01", "host", "the host sets the limit to 3 before the client joins", hl != null && hl.Value == 3 && LimitActive(), $"limit {hl?.Value}, Limit.Active {LimitActive()}");
            yield return ClearHostHouses();
        }

        // ================================================================== what is installed where

        private Pairing DetectPairing(out string why)
        {
            bool here = ModHere();
            var peer = RemotePlayer?.Peer;
            if (!HasPartner)
            {
                why = $"the client runs no test ({(peer == null ? "no toolkit answered from it" : "it has the toolkit")})";
                return here ? Pairing.C : Pairing.None;
            }
            bool theirs = peer != null && peer.HasMod(ModGuid);
            string theirVer = "";
            if (theirs && peer.ModVersions.TryGetValue(ModGuid, out var v)) theirVer = v ?? "";
            why = $"here {(here ? ModVersion.ToString() : "no Multiple Houses")}, client {(theirs ? theirVer : "no Multiple Houses")}";
            if (here && theirs)
            {
                if (ModVersion < new Version(1, 0, 2)) return Pairing.G;
                if (theirVer.StartsWith("1.0.1")) return Pairing.F;
                return Pairing.A;
            }
            if (here) return Pairing.B;
            if (theirs) return Pairing.D;
            return Pairing.None;
        }

        /// <summary>The check id: MH-02 as itself in A, as the old-client pairing's case in F and G.</summary>
        private string Id(string id)
        {
            string n = id.Substring(3);
            return _pairing == Pairing.F ? "MH-24/" + n : _pairing == Pairing.G ? "MH-25/" + n : id;
        }

        protected override IEnumerator HostCases()
        {
            _pairing = DetectPairing(out var why);
            Info($"MH-00: pairing {_pairing} ({why}); ModdingToolkit {ToolkitVersionText}");
            C("MH-00", "host", $"this run is a pairing the test knows ({_pairing})", _pairing != Pairing.None, why);
            if (_pairing == Pairing.None) yield break;
            if (!OnIsland(out var where))
            {
                C("MH-00", "host", "this machine is on the island in free roam, where the island cases run", false, where + "; the island cases are skipped");
                yield break;
            }
            if (HasPartner) yield return RefreshClientPlayers();

            int need = _pairing == Pairing.A ? 7 : _pairing == Pairing.F || _pairing == Pairing.G ? 4 : _pairing == Pairing.B ? 4 : _pairing == Pairing.D ? 2 : 3;
            if (_pairing != Pairing.D) yield return ClearHostHouses();
            yield return Guard("MH-00 setup", PickHouses(need, _hs), 600f);
            C("MH-00", "host", $"{need} houses with the standard sign screen are found", _hs.Count >= need, string.Join(", ", _hs));
            if (_hs.Count < need) yield break;

            switch (_pairing)
            {
                case Pairing.A:
                    yield return Guard("MH-01", Mh01(), 150f);
                    yield return Guard("MH-02", Mh02(), 600f);
                    yield return Guard("MH-03", Mh03(), 300f);
                    yield return Guard("MH-04", Mh04(), 300f);
                    yield return Guard("MH-05", Mh05(), 600f);
                    yield return Guard("MH-06", Mh06(), 300f);
                    yield return Guard("MH-07 and MH-12", Mh07(), 900f);
                    yield return Guard("MH-08", Mh08(), 1200f);
                    yield return Guard("MH-09", Mh09(), 600f);
                    yield return Guard("MH-10", Mh10(), 300f);
                    yield return Guard("MH-13", Mh13(), 300f);
                    yield return Guard("MH-14", Mh14(), 900f);
                    yield return Guard("MH-11", Mh11(), 1500f);
                    yield return Guard("MH-11 return to the island", Mh11Back(), 1500f);
                    break;
                case Pairing.F:
                    yield return Guard("MH-24", OldPair(false), 900f);
                    break;
                case Pairing.G:
                    yield return Guard("MH-25", OldPair(true), 900f);
                    break;
                case Pairing.B: yield return Guard("MH-20", Mh20(), 600f); break;
                case Pairing.C: yield return Guard("MH-21", Mh21(), 600f); break;
                case Pairing.D: yield return Guard("MH-22", Mh22(), 300f); break;
            }
            yield return SetLimit(3);
        }

        // ================================================================== helpers

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static bool OnIsland(out string where)
        {
            where = $"world {ModWorld.Kind}, free roam {ModWorld.IsFreeRoam}, scene {SceneManager.GetActiveScene().name}";
            return ModWorld.Kind == WorldKind.Island && ModWorld.IsFreeRoam;
        }

        private static IEnumerator SetLimit(int v)
        {
            if (!ModLoaded) yield break;
            var hl = HouseLimit();
            if (hl != null) hl.Value = v;
            yield return Wait(0.5f);
        }

        /// <summary>Stands the client's player at the house's sign and has it run one step there; reads its report.</summary>
        private IEnumerator DoStep(string verb, string id, int player, string key, string house, string extra, float timeout = 180f)
        {
            var o = new Outcome();
            yield return ToSign(player, house, o);
            _signOk = o.Ok;
            C(id, "host", $"the client's player {player + 1} stands at {house}'s sign", o.Ok);
            if (!o.Ok) yield break;
            _mark = _log.Count;
            yield return StepFor(player, $"{verb} {key}", $"id={id};key={key};house={house};{extra}", timeout);
            var rep = Snap(key);
            yield return rep;
            _rList = _lastList; _rMoney = _lastMoney;
        }

        private string _lastList = "";
        private int _lastMoney = -1;

        /// <summary>Host: waits for the client's snapshot under the key and leaves its list and money in _lastList and _lastMoney.</summary>
        private IEnumerator Snap(string key)
        {
            yield return WaitReport(key + ":snap", null, 10f);
            var p = Report(key + ":snap").Split('|');
            _lastList = p.Length > 0 ? p[0] : "";
            _lastMoney = p.Length > 1 && int.TryParse(p[1], out var m) ? m : -1;
        }

        private bool Refused(int since) => _log.Since(since).Any(l => l.Contains("Refused a house"));

        private static string HostList(int player) => string.Join(",", NameList(Owned(RemotePc(player))));

        private static string LastOf(string list) => list.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";

        /// <summary>Host: waits for its own copy of a player's list to hold the house.</summary>
        private static IEnumerator CopyHas(int player, string house, Outcome o)
        {
            var h = HouseNamed(house);
            yield return Until(() => h && Owned(RemotePc(player)).Contains(h.GetHouseGUID().ToGuid()), 12f, o);
        }

        // ================================================================== MH-01 .. MH-14, pairing A

        private IEnumerator Mh01()
        {
            const string id = "MH-01";
            var peer = RemotePlayer?.Peer;
            C(id, "host", "Peer.HasMod(cwan.multiplehouses) is true for the client's player", peer != null && peer.HasMod(ModGuid), peer == null ? "no peer" : string.Join(", ", peer.ModVersions.Select(kv => kv.Key + " " + kv.Value)));
            var hl = HouseLimit();
            C(id, "host", "the host's HouseLimit is 3 and Limit.Active is true", hl != null && hl.Value == 3 && LimitActive(), $"{hl?.Value}, {LimitActive()}");
            yield return Step("limit", $"id={id};limit=3", 60f);
        }

        private IEnumerator Mh02()
        {
            string id = Id("MH-02");
            yield return SetLimit(3);
            yield return Step("limit", $"id={id};limit=3", 60f);
            yield return Prepare(id, 0, new[] { _hs[0] });
            for (int i = 1; i <= 2; i++)
            {
                yield return DoStep("buy", id, 0, $"mh02-{i}", _hs[i], $"toggle=0;expect=ok;home={_hs[0]};count={i + 1}");
                if (!_signOk) yield break;
                var pc = RemotePc(0); var h = HouseNamed(_hs[i]);
                var o = new Outcome();
                yield return CopyHas(0, _hs[i], o);
                C(id, "host", $"its copy of the client's list has {i + 1} houses after buy {i}", o.Ok && Owned(pc).Count == i + 1, $"[{HostList(0)}] after {o.Seconds:F1} s");
                C(id, "host", $"BuyableHouse.owners of {_hs[i]} includes the client's controller", OwnersOf(h).Contains(pc), $"{OwnersOf(h).Count} owners");
                C(id, "host", "no 'Refused a house' line while the client bought", !Refused(_mark));
            }
        }

        private IEnumerator Mh03()
        {
            string id = Id("MH-03");
            yield return SetLimit(3);
            yield return Prepare(id, 0, new[] { _hs[0], _hs[1], _hs[2] });
            int moneyBefore = Money(RemotePc(0));
            yield return DoStep("buy", id, 0, "mh03", _hs[3], "expect=limit;allows=3");
            if (!_signOk) yield break;
            C(id, "host", "no 'Refused a house' line: the client's screen stopped the buy, nothing reached the host", !Refused(_mark));
            C(id, "host", "its copy of the client's list still has 3 houses", Owned(RemotePc(0)).Count == 3, $"[{HostList(0)}]");
            C(id, "host", "its copy of the client's money is unchanged", Money(RemotePc(0)) == moneyBefore, $"{moneyBefore} -> {Money(RemotePc(0))}");
        }

        private IEnumerator Mh04()
        {
            string id = Id("MH-04");
            yield return SetLimit(3);
            yield return Prepare(id, 0, new[] { _hs[0], _hs[1], _hs[2] });
            int moneyBefore = Money(RemotePc(0));
            // The buy RPC with no screen in front of it: what a client whose limit differs from the host's would send (S-MH1).
            yield return DoStep("directbuy", id, 0, "mh04", _hs[3], "expect=refused;s1=1");
            if (!_signOk) yield break;
            var o = new Outcome();
            yield return Until(() => Refused(_mark), 5f, o);
            C(id, "host", "'Refused a house' is logged", o.Ok, $"{_log.Since(_mark).Count(l => l.Contains("Refused"))} lines");
            C(id, "host", "its copy of the client's money is unchanged", Money(RemotePc(0)) == moneyBefore, $"{moneyBefore} -> {Money(RemotePc(0))}");
            C(id, "host", "its copy of the client's list still has 3 houses", Owned(RemotePc(0)).Count == 3, $"[{HostList(0)}]");
        }

        private IEnumerator Mh05()
        {
            const string id = "MH-05";
            yield return SetLimit(3);
            yield return Prepare(id, 0, new[] { _hs[0] });
            // Toggle at Yes: the new house is home on both machines.
            yield return DoStep("buy", id, 0, "mh05-yes", _hs[1], $"toggle=1;expect=ok;homeNew=1;count=2");
            if (!_signOk) yield break;
            var o = new Outcome();
            yield return CopyHas(0, _hs[1], o);
            C(id, "host", "with the toggle at Yes, its copy's home (last entry) is the new house, the client's home too",
                LastOf(HostList(0)) == _hs[1] && LastOf(_rList) == _hs[1], $"host [{HostList(0)}], client [{_rList}]");
            // Toggle at No: the client keeps its old home; the host's copy has the newest house last.
            yield return DoStep("buy", id, 0, "mh05-no", _hs[2], $"toggle=0;expect=ok;home={_hs[1]};count=3");
            o = new Outcome();
            yield return CopyHas(0, _hs[2], o);
            string hostHome = LastOf(HostList(0)), clientHome = LastOf(_rList);
            C(id, "host", "with the toggle at No, its copy's home (last entry) is the client's home (S-MH2: it is the newest house)", hostHome == clientHome && clientHome == _hs[1],
                $"host copy [{HostList(0)}], client [{_rList}]");
            Info($"MH-05: record for MH-15 (pet bed): the host's GetLastHouseBrought for the client is '{hostHome}', the client's own is '{clientHome}'");
        }

        private IEnumerator Mh06()
        {
            const string id = "MH-06";
            yield return SetLimit(3);
            yield return Prepare(id, 0, new[] { _hs[0], _hs[2], _hs[1] });   // home is _hs[1]
            int hostSaves = _saves;
            yield return DoStep("home", id, 0, "mh06", _hs[0], "");
            if (!_signOk) yield break;
            Info($"MH-06: after \"Make this my home\" the host's copy is [{HostList(0)}], the client's [{_rList}] (the host's isn't reordered, by design)");
            C(id, "host", "no save of its own was triggered while the client set its home (an autosave in the window would show here)", _saves == hostSaves, $"{_saves - hostSaves} saves");
        }

        /// <summary>MH-07 (leave and rejoin, saves) with MH-12 (the host stands inside a house when its only owner leaves).</summary>
        private IEnumerator Mh07()
        {
            const string id = "MH-07", id12 = "MH-12";
            yield return SetLimit(3);
            // After MH-06: [_hs[2], _hs[1], _hs[0]], home _hs[0]. Set it up again so this case stands alone.
            yield return Prepare(id, 0, new[] { _hs[2], _hs[1], _hs[0] });
            yield return StepFor(0, "save", $"id={id};key=mh07-save", 80f);
            var names = new[] { _hs[2], _hs[1], _hs[0] };
            var hs = names.Select(HouseNamed).ToList();
            C(id, "host", "the three houses are owned by the client's controller before it leaves", hs.All(h => OwnersOf(h).Contains(RemotePc(0))), string.Join(", ", hs.Select(h => h ? h.name + ":" + OwnersOf(h).Count : "?")));

            // MH-12: the host stands inside _hs[1]'s volume.
            var inside = HouseNamed(_hs[1]);
            var detect = inside ? inside.GetComponentInChildren<BuyableHousePropDetect>(true) : null;
            var col = detect ? detect.GetComponent<Collider>() : null;
            var hostChar = LocalPc(0)?.GetPlayerCharacter();
            bool standing = false;
            if (col && hostChar)
            {
                var c = col.bounds.center;
                var p = Physics.Raycast(c, Vector3.down, out var hit, col.bounds.extents.y + 2f, ~0, QueryTriggerInteraction.Ignore) ? hit.point + Vector3.up : c;
                hostChar.SetPlayerPositionAndRotation(p, Quaternion.identity, true);
                var s = new Outcome();
                yield return Until(() => detect.playerCharacters.Contains(hostChar), 10f, s);
                standing = s.Ok;
            }
            C(id12, "host", $"the host's character stands inside {_hs[1]}'s volume before the client leaves", standing, col ? $"bounds {col.bounds.center} {col.bounds.size}" : "no volume");

            var rejoin = new Outcome();
            yield return ClientRejoin(rejoin, 35f, () => WhileAway(id, id12, hs, detect, hostChar, standing));
            C(id, "host", "the client leaves and comes back (same process)", rejoin.Ok, $"{rejoin.Seconds:F0} s");
            if (!rejoin.Ok) yield break;
            yield return StepFor(0, "after-rejoin", $"id={id};key=mh07-back;owned={string.Join(",", names)};home={_hs[0]};limit=3", 120f);
            var o = new Outcome();
            yield return Until(() => HostList(0) == string.Join(",", names), 20f, o);
            C(id, "host", "its copy of the rejoined client's list is the same 3 houses, in the same order", o.Ok, $"[{HostList(0)}]");
            C(id, "host", "the rejoined client's controller owns the houses again", hs.All(h => OwnersOf(h).Contains(RemotePc(0))), string.Join(", ", hs.Select(h => h ? h.name + ":" + OwnersOf(h).Count : "?")));
        }

        private IEnumerator WhileAway(string id, string id12, List<BuyableHouse> hs, BuyableHousePropDetect detect, PlayerCharacter hostChar, bool standing)
        {
            var o = new Outcome();
            yield return Until(() => hs.All(h => OwnersOf(h).Count == 0), 10f, o);
            C(id, "host", "after the leave the client's houses are owned by no live controller", o.Ok, string.Join(", ", hs.Select(h => h ? h.name + ":" + OwnersOf(h).Count : "?")));
            bool locked = hs.All(h => h && h.propDetect && h.propDetect.bLocked);
            C(id, "host", "houses nobody else owns are locked", locked, string.Join(", ", hs.Select(h => h ? h.name + ":" + (h.propDetect ? h.propDetect.bLocked.ToString() : "?") : "?")));
            if (standing)
            {
                var r = new Outcome();
                yield return Until(() => hostChar && !detect.playerCharacters.Contains(hostChar), 15f, r);
                C(id12, "host", "the host's player is respawned outside the house when it locks (vanilla behaviour)", r.Ok, $"after {r.Seconds:F1} s, at {V(hostChar ? hostChar.GetPlayerPosition() : Vector3.zero)}");
                C(id12, "host", $"{_hs[1]} locks, nobody else owns it", detect && detect.bLocked, $"bLocked {(detect ? detect.bLocked.ToString() : "?")}");
            }
        }

        private IEnumerator Mh08()
        {
            const string id = "MH-08";
            yield return SetLimit(3);
            yield return Prepare(id, 0, new[] { _hs[0], _hs[1], _hs[2] });
            yield return Step("joinp2", $"id={id}", 240f);
            var rc = new Outcome();
            yield return RefreshClientPlayers(rc);
            C(id, "host", "the client has two local players, both with controllers here", ClientPlayers.Count == 2 && rc.Ok, $"{ClientPlayers.Count}");
            if (ClientPlayers.Count < 2) yield break;
            var p1 = RemotePc(0); var p2 = RemotePc(1);
            C(id, "host", "Net.PlayerFor(P2).HasMod is true, through the same peer as player 1", Net.PlayerFor(p2)?.HasMod(ModGuid) == true && Net.PlayerFor(p2)?.Peer == Net.PlayerFor(p1)?.Peer,
                $"P2 {Net.PlayerFor(p2)?.HasMod(ModGuid)}, peers {Net.PlayerFor(p2)?.Peer} / {Net.PlayerFor(p1)?.Peer}");
            yield return Prepare(id, 1, new string[0]);
            for (int i = 1; i <= 3; i++)
            {
                string house = _hs[3 + i];
                yield return DoStep("buy", id, 1, $"mh08-p2-{i}", house, i == 1 ? "toggle=0;expect=ok;count=1" : $"toggle=0;expect=ok;home={_hs[4]};count={i}");
                if (!_signOk) break;
                var o = new Outcome();
                yield return CopyHas(1, house, o);
                C(id, "host", $"its copy of P2's list has {i} houses after P2's buy {i}", o.Ok && Owned(p2).Count == i, $"[{HostList(1)}]");
            }
            yield return DoStep("buy", id, 1, "mh08-p2-4", _hs[3], "expect=limit;allows=3");
            C(id, "host", "separate copies per controller: P1's has 3 (its own), P2's has 3 (its own)", Owned(p1).Count == 3 && Owned(p2).Count == 3 && !Owned(p1).Contains(HouseNamed(_hs[4]).GetHouseGUID().ToGuid()),
                $"P1 [{HostList(0)}], P2 [{HostList(1)}]");
            C(id, "host", "no 'Refused a house' line for P2's buys", !Refused(_mark));
            yield return StepFor(0, "snap", "key=mh08-p1", 40f);
            yield return Snap("mh08-p1");
            C(id, "host", "player 1's list on the client is unchanged by P2's buys", _lastList == string.Join(",", new[] { _hs[0], _hs[1], _hs[2] }), $"[{_lastList}]");
            yield return Step("dropp2", $"id={id}", 120f);
            yield return RefreshClientPlayers();
        }

        private IEnumerator Mh09()
        {
            string id = "MH-09";
            yield return SetLimit(3);
            yield return Prepare(id, 0, new[] { _hs[0], _hs[1], _hs[2] });
            yield return SetLimit(2);
            yield return Step("limit", $"id={id};limit=2", 60f);
            yield return DoStep("buy", id, 0, "mh09-two", _hs[3], "expect=limit;allows=2");
            if (!_signOk) yield break;
            C(id, "host", "its copy of the client's list is still 3 (the client keeps what it has)", Owned(RemotePc(0)).Count == 3, $"[{HostList(0)}]");
            yield return SetLimit(0);
            yield return Step("limit", $"id={id};limit=0", 60f);
            yield return DoStep("buy", id, 0, "mh09-none", _hs[3], $"toggle=0;expect=ok;home={_hs[2]};count=4");
            var o = new Outcome();
            yield return CopyHas(0, _hs[3], o);
            C(id, "host", "with no limit the fourth house is in its copy", o.Ok && Owned(RemotePc(0)).Count == 4, $"[{HostList(0)}]");
            C(id, "host", "no 'Refused a house' line with no limit", !Refused(_mark));
            yield return SetLimit(3);
        }

        private IEnumerator Mh10()
        {
            const string id = "MH-10";
            yield return SetLimit(3);
            yield return Prepare(id, 0, new[] { _hs[0], _hs[1], _hs[2] });
            yield return DoStep("sell", id, 0, "mh10", _hs[1], "");
            if (!_signOk) yield break;
            var pc = RemotePc(0);
            var gone = new Outcome();
            yield return Until(() => !Owned(pc).Contains(HouseNamed(_hs[1]).GetHouseGUID().ToGuid()), 12f, gone);
            C(id, "host", $"{_hs[1]} is gone from its copy of the client's list", gone.Ok, $"[{HostList(0)}]");
            C(id, "host", $"the client's controller no longer owns {_hs[1]}", !OwnersOf(HouseNamed(_hs[1])).Contains(pc), $"{OwnersOf(HouseNamed(_hs[1])).Count} owners");
            C(id, "host", "the other houses are still owned by the client's controller", OwnersOf(HouseNamed(_hs[0])).Contains(pc) && OwnersOf(HouseNamed(_hs[2])).Contains(pc), $"[{HostList(0)}]");
            C(id, "host", "its copy of the client's list has the other two, home unchanged", HostList(0) == $"{_hs[0]},{_hs[2]}", $"[{HostList(0)}]");
        }

        /// <summary>
        /// MH-13, simulated: the kit's rejoin is slow, so the window "the host has the client's hello less than a moment" can't be hit.
        /// Here the host hides the client's mod entry (what it knows before the hello) while the client buys within the limit.
        /// </summary>
        private IEnumerator Mh13()
        {
            const string id = "MH-13";
            yield return SetLimit(3);
            yield return Prepare(id, 0, new[] { _hs[0], _hs[1] });
            var peer = RemotePlayer?.Peer;
            var mods = peer == null ? null : (Dictionary<string, string>)typeof(ModPeer).GetField("Mods", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(peer);
            if (mods == null || !mods.TryGetValue(ModGuid, out var ver)) { C(id, "host", "the client's mod entry can be hidden on the host's peer record (simulating the hello not yet in)", false, "no Mods dictionary or entry"); yield break; }
            try
            {
                mods.Remove(ModGuid);
                C(id, "host", "while the entry is hidden the host treats the client as vanilla: MaxCountBeforeAdd is 1", MaxCountBeforeAdd(RemotePc(0)) == 1, $"{MaxCountBeforeAdd(RemotePc(0))}");
                yield return DoStep("buy", id, 0, "mh13", _hs[2], "toggle=0;expect=told");
                C(id, "host", "'Refused a house' is logged for the client's buy (S-MH1)", Refused(_mark), $"{_log.Since(_mark).Count(l => l.Contains("Refused"))} lines");
                C(id, "host", "its copy of the client's list is unchanged (2 houses)", Owned(RemotePc(0)).Count == 2, $"[{HostList(0)}]");
            }
            finally { mods[ModGuid] = ver; }
        }

        private IEnumerator Mh14()
        {
            const string id = "MH-14";
            yield return SetLimit(3);
            yield return Prepare(id, 0, new[] { _hs[0] });
            var o = new Outcome();
            yield return ToSign(0, _hs[1], o);
            C(id, "host", $"the client's player stands at {_hs[1]}'s sign", o.Ok);
            if (!o.Ok) yield break;
            yield return StepFor(0, "pre14", $"id={id};house={_hs[1]}", 120f);
            var rejoin = new Outcome();
            yield return ClientRejoin(rejoin, 10f);
            C(id, "host", "the client left right after sending the buy and came back", rejoin.Ok, $"{rejoin.Seconds:F0} s");
            if (!rejoin.Ok) yield break;
            yield return StepFor(0, "post14", $"id={id};house={_hs[1]}", 120f);
            yield return Snap("post14");
            var pc = RemotePc(0);
            C(id, "host", "the host's copy of the client agrees with the client after the rejoin", HostList(0) == _lastList, $"host [{HostList(0)}], client [{_lastList}], host money {Money(pc)}, client {_lastMoney}");
        }

        // ================================================================== pairings F and G: an old release on one side

        private IEnumerator OldPair(bool withDirect)
        {
            // F (host 1.0.2, client 1.0.1): MH-02 and MH-03. G (host 1.0.1, client 1.0.2): MH-02, MH-03 and MH-04.
            yield return Mh02();
            yield return Mh03();
            if (withDirect) yield return Mh04();
        }

        // ================================================================== pairing B: the client has the toolkit but not the mod

        private IEnumerator Mh20()
        {
            const string id = "MH-20";
            yield return SetLimit(3);
            var peer = RemotePlayer?.Peer;
            C(id, "host", "the client's peer does not list cwan.multiplehouses", peer != null && !peer.HasMod(ModGuid), peer == null ? "no peer" : string.Join(", ", peer.ModVersions.Keys));
            yield return Prepare(id, 0, new[] { _hs[0] });
            yield return DoStep("directbuy", id, 0, "mh20-2", _hs[1], "expect=granted");
            if (!_signOk) yield break;
            var o = new Outcome();
            yield return CopyHas(0, _hs[1], o);
            C(id, "host", "the vanilla cap lets the client's second house in (its copy has 2)", o.Ok && Owned(RemotePc(0)).Count == 2, $"[{HostList(0)}]");
            int moneyBefore = Money(RemotePc(0));
            yield return DoStep("directbuy", id, 0, "mh20-3", _hs[2], "expect=refused;s1=0");
            var r = new Outcome();
            yield return Until(() => Refused(_mark), 5f, r);
            C(id, "host", "'Refused a house' is logged for the third", r.Ok);
            int cap = MaxCountBeforeAdd(RemotePc(0));
            C(id, "host", "MaxCountBeforeAdd for this buyer is 1 (the limit 3 applies only to buyers with the mod)", cap == 1, $"{cap}");
            C(id, "host", "its copy of the client's money is unchanged by the refused buy", Money(RemotePc(0)) == moneyBefore, $"{moneyBefore} -> {Money(RemotePc(0))}");
            C(id, "host", "its copy of the client's list has 2", Owned(RemotePc(0)).Count == 2, $"[{HostList(0)}]");
            yield return DoStep("buy", id, 0, "mh20-screen", _hs[3], "expect=sell");
        }

        // ================================================================== pairing D: the host has the toolkit but not the mod

        private IEnumerator Mh22()
        {
            const string id = "MH-22";
            C(id, "host", "this machine has no Multiple Houses", !ModLoaded);
            yield return Prepare(id, 0, new[] { _hs[0] });
            yield return Step("passive", $"id={id}", 60f);
            yield return DoStep("buy", id, 0, "mh22", _hs[1], "expect=sell");
            if (!_signOk) yield break;
            C(id, "host", "its copy of the client's list is still 1 house (vanilla sell prompt answered No)", Owned(RemotePc(0)).Count == 1, $"[{HostList(0)}]");
        }

        // ================================================================== pairing C: a vanilla client (no test on it)

        private IEnumerator Mh21()
        {
            const string id = "MH-21";
            var rpc = RemotePc(0);
            C(id, "host", "a client is in, with no test and no Multiple Houses (a vanilla game)", rpc != null && RemotePlayer?.Peer == null, $"{RemotePlayer}");
            if (!rpc) yield break;
            yield return SetLimit(3);
            // Seed one house on the vanilla client's controller with the game's own server call, then buy through the sign's server path:
            // the call the vanilla client's buy screen would make (RPC_SERVER_PLAYER_BUY ends in the same Buy).
            yield return Prepare(id, 0, new[] { _hs[0] });
            for (int i = 1; i <= 2; i++)
            {
                var o = new Outcome();
                yield return ToSign(0, _hs[i], o);
                C(id, "host", $"the vanilla client's player stands at {_hs[i]}'s sign", o.Ok);
                var h = HouseNamed(_hs[i]); var sign = SignOf(h);
                int moneyBefore = Money(rpc), count = Owned(rpc).Count, mark = _log.Count;
                if (sign) sign.Buy(rpc);
                yield return Wait(4f);
                if (i == 1)
                {
                    C(id, "host", "the second house is granted (vanilla allows two): its copy has 2", Owned(rpc).Count == 2, $"[{HostList(0)}]");
                    C(id, "host", $"its copy of the client's money fell by the price, {h.GetHousePrice()}", Money(rpc) == moneyBefore - h.GetHousePrice(), $"{moneyBefore} -> {Money(rpc)}");
                }
                else
                {
                    C(id, "host", "'Refused a house' is logged for the third", Refused(mark), $"{_log.Since(mark).Count(l => l.Contains("Refused"))} lines");
                    C(id, "host", "its copy of the client's money is unchanged by the refused buy", Money(rpc) == moneyBefore, $"{moneyBefore} -> {Money(rpc)}");
                    C(id, "host", "its copy of the client's list has 2", Owned(rpc).Count == 2, $"[{HostList(0)}]");
                }
            }
            Info("MH-21: on the vanilla client, grep its log for '[selftest] observe: money' and 'observe: houses': the balance must fall once (the second house) and not for the third. A hand buy on the vanilla client is the human part.");
        }
    }
}
