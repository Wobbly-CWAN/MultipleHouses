using System;
using System.Linq;
using HarmonyLib;
using ModdingToolkit;

namespace MultipleHouses
{
    /// <summary>Who may own how many houses. Read on every check; nothing is cached across sessions.</summary>
    internal static class Limit
    {
        internal static readonly AccessTools.FieldRef<PlayerControllerUnlocker, PlayerController> UnlockerController =
            AccessTools.FieldRefAccess<PlayerControllerUnlocker, PlayerController>("playerController");

        private static bool warned;

        /// <summary>This world's limit: 0 is no limit. The toolkit doesn't check values read from the file, so anything below 0 counts as 1.</summary>
        internal static int WorldLimit
        {
            get { int v = Plugin.HouseLimit.Value; return v < 0 ? 1 : v; }
        }

        /// <summary>
        /// Whether buying one more house adds it, for a player who owns <paramref name="count"/> here: the buy screen's own
        /// path (PurchasePrefix), not the normal game's swap or the notice. False for a first house, which is home anyway.
        /// </summary>
        internal static bool BuyAddsHouse(int count)
        {
            int limit = WorldLimit;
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
                int l = WorldLimit;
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
