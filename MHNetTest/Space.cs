// MH-11 (pairing A, last): both players travel to Space through the game's own vote (ModWorld.Travel on the host, the host
// answers its own prompt, the client votes Yes), buy Space houses against Space's share of a 4-player split, and come back.
// Uses ModWorld.Travel (toolkit 0.4.5): only the current pairing runs it. Both characters need Space training.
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
        private IEnumerator Travel(string id, WorldKind to)
        {
            var hostP = Net.LocalPlayers.FirstOrDefault(p => p.LocalIndex == 0);
            var r = ModWorld.Travel(hostP, to);
            C(id, "host", $"the host starts the trip to {to} (the game's own Yes/No)", r == ModTravelResult.Started, $"{r}");
            if (r != ModTravelResult.Started) yield break;
            var yes = new Outcome();
            yield return ClickPrompt(LocalPc(0), 0, yes, 20f);   // the first button is Yes
            C(id, "host", "the host answers its own prompt Yes", yes.Ok, $"{yes.Seconds:F1} s");
            yield return StepFor(0, "vote", $"id={id}", 120f);
            var o = new Outcome();
            yield return Until(() => ModWorld.Kind == to && LocalPc(0) && LocalPc(0).GetPlayerCharacter(), 300f, o);
            C(id, "host", $"the host is in {to} after the vote", o.Ok, $"{ModWorld.Kind}, {o.Seconds:F0} s");
            if (!o.Ok) yield break;
            yield return StepFor(0, "inspace", $"id={id};kind={to};limit=-4", 400f);
            yield return Wait(10f);
            yield return RefreshClientPlayers();
        }

        private IEnumerator Mh11()
        {
            const string id = "MH-11";
            // 4 players: Space's 10 houses give 2 each, the island's 23 give 5.
            yield return SetLimit(-4);
            yield return Step("limit", $"id={id};limit=-4", 60f);
            yield return Prepare(id, 0, new[] { _hs[0], _hs[1], _hs[2] });
            var island = HostList(0);

            yield return Travel(id, WorldKind.Space);
            if (ModWorld.Kind != WorldKind.Space) yield break;
            C(id, "host", "the limit in Space is Space's own share (10 houses / 4 = 2)", AreaLimit() == 2, $"{AreaLimit()}");
            var spaceHouses = new List<string>();
            yield return PickHouses(3, spaceHouses, false);
            C(id, "host", "three Space houses with signs are found", spaceHouses.Count == 3, string.Join(", ", spaceHouses));
            if (spaceHouses.Count < 3) { yield return Travel(id, WorldKind.Island); yield break; }
            yield return Prepare(id, 0, new string[0]);
            yield return StepFor(0, "spacemoney", $"id={id};money=50000", 60f);   // Space has its own money: a local UpdateMoney on the client

            yield return DoStep("buy", id, 0, "mh11-1", spaceHouses[0], $"toggle=0;expect=ok;count=1");
            yield return DoStep("buy", id, 0, "mh11-2", spaceHouses[1], $"toggle=0;expect=ok;home={spaceHouses[0]};count=2");
            yield return DoStep("buy", id, 0, "mh11-3", spaceHouses[2], $"expect=limit;allows=2;island=3");
            var pc = RemotePc(0);
            var inSpace = pc == null ? new List<Guid>() : OwnedIn(pc, "Space");
            C(id, "host", "its copy has the Space houses under the scene name \"Space\"", inSpace.Count == 2, $"Space [{string.Join(",", NameList(inSpace))}]");
            C(id, "host", "its copy of the island list is unchanged", pc != null && OwnedIn(pc, "WobblyIsland").Count == 3, $"island [{string.Join(",", NameList(OwnedIn(pc, "WobblyIsland")))}] was [{island}]");

            yield return Travel(id, WorldKind.Island);
            if (ModWorld.Kind == WorldKind.Island)
            {
                yield return SetLimit(3);
                pc = RemotePc(0);
                C(id, "host", "back on the island its copy of the client's list is the three houses from before", pc != null && HostList(0) == island, $"[{(pc ? HostList(0) : "no player")}] was [{island}]");
            }
        }

        /// <summary>After MH-11: both machines must be on the island again. Retries the trip back (fresh host player each time), fails loudly otherwise.</summary>
        private IEnumerator Mh11Back()
        {
            const string id = "MH-11 return";
            bool back = false;
            for (int attempt = 1; attempt <= 3 && !back; attempt++)
            {
                if (ModWorld.Kind == WorldKind.Island) { yield return Wait(5f); }
                else yield return Travel(id, WorldKind.Island);   // Travel looks the host's local player up again each time
                if (ModWorld.Kind != WorldKind.Island) { Info($"MH-11: attempt {attempt}: the host is still in {ModWorld.Kind}"); yield return Wait(10f); continue; }
                yield return StepFor(0, "inspace", $"id={id};kind=Island;limit=-4", 400f);
                var o = new Outcome();
                yield return Until(() => ModWorld.Kind == WorldKind.Island && LocalPc(0) && LocalPc(0).GetPlayerCharacter(), 30f, o);
                back = o.Ok;
            }
            C(id, "host", "both machines are back on the island", back && ModWorld.Kind == WorldKind.Island, $"host {ModWorld.Kind}");
            if (back) { yield return SetLimit(3); yield return RefreshClientPlayers(); }
        }
    }
}