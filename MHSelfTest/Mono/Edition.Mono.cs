// Steam build of the self-test's edition-specific calls. Il2Cpp/Edition.Il2Cpp.cs has the same names for Game Pass.
using System;
using System.Collections.Generic;
using System.Linq;

namespace MHSelfTest
{
    internal static class Ed
    {
        /// <summary>The game's list as a managed sequence (empty for null).</summary>
        internal static IEnumerable<T> Items<T>(List<T> list) => list ?? Enumerable.Empty<T>();

        /// <summary>A copy of a game house list (empty for null).</summary>
        internal static List<Guid> Guids(List<Guid> list) => list == null ? new List<Guid>() : new List<Guid>(list);

        /// <summary>The manager's entry for a player (null when none).</summary>
        internal static List<Guid> PlayerHouses(BuyableHouseManager m, PlayerController pc) =>
            m.playerHouses.TryGetValue(pc, out var l) ? new List<Guid>(l) : null;

        /// <summary>The player's house list for one area, by its scene name (null when none).</summary>
        internal static List<Guid> WorldList(PlayerController pc, string scene)
        {
            var w = pc.GetPlayerPersistentData()?.HousesData?.worldHouses;
            var entry = w == null ? null : w.Find(x => x.GetSceneName() == scene);
            return entry?.GetHousesGUID();
        }

        /// <summary>Loads the island on a save slot, as the main menu's Play does.</summary>
        internal static void Play(int slot) =>
            SaveGameManager.Instance.SetActiveSlot(s => UnitySingleton<GameInstance>.Instance.Play(false, LoadScene.WobblyIsland, WobblyNetworkFilter.Game), slot);

        /// <summary>Runs <paramref name="a"/> at the start of every save.</summary>
        internal static void OnPreSave(Action a) => SaveGameManager.onPreSave += a;

        /// <summary>Clear weather for good, or why this edition can't.</summary>
        internal static string ClearWeather()
        {
            UnitySingleton<WeatherSystem>.Instance.ServerSetWeatherByIndex(0, true, float.MaxValue);
            return null;
        }

        /// <summary>The rect's four corners in world space.</summary>
        internal static UnityEngine.Vector3[] WorldCorners(UnityEngine.RectTransform rt) { var c = new UnityEngine.Vector3[4]; rt.GetWorldCorners(c); return c; }

        /// <summary>A prompt's button objects.</summary>
        internal static List<UnityEngine.GameObject> PromptButtons(UIPlayerBasedPromptBasicPrompt p) => Items(p.buttons).ToList();
    }

    [HarmonyLib.HarmonyPatch(typeof(UIPlayerBasedPromptBasicPrompt), nameof(UIPlayerBasedPromptBasicPrompt.ShowPrompt))]
    internal static class PromptPatch
    {
        private static void Postfix(UIPlayerBasedPromptBasicPrompt __instance, string title, string description, PromptButtonAction[] actions) =>
            PromptWatch.Seen(__instance, title, description, actions?.Length ?? 0);
    }
}
