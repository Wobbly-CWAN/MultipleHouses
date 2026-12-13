using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace MultipleHouses
{
    // Lets each player own more than one house, up to a limit set per world (pause > Mods > This world, or any number from
    // the console). The default, 1, is the normal game. Home is where you start when the world loads: buying another house
    // keeps your home unless you tick "Make this my home" on its sign, and an owned house's sign has the same button.
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency("cwan.moddingtoolkit", "0.3.0")]
    // The host decides; each player who wants extra houses needs the mod too (a player without it stays at one house).
    [ModNetwork(NetworkSide.Host)]
    [TestedGameVersions("1.0.0.3", "1.1.0.0", "1.2.0.0")]
    public class Plugin : ToolkitMod
    {
        internal static ManualLogSource L;
        internal static WorldConfigFile World;
        internal static WorldSetting<int> HouseLimit;

        // The console takes any number from 0 (no limit) to MaxLimit; the menu then shows it first in its list.
        private const int MaxLimit = 100;
        // The most players one world can hold (GameInstance.GetMaxAllowedPlayers_Game, 1.2.0.0).
        private const int MaxPlayers = 4;

        // Patches.TryApply patches all or nothing, with its own Harmony instance.
        protected override bool AutoPatch => false;

        private void Awake()
        {
            L = Log;
            World = WorldConfig.For(this);
            HouseLimit = World.Bind("Houses", "Limit", 1,
                "How many houses each player can own in this world, counted per area (the island and Space separately). 1 is the normal game; 0 means no limit.",
                new AcceptableValueRange<int>(0, MaxLimit));

            ModSettings.AddWorldPage(this, MyPluginInfo.PLUGIN_NAME, page =>
            {
                if (!Patches.Active)
                {
                    page.Note("Switched off on this game version: the code it changes is different here. Houses work as in the normal game.");
                    return;
                }
                var shares = FairShares(out int houses);
                page.Choice("Houses each player can own", HouseLimit, Choices(shares), v => LimitLabel(v, shares));
                if (houses > 0)
                    page.Note($"The numbers between 1 and no limit split the {houses} houses here fairly between {MaxPlayers}, {MaxPlayers - 1} or 2 players. Any other number: config {MyPluginInfo.PLUGIN_GUID} Houses.Limit <number> in the console (F6).");
                page.Note("Counted per area: the island and Space separately. Buying another house keeps your home unless you tick \"Make this my home\" on its sign; your own houses' signs have it too.");
                page.Note("Online, the host's choice applies. Players who join need this mod too to own more than one house.");
            });
        }

        /// <summary>
        /// Fair shares of the houses in this area: share -> the player counts it's fair for (all the houses divided by the
        /// players, rounded down). Shares of 1 or less are left out. Empty when the houses can't be counted.
        /// </summary>
        internal static SortedDictionary<int, List<int>> FairShares(out int houses)
        {
            var shares = new SortedDictionary<int, List<int>>();
            houses = 0;
            try
            {
                var manager = Object.FindObjectOfType<BuyableHouseManager>();
                var list = manager ? ManagerHouses(manager) : null;
                houses = list == null ? 0 : list.Count(h => h);
            }
            catch (System.Exception e) { L.LogWarning("Couldn't count the houses for the limit's choices: " + e.Message); }
            for (int players = 2; players <= MaxPlayers && houses > 0; players++)
            {
                int share = houses / players;
                if (share <= 1) continue;
                if (!shares.TryGetValue(share, out var who)) shares[share] = who = new List<int>();
                who.Add(players);
            }
            return shares;
        }

        private static readonly AccessTools.FieldRef<BuyableHouseManager, List<BuyableHouse>> ManagerHouses =
            AccessTools.FieldRefAccess<BuyableHouseManager, List<BuyableHouse>>("houses");

        // 1, the fair shares, no limit. Without a house count: 1, 2, 3, 5, no limit.
        private static List<int> Choices(SortedDictionary<int, List<int>> shares)
        {
            var list = new List<int> { 1 };
            list.AddRange(shares.Count > 0 ? shares.Keys : (IEnumerable<int>)new[] { 2, 3, 5 });
            list.Add(0);
            return list;
        }

        internal static string LimitLabel(int v, SortedDictionary<int, List<int>> shares)
        {
            if (v == 0) return "No limit";
            if (v == 1) return "1 (normal game)";
            if (shares != null && shares.TryGetValue(v, out var who))
                return $"{v} ({string.Join(" or ", who.OrderBy(n => n).Select(n => n.ToString()).ToArray())} players)";
            return v.ToString();
        }

        protected override void OnModLoaded() => Patches.TryApply(new Harmony(MyPluginInfo.PLUGIN_GUID));
    }
}
