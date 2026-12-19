// Game Pass build of the self-test's edition-specific calls (IL2CPP: the game's lists, arrays and delegates are
// Il2CppSystem types). Mono/Edition.Mono.cs has the same names for Steam.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime;
using ModdingToolkit;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace MHSelfTest
{
    internal static class Ed
    {
        /// <summary>A managed copy of the game's list (empty for null).</summary>
        internal static IEnumerable<T> Items<T>(Il2CppSystem.Collections.Generic.List<T> list)
        {
            var r = new List<T>();
            if (list == null) return r;
            for (int i = 0; i < list.Count; i++) r.Add(list[i]);
            return r;
        }

        /// <summary>A copy of a game house list, as System.Guid (empty for null).</summary>
        internal static List<Guid> Guids(Il2CppSystem.Collections.Generic.List<Il2CppSystem.Guid> list)
        {
            var r = new List<Guid>();
            if (list == null) return r;
            for (int i = 0; i < list.Count; i++) r.Add(list[i].ToGuid());
            return r;
        }

        /// <summary>The manager's entry for a player (null when none).</summary>
        internal static List<Guid> PlayerHouses(BuyableHouseManager m, PlayerController pc) =>
            m.playerHouses.TryGetValue(pc, out var l) ? Guids(l) : null;

        /// <summary>The player's house list for one area, by its scene name (null when none).</summary>
        internal static List<Guid> WorldList(PlayerController pc, string scene)
        {
            var w = pc.GetPlayerPersistentData()?.HousesData?.worldHouses;
            if (w == null) return null;
            for (int i = 0; i < w.Count; i++)
                if (w[i] != null && w[i].GetSceneName() == scene) return Guids(w[i].GetHousesGUID());
            return null;
        }

        /// <summary>Loads the island on a save slot, as the main menu's Play does.</summary>
        internal static void Play(int slot) =>
            SaveGameManager.Instance.SetActiveSlot(DelegateSupport.ConvertDelegate<Il2CppSystem.Action<SaveSlotInfoData>>(
                new Action<SaveSlotInfoData>(s => UnitySingleton<GameInstance>.Instance.Play(false, LoadScene.WobblyIsland, WobblyNetworkFilter.Game))), slot);

        /// <summary>Runs <paramref name="a"/> at the start of every save.</summary>
        internal static void OnPreSave(Action a)
        {
            var d = DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(a);
            var now = SaveGameManager.onPreSave;
            SaveGameManager.onPreSave = now == null ? d : Il2CppSystem.Delegate.Combine(now, d).Cast<Il2CppSystem.Action>();
        }

        /// <summary>Clear weather for good, or why this edition can't.</summary>
        internal static string ClearWeather() =>
            "Game Pass: ServerSetWeatherByIndex takes Nullable<float>, which Il2CppInterop can't pass yet (#240)";

        /// <summary>
        /// The rect's four corners in world space. A managed array passed to a Unity method is a temporary IL2CPP copy, so the
        /// corners are written into an IL2CPP array and copied out.
        /// </summary>
        internal static UnityEngine.Vector3[] WorldCorners(UnityEngine.RectTransform rt)
        {
            var a = new Il2CppStructArray<UnityEngine.Vector3>(4);
            rt.GetWorldCorners(a);
            return new[] { a[0], a[1], a[2], a[3] };
        }

        /// <summary>A prompt's button objects.</summary>
        internal static List<UnityEngine.GameObject> PromptButtons(UIPlayerBasedPromptBasicPrompt p) => new List<UnityEngine.GameObject>(Items(p.buttons));
    }

    [HarmonyPatch(typeof(UIPlayerBasedPromptBasicPrompt), nameof(UIPlayerBasedPromptBasicPrompt.ShowPrompt),
        new[] { typeof(string), typeof(string), typeof(Il2CppReferenceArray<PromptButtonAction>) })]
    internal static class PromptPatch
    {
        private static void Postfix(UIPlayerBasedPromptBasicPrompt __instance, string title, string description, Il2CppReferenceArray<PromptButtonAction> actions) =>
            PromptWatch.Seen(__instance, title, description, actions?.Length ?? 0);
    }
}
