using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using ModdingToolkit;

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

        // The console takes any number from 0 (no limit) to MaxLimit, or a share; the menu then shows it first in its list.
        internal const int MaxLimit = 100;

        // Patches.TryApply patches all or nothing, with its own Harmony instance.
        protected override bool AutoPatch => false;

        private void Awake()
        {
            L = Log;
            World = WorldConfig.For(this);
            HouseLimit = World.Bind("Houses", "Limit", 1,
                "How many houses each player can own in this world, in each area (the island and Space separately). 1 is the normal game and 0 is no limit. -2, -3 or -4 is a fair share for 2, 3 or 4 players: each area's houses divided between them, rounded down.",
                new LimitValues());

            ModSettings.AddWorldPage(this, MyPluginInfo.PLUGIN_NAME, page =>
            {
                if (!Patches.Active)
                {
                    page.Note("Switched off on this game version: the code it changes is different here. Houses work as in the normal game.");
                    return;
                }
                page.Choice("Houses each player can own", HouseLimit, Choices, LimitLabel);
                int island = Limit.Resolve(-Limit.MaxPlayers, Limit.HousesIn(0)), space = Limit.Resolve(-Limit.MaxPlayers, Limit.HousesIn(1));
                page.Note($"A number of players splits the houses fairly between them: \"{Limit.MaxPlayers} players ({island}/{space})\" means each player can own {island} on the island and {space} in Space. A plain number counts in each area. Any other number: config {MyPluginInfo.PLUGIN_GUID} Houses.Limit <number> in the console (F6).");
                page.Note("Buying another house keeps your home unless you tick \"Make this my home\" on its sign; your own houses' signs have it too.");
                page.Note("Online, the host's choice applies. Players who join need this mod too to own more than one house.");
            });
        }

        // 1 (the normal game), 2, 3, a fair share for 4, 3 or 2 players, no limit.
        private static readonly int[] Choices = { 1, 2, 3, -4, -3, -2, 0 };

        /// <summary>"No limit", "1 (normal game)", "4 players (5/2)" (the island's share, then Space's), or the number.</summary>
        internal static string LimitLabel(int v)
        {
            if (v == 0) return "No limit";
            if (v == 1) return "1 (normal game)";
            if (v < 0 && -v >= 2 && -v <= Limit.MaxPlayers)
                return $"{-v} players ({Limit.Resolve(v, Limit.HousesIn(0))}/{Limit.Resolve(v, Limit.HousesIn(1))})";
            return v.ToString();
        }

        protected override void OnModLoaded() => Patches.TryApply(new Harmony(MyPluginInfo.PLUGIN_GUID));
    }

    /// <summary>The limit's allowed values: 0 (no limit) to <see cref="Plugin.MaxLimit"/>, or -2 to -4 for a fair share.</summary>
    internal sealed class LimitValues : AcceptableValueBase
    {
        public LimitValues() : base(typeof(int)) { }

        public override bool IsValid(object value) =>
            value is int v && (v >= 0 && v <= Plugin.MaxLimit || v <= -2 && v >= -Limit.MaxPlayers);

        public override object Clamp(object value)
        {
            if (!(value is int v)) return 1;
            if (IsValid(v)) return v;
            return v > Plugin.MaxLimit ? Plugin.MaxLimit : v < -Limit.MaxPlayers ? -Limit.MaxPlayers : 1;
        }

        public override string ToDescriptionString() =>
            $"# 0 (no limit) to {Plugin.MaxLimit}, or -2 to -{Limit.MaxPlayers} for a fair share for that many players";
    }
}
