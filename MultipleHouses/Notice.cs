using ModdingToolkit;

namespace MultipleHouses
{
    /// <summary>
    /// One-button prompts (the game's own, with its OK) for the buyer, in their own view. The sign screen is always on the
    /// buyer's own PC, so the player is always a local one (split-screen included). Title and text are English.
    /// </summary>
    internal static class Notice
    {
        internal static void AtLimit(UIPlayerBasedHouseBuyHouse screen, int count, int limit)
        {
            string text = limit == 1
                ? $"You own {count} houses here, and this world allows 1. Sell houses at their signs until you own one; then buying swaps it, as in the normal game."
                : count > limit
                    ? $"You own {count} houses here, and this world allows {limit}. Sell houses at their signs until you own fewer than {limit} to buy another."
                    : $"You own {count} houses here, and this world allows {limit}. Sell one at its sign to buy another.";
            // Not the game's "You already own a house": wrong for someone who owns several.
            Show(screen, "House limit reached", text);
        }

        internal static void NewHome(UIPlayerBasedHouseBuyHouse screen) =>
            Show(screen, "New home", "This is now your home. You'll start here the next time you load this world.");

        internal static void RefusedByHost(PlayerController pc, int count)
        {
            var player = pc ? Net.PlayerFor(pc) : null;
            if (player == null) return;
            int limit = Limit.AreaLimit;
            string text = limit == 1
                ? $"House purchase refused: you own {count} houses here, and this world allows 1."
                : limit > 0 && count >= limit
                    ? $"House purchase refused: you own {count} houses here, and this world allows {limit}."
                    : "House purchase refused: you need Multiple Houses installed to own more than one house here.";
            ModNotify.Show(Plugin.Self, player, ModNotifyPlace.Feed, text, new ModNotifyOptions { Seconds = 15f });
        }

        private static void Show(UIPlayerBasedHouseBuyHouse screen, string title, string text)
        {
            Plugin.L.LogInfo($"[notice] {title}: {text}");
            var pc = screen ? screen.GetPlayerController() : null;
            var player = pc ? Net.PlayerFor(pc) : null;
            if (player == null) { Plugin.L.LogWarning($"[notice] '{title}': no toolkit player for this screen; not shown."); return; }
            ModNotify.Prompt(Plugin.Self, player, title, text, null, a => OnDone(title, text, player, a));
        }

        // The prompt wasn't shown (toolkit prompts off on this game version, the player gone): the player still gets
        // the text, as a line in their feed. A prompt that was shown and ended some other way needs nothing.
        private static void OnDone(string title, string text, ModPlayer player, ModPromptAnswer answer)
        {
            if (answer.How == ModPromptEnd.NotShown || answer.How == ModPromptEnd.Failed)
                Fallback(player, title, text, answer.How.ToString());
        }

        private static void Fallback(ModPlayer player, string title, string text, string why)
        {
            Plugin.L.LogWarning($"[notice] '{title}' couldn't be shown as a prompt ({why}); showing it in the feed.");
            ModNotify.Show(Plugin.Self, player, ModNotifyPlace.Feed, title + ": " + text, new ModNotifyOptions { Seconds = 15f });
        }
    }
}
