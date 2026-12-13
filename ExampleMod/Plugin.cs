using BepInEx;
using BepInEx.Configuration;
using ModdingToolkit;
using UnityEngine.SceneManagement;

namespace ExampleMod
{
    // The attributes go on the concrete class (BepInEx does not read them from a base class).
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency("cwan.moddingtoolkit")]
    [TestedGameVersions("1.2.0.0")] // one to four parts; a warning is logged when the game differs
    public class Plugin : ToolkitMod
    {
        private ConfigEntry<bool> _greet;

        // The toolkit sets up logging and Harmony in the constructor, so you can use Awake freely.
        private void Awake()
        {
            _greet = BindConfig("General", "Greet", true, "Log a greeting on startup.");
            Log.LogInfo($"Running on game {GameInfo.Version} ({GameInfo.Flavour})");
        }

        protected override void OnModLoaded()
        {
            if (_greet.Value) Log.LogInfo("Hello from ExampleMod!");
        }

        protected override void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Log.LogInfo("Scene loaded: " + scene.name);
        }
    }

    // Harmony patches in your assembly are applied automatically (PatchAll).
    // Target game code by name and you need no game references at all:
    //
    // [HarmonyPatch]
    // internal static class MainMenuPatch
    // {
    //     static System.Reflection.MethodBase TargetMethod()
    //         => HarmonyLib.AccessTools.Method(HarmonyLib.AccessTools.TypeByName("UIMainMenu"), "Start");
    //
    //     static void Postfix() => UnityEngine.Debug.Log("Main menu started");
    // }
}
