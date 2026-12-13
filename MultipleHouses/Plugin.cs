using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using ModdingToolkit;

namespace MultipleHouses
{
    // Lets each player own more than one house, up to a limit set per world (pause > Mods > This world). The default, 1,
    // is the normal game. An owned house's sign gets a "Make this my home" button: home is where you start when the world loads.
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

        // 0 means no limit.
        private static readonly int[] Steps = { 1, 2, 3, 5, 0 };

        // Patches.TryApply patches all or nothing, with its own Harmony instance.
        protected override bool AutoPatch => false;

        private void Awake()
        {
            L = Log;
            World = WorldConfig.For(this);
            HouseLimit = World.Bind("Houses", "Limit", 1,
                "How many houses each player can own in this world, counted per area (the island and Space separately). 1 is the normal game; 0 means no limit.",
                new AcceptableValueList<int>(Steps));

            ModSettings.AddWorldPage(this, MyPluginInfo.PLUGIN_NAME, page =>
            {
                if (!Patches.Active)
                {
                    page.Note("Switched off on this game version: the code it changes is different here. Houses work as in the normal game.");
                    return;
                }
                page.Choice("Houses each player can own", HouseLimit, Steps, LimitLabel);
                page.Note("Counted per area: the island and Space separately. To choose which house is home, open its sign.");
                page.Note("Online, the host's choice applies. Players who join need this mod too to own more than one house.");
            });
        }

        internal static string LimitLabel(int v) => v == 0 ? "No limit" : v == 1 ? "1 (normal game)" : v.ToString();

        protected override void OnModLoaded() => Patches.TryApply(new Harmony(MyPluginInfo.PLUGIN_GUID));
    }
}
