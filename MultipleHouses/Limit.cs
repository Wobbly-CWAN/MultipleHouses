using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MultipleHouses
{
    /// <summary>Who may own how many houses. Read on every check; nothing is cached across sessions.</summary>
    internal static class Limit
    {
        internal static readonly AccessTools.FieldRef<PlayerControllerUnlocker, PlayerController> UnlockerController =
            AccessTools.FieldRefAccess<PlayerControllerUnlocker, PlayerController>("playerController");

        private static bool warned, countWarned;

        /// <summary>The most players one world holds (GameInstance.GetMaxAllowedPlayers_Game, 1.0.0.3 to 1.2.0.0).</summary>
        internal const int MaxPlayers = 4;

        /// <summary>
        /// The areas with houses: the scene name each player's house list is kept under, and its houses on 1.0.0.3 to 1.2.0.0.
        /// The menu shows a share for both areas but only one is loaded, so the other one's number comes from here. The limit
        /// itself always counts the houses where you are. The self-test checks these numbers against the game's.
        /// </summary>
        internal static readonly string[] AreaScenes = { "WobblyIsland", "Space" };
        internal static readonly int[] AreaHouses = { 23, 10 };

        /// <summary>The limit where you are now (0 is no limit), from this world's setting.</summary>
        internal static int AreaLimit => Resolve(Plugin.HouseLimit.Value, HousesHere());

        /// <summary>
        /// A setting turned into a limit (0 is no limit). -2 to -4 is a fair share for that many players: the area's houses
        /// divided between them, rounded down, and never below 1, also when the houses can't be counted. Any other value below
        /// 0 is the normal game's 1 (the toolkit doesn't check values read from the file).
        /// </summary>
        internal static int Resolve(int setting, int houses)
        {
            if (setting >= 0) return setting;
            int players = -setting;
            if (players < 2 || players > MaxPlayers) return 1;
            return Math.Max(1, houses / players);
        }

        /// <summary>The houses where you are, as the game's house manager lists them; 0 when they can't be counted.</summary>
        internal static int HousesHere()
        {
            try
            {
                var manager = Object.FindObjectOfType<BuyableHouseManager>();
                var list = manager ? ManagerHouses(manager) : null;
                return list == null ? 0 : list.Where(h => h).Distinct().Count();
            }
            catch (Exception e)
            {
                if (!countWarned) { countWarned = true; Plugin.L.LogWarning("Couldn't count the houses here: " + e.Message); }
                return 0;
            }
        }

        /// <summary>The houses in area <paramref name="i"/> of <see cref="AreaScenes"/>: counted when you're there, else the table's.</summary>
        internal static int HousesIn(int i)
        {
            if (SceneManager.GetActiveScene().name == AreaScenes[i]) { int n = HousesHere(); if (n > 0) return n; }
            return AreaHouses[i];
        }

        private static readonly AccessTools.FieldRef<BuyableHouseManager, List<BuyableHouse>> ManagerHouses =
            AccessTools.FieldRefAccess<BuyableHouseManager, List<BuyableHouse>>("houses");

        /// <summary>
        /// Whether buying one more house adds it, for a player who owns <paramref name="count"/> here: the buy screen's own
        /// path (PurchasePrefix), not the normal game's swap or the notice. False for a first house, which is home anyway.
        /// </summary>
        internal static bool BuyAddsHouse(int count)
        {
            int limit = AreaLimit;
            return count >= 1 && (limit == 0 || count < limit);
        }

        /// <summary>
        /// Whether this machine plays by the world's limit: the patches are in, this world's values are here, and this machine
        /// decides (host, offline, split-screen) or the host has the mod. Otherwise everything is the normal game.
        /// </summary>
        internal static bool Active
        {
            get
            {
                if (!Patches.Active || !Plugin.World.IsLoaded) return false;
                if (Net.IsAuthority) return true;
                return Net.IsOnlineClient && Net.Peers.Any(p => p.IsHost && p.ModVersions.ContainsKey(MyPluginInfo.PLUGIN_GUID));
            }
        }

        /// <summary>
        /// Replaces the 1 in vanilla's "houses.Count &lt;= 1" in UnlockHouse: the most houses a player may already own and still get
        /// one more. On the host the world's limit applies only to buyers who have the mod; anyone else keeps vanilla's cap, or
        /// a vanilla client would pay for houses its own game won't record. On an online client the host has already decided.
        /// </summary>
        internal static int MaxCountBeforeAdd(PlayerControllerUnlocker unlocker)
        {
            try
            {
                if (Net.IsOnlineClient) return int.MaxValue;
                if (!Active || !HasMod(UnlockerController(unlocker))) return 1;
                int l = AreaLimit;
                return l == 0 ? int.MaxValue : Math.Max(l - 1, 1);
            }
            catch (Exception e)
            {
                if (!warned) { warned = true; Plugin.L.LogError("House limit check failed; using the normal game's: " + e); }
                return 1;
            }
        }

        /// <summary>A local player, or a remote one whose PC answered the toolkit's hello with this mod in its list.</summary>
        private static bool HasMod(PlayerController pc)
        {
            if (!pc) return false;
            if (pc.IsLocal()) return true;
            var player = Net.Players.FirstOrDefault(p => ReferenceEquals(p.GameController, pc));
            if (player == null) return false;
            if (player.IsLocal) return true;
            return Net.Peers.Any(peer => peer.ConnectionId == player.ConnectionId && peer.ModVersions.ContainsKey(MyPluginInfo.PLUGIN_GUID));
        }
    }
}
