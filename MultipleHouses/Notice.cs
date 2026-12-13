using System;

namespace MultipleHouses
{
    /// <summary>One-button prompts on the player's own prompt canvas. Title and text are English; the OK button is the game's own (localized).</summary>
    // TOOLKIT-GAP: ModNotify.Prompt (toolkit 0.4.1).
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

        private static void Show(UIPlayerBasedHouseBuyHouse screen, string title, string text)
        {
            Plugin.L.LogInfo($"[notice] {title}: {text}");
            var ui = screen ? screen.GetPlayerBasedUI() : null;
            var canvas = ui ? ui.GetUIPromptCanvas() : null;
            if (!canvas) return;
            canvas.ShowPrompt(title, text, new PromptButtonAction(GameText(e => e.ui_ok.GetLocalizedString(), "OK"), null));
        }

        private static string GameText(Func<WobblyNetworkErrorData, string> read, string fallback)
        {
            try
            {
                var errors = UnitySingleton<PersistentContentManager>.Instance.GetErrorData();
                var s = errors ? read(errors) : null;
                return string.IsNullOrEmpty(s) ? fallback : s;
            }
            catch { return fallback; }
        }
    }
}
