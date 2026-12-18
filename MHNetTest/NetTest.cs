// MHNetTest: Multiple Houses between two machines, on the testing kit's network mode (one hosts, one joins by IP over the
// game's direct-IP transport). Never released. The cases are the plan's MH-xx (scratch/toolkit-work/net-test-plan.md, section 4).
//
// One DLL serves every pairing. It reaches the mod only by name (reflection), so it loads with no Multiple Houses at all
// (pairings B, D, E, and the toolkit-only side) and beside Multiple Houses 1.0.1 on toolkit 0.4.4 (F, G): only toolkit API
// 0.4.4 already has is used outside the Space section. What the host runs depends on what is installed where:
//   A  both sides have Multiple Houses 1.0.2                 MH-01..10, 13, 14 (MH-07 with MH-12), MH-11 (Space)
//   B  host has it, the client has the test but not the mod  MH-20
//   C  host has it, the client runs no test (vanilla)        MH-21 (the host's half; the client's log is the observer)
//   D  host has the test but not the mod, the client has it  MH-22
//   E  host runs no test (vanilla), the client has the mod   MH-23 (the client's ClientCases)
//   F  host 1.0.2, client 1.0.1 (toolkit 0.4.4)              MH-24 (= MH-02 and MH-03 with the old client, plus MH-01)
//   G  host 1.0.1 (toolkit 0.4.4), client 1.0.2              MH-25 (= MH-02, MH-03 and MH-04, plus MH-01)
//
// The client's checks run on the client (Check lines named "MH-xx client: ..."), the host's on the host ("MH-xx host: ...").
// The host asks for each client part with Step/StepFor (the client's verdict shows in the host's RESULT too). What the host
// needs to know of the client's world (its list order, its money) comes back on a small raw channel of this test's own.
//
// Saves: the houses bought go into the copy's save slot on each machine; the runners put the saves back. Setup uses the
// game's own server calls on the host (LockHouse and UnlockHouse on the client's controller, which the game sends on to the
// owner) so each case starts from a known list; the actions under test go through the sign screen as a player's would.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace MHNetTest
{
    [BepInPlugin(Guid, "Multiple Houses NetTest", "0.0.1")]
    [BepInDependency("cwan.moddingtoolkit")]
    // Soft: this test also runs where the mod isn't installed (pairings B, D, E), and loads after the mod where it is.
    [BepInDependency(ModGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [ModNetwork(NetworkSide.Everyone)]
    public partial class NetTest : SelfTestPlugin
    {
        internal const string Guid = "cwan.multiplehouses.nettest";
        internal const string ModGuid = "cwan.multiplehouses";
        private const string ReportChannelName = "cwan.multiplehouses.nettest/report";

        private readonly ConfigEntry<string> _only;
        private readonly ConfigEntry<bool> _space;
        private static LogCapture _log;
        private static ModChannel _rep;
        private static Harmony _harmony;
        private static int _saves;

        protected override bool AutoPatch => false;
        protected override float SectionLimit => 420f;     // one client step
        protected override float NetCaseLimit => 6000f;    // the host's whole case list (each case has its own Guard limit), the client's own cases
        protected override string NetName => "MHNetTest";
        protected override string PartnerJoinCheck => "MH-00 host: the client joins and its Multiple Houses net test says hello";

        public NetTest()
        {
            _only = BindConfig("MHNet", "Only", "", "Run only the cases whose id contains one of these comma-separated words, e.g. 'MH-02,MH-05' (empty: all).");
            _space = BindConfig("MHNet", "Space", false, "Run MH-11 (the trip to Space and back, with the votes), then make sure both machines are back on the island. Opt-in: only the last test of a session turns it on. Both characters need Space training.");
        }

        protected override string SkipSection(string what)
        {
            if (what.StartsWith("MH-00")) return null;   // the setup always runs
            var w = (_only.Value ?? "").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
            if (w.Count > 0 && !w.Any(x => what.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0)) return "[MHNet] Only";
            if (what.StartsWith("MH-11") && !_space.Value) return "[MHNet] Space = false";
            return null;
        }

        protected override IEnumerator WorldChecks() { yield break; }

        /// <summary>Before the session, on both machines: the report channel, the watchers, the log capture.</summary>
        protected override void BeforeWorld()
        {
            _log = _log ?? new LogCapture();
            try { OpenReports(); }
            catch (Exception e) { Check("MH-00: the test's report channel opens", false, e.ToString()); }
            try { PatchWatchers(); }
            catch (Exception e) { Check("MH-00: the test's watchers (prompts, buys) go in", false, e.ToString()); }
            try { SaveGameManager.onPreSave += CountSave; } catch (Exception e) { Info("no onPreSave: " + e.Message); }
            Info($"MH-00: Multiple Houses {(ModLoaded ? ModVersion + (ModPatchesOn() ? "" : " (patches off on this game version)") : "not installed")}, toolkit {ToolkitVersionText}, role {NetRole.Value}, game {GameInfo.Version}");
        }

        protected override void Restore()
        {
            try { SaveGameManager.onPreSave -= CountSave; } catch { }
            try { _harmony?.UnpatchSelf(); } catch { }
            _log?.Dispose();
        }

        private static void CountSave() => _saves++;

        private static string ToolkitVersionText =>
            Chainloader.PluginInfos.TryGetValue("cwan.moddingtoolkit", out var p) ? p.Metadata.Version.ToString() : "?";

        // ================================================================== the report channel (client to host)

        private static readonly Dictionary<string, string> Reports = new Dictionary<string, string>();

        private void OpenReports()
        {
            if (_rep != null) return;
            _rep = Net.Channel(this, ReportChannelName);
            _rep.Received += (peer, bytes) =>
            {
                try
                {
                    var r = new BinaryReader(new MemoryStream(bytes), Encoding.UTF8);
                    string k = r.ReadString(), v = r.ReadString();
                    Reports[k] = v;
                }
                catch (Exception e) { Info("a bad report: " + e.Message); }
            };
        }

        /// <summary>Client: tells the host a fact (the host reads it with <see cref="Report"/>).</summary>
        private static void Say(string key, string value)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write(key); w.Write(value ?? ""); w.Flush();
                _rep.SendToHost(ms.ToArray());
            }
        }

        /// <summary>Host: a fact the client reported ("" when none yet).</summary>
        private static string Report(string key) => Reports.TryGetValue(key, out var v) ? v : "";

        /// <summary>Host: waits for a client report (the raw frames aren't ordered against the step's answer).</summary>
        private static IEnumerator WaitReport(string key, Outcome o = null, float timeout = 8f) =>
            Until(() => Reports.ContainsKey(key), timeout, o);

        // ================================================================== naming checks

        /// <summary>One check, named "MH-xx host|client: what".</summary>
        private static void C(string id, string side, string what, bool ok, string detail = "") => Check($"{id} {side}: {what}", ok, detail);

        private static Dictionary<string, string> Args(string arg)
        {
            var d = new Dictionary<string, string>();
            foreach (var part in (arg ?? "").Split(';'))
            {
                int i = part.IndexOf('=');
                if (i > 0) d[part.Substring(0, i)] = part.Substring(i + 1);
            }
            return d;
        }

        private static string Get(Dictionary<string, string> a, string key, string def = "") => a.TryGetValue(key, out var v) ? v : def;
    }
}
