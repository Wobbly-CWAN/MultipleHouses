// Steam build of the network test's edition-specific calls. Il2Cpp/Edition.Il2Cpp.cs has the same names for Game Pass.
using System;
using System.Collections.Generic;
using System.Linq;

namespace MHNetTest
{
    internal static class Ed
    {
        /// <summary>The game's list as a managed sequence (empty for null).</summary>
        internal static IEnumerable<T> Items<T>(List<T> list) => list ?? Enumerable.Empty<T>();

        /// <summary>A copy of a game house list (empty for null).</summary>
        internal static List<Guid> Guids(List<Guid> list) => list == null ? new List<Guid>() : new List<Guid>(list);

        /// <summary>The player's house list for one area, by its scene name (null when none).</summary>
        internal static List<Guid> WorldList(PlayerController pc, string scene)
        {
            var w = pc.GetPlayerPersistentData()?.HousesData?.worldHouses;
            var entry = w == null ? null : w.Find(x => x.GetSceneName() == scene);
            return entry?.GetHousesGUID()?.ToList();
        }

        private static Action preSave;

        /// <summary>Runs <paramref name="a"/> at the start of every save, until <see cref="OffPreSave"/>.</summary>
        internal static void OnPreSave(Action a) { OffPreSave(); preSave = a; SaveGameManager.onPreSave += a; }
        internal static void OffPreSave() { if (preSave != null) SaveGameManager.onPreSave -= preSave; preSave = null; }

        /// <summary>ShowPrompt's actions parameter type.</summary>
        internal static Type PromptActionsType => typeof(PromptButtonAction[]);

        internal static void PromptPostfix(UIPlayerBasedPromptBasicPrompt __instance, string title, string description, PromptButtonAction[] actions) =>
            NetTest.PromptSeen(__instance, title, description, actions?.Length ?? 0);
    }
}
