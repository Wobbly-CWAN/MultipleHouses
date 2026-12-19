// Game Pass build of the network test's edition-specific calls (IL2CPP: the game's lists, arrays and delegates are
// Il2CppSystem types). Mono/Edition.Mono.cs has the same names for Steam.
using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ModdingToolkit;

namespace MHNetTest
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

        /// <summary>The player's house list for one area, by its scene name (null when none).</summary>
        internal static List<Guid> WorldList(PlayerController pc, string scene)
        {
            var w = pc.GetPlayerPersistentData()?.HousesData?.worldHouses;
            if (w == null) return null;
            for (int i = 0; i < w.Count; i++)
                if (w[i] != null && w[i].GetSceneName() == scene) return Guids(w[i].GetHousesGUID());
            return null;
        }

        private static Il2CppSystem.Action preSave;

        /// <summary>Runs <paramref name="a"/> at the start of every save, until <see cref="OffPreSave"/>.</summary>
        internal static void OnPreSave(Action a)
        {
            OffPreSave();
            preSave = DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(a);
            var now = SaveGameManager.onPreSave;
            SaveGameManager.onPreSave = now == null ? preSave : Il2CppSystem.Delegate.Combine(now, preSave).Cast<Il2CppSystem.Action>();
        }

        internal static void OffPreSave()
        {
            if (preSave == null) return;
            var now = SaveGameManager.onPreSave;
            if (now != null) SaveGameManager.onPreSave = Il2CppSystem.Delegate.Remove(now, preSave)?.Cast<Il2CppSystem.Action>();
            preSave = null;
        }

        /// <summary>ShowPrompt's actions parameter type.</summary>
        internal static Type PromptActionsType => typeof(Il2CppReferenceArray<PromptButtonAction>);

        internal static void PromptPostfix(UIPlayerBasedPromptBasicPrompt __instance, string title, string description, Il2CppReferenceArray<PromptButtonAction> actions) =>
            NetTest.PromptSeen(__instance, title, description, actions?.Length ?? 0);
    }
}
