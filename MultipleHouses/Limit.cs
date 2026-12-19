using System;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MultipleHouses
{
    /// <summary>Who may own how many houses. Read on every check; nothing is cached across sessions.</summary>
    internal static class Limit
    {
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
        /// 0 is the normal game's 1. The setting can't hold one (LimitValues; the toolkit also checks values read from the file),
        /// so that's only a fallback.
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
                return manager ? CountHouses(manager) : 0;
            }
            catch (Exception e)
            {
                Plugin.L.LogOnce("count", "Couldn't count the houses here: " + e.Message);
                return 0;
            }
        }

        /// <summary>The houses in area <paramref name="i"/> of <see cref="AreaScenes"/>: counted when you're there, else the table's.</summary>
        internal static int HousesIn(int i)
        {
            if (SceneManager.GetActiveScene().name == AreaScenes[i]) { int n = HousesHere(); if (n > 0) return n; }
            return AreaHouses[i];
        }

        // The manager's private list, as plain C# (an interop property on Game Pass): distinct houses that still exist.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int CountHouses(BuyableHouseManager manager)
        {
            var list = manager.houses;
            if (list == null) return 0;
            var seen = new HashSet<int>();
            for (int i = 0; i < list.Count; i++) { var h = list[i]; if (h) seen.Add(h.GetInstanceID()); }
            return seen.Count;
        }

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
                return Patches.Active && Plugin.World.IsLoaded && Net.HostHasMod(MyPluginInfo.PLUGIN_GUID);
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
                if (!Active || !HasMod(Fields.UnlockerController(unlocker))) return 1;
                int l = AreaLimit;
                return l == 0 ? int.MaxValue : Math.Max(l - 1, 1);
            }
            catch (Exception e)
            {
                Plugin.L.LogOnce("limit", "House limit check failed; using the normal game's: " + e, LogLevel.Error);
                return 1;
            }
        }

        /// <summary>A local player, or a remote one whose PC answered the toolkit's hello with this mod in its list.</summary>
        private static bool HasMod(PlayerController pc)
        {
            if (!pc) return false;
            if (pc.IsLocal()) return true;
            return Net.PlayerFor(pc)?.HasMod(MyPluginInfo.PLUGIN_GUID) == true;
        }
    }
}
