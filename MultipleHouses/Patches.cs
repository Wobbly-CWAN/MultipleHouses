using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MultipleHouses
{
    /// <summary>
    /// The game allows one house in two places: the buy screen offers to sell your current house first (P1), and
    /// PlayerControllerUnlocker.UnlockHouse adds a house only while you own at most one (P2). The host charges before
    /// adding, so P3 refuses a purchase over the limit before any money is taken. All the patches go in, or none.
    /// </summary>
    internal static class Patches
    {
        /// <summary>True once every patch is in. False on a game version whose code differs (0.9.x, or a future update).</summary>
        internal static bool Active => Plugin.Self != null && Plugin.Self.PatchesActive;

        /// <summary>
        /// Every patch, as the mod's default patch group (<see cref="Plugin.ApplyPatches"/>). A throw here, or a missing game type
        /// when this is compiled, makes the toolkit remove all of them and log why.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ApplyAll(Harmony h)
        {
            var screen = typeof(UIPlayerBasedHouseBuyHouse);
            var purchase = Need(AccessTools.Method(screen, "TryPurchaseHouse_Internal", new[] { typeof(bool) }), "buy screen purchase");
            var show = Need(AccessTools.Method(screen, "Show", new[] { typeof(BuyHouseSign) }), "buy screen Show");
            var unlock = Need(AccessTools.Method(typeof(PlayerControllerUnlocker), "UnlockHouse", new[] { typeof(Scene), typeof(GameGuid) }), "UnlockHouse");
            var add = Need(AccessTools.Method(typeof(PlayerHousesData), "AddHouse", new[] { typeof(Scene), typeof(GameGuid) }), "PlayerHousesData.AddHouse");
            var buy = Need(AccessTools.Method(typeof(BuyableHouse), "Buy", new[] { typeof(PlayerController) }), "BuyableHouse.Buy");
            // The private fields the patches read: a build without one throws here (MissingFieldException), so nothing is patched.
            Fields.Check();

            h.Patch(unlock, prefix: new HarmonyMethod(typeof(Patches), nameof(UnlockPrefix)),
                postfix: new HarmonyMethod(typeof(Patches), nameof(UnlockPostfix)),
                finalizer: new HarmonyMethod(typeof(Patches), nameof(UnlockFinalizer)));
            h.Patch(add, prefix: new HarmonyMethod(typeof(Patches), nameof(AddHousePrefix)));
            h.Patch(buy, prefix: new HarmonyMethod(typeof(Patches), nameof(BuyPrefix)));
            h.Patch(purchase, prefix: new HarmonyMethod(typeof(Patches), nameof(PurchasePrefix)));
            h.Patch(show, postfix: new HarmonyMethod(typeof(Patches), nameof(ShowPostfix)));
        }

        private static T Need<T>(T member, string what) where T : MemberInfo =>
            member ?? throw new MissingMemberException("not found: " + what);

        // ---- P2: UnlockHouse's cap ----

        // Vanilla UnlockHouse adds a house only while "houses.Count <= 1". With room under the world's limit
        // (Limit.MaxCountBeforeAdd), the prefix moves every entry after the first into a stash, so that check passes; the
        // prefix on PlayerHousesData.AddHouse, which UnlockHouse calls right after the check, puts them back first, so the
        // game appends the new house to the whole list and the rest of UnlockHouse (OnHouseUnlocked, the RPCs) sees it whole.
        // The finalizer puts them back if AddHouse never ran. No game code is copied and nothing is rewritten.
        // Entries go back in at index 1, where they came from, which also gives the right order if a new house was added
        // without the AddHouse prefix running.
        private static GameGuidList stashList;
        private static readonly List<Guid> stash = new List<Guid>();

        private static void UnlockPrefix(PlayerControllerUnlocker __instance, Scene scene, GameGuid houseGUID)
        {
            try
            {
                Unstash("a stash was left over");
                var pc = Fields.UnlockerController(__instance);
                var list = HomeButton.HousesOf(pc, scene);
                if (list == null || list.Count <= 1) return;
                if (list.Count > Limit.MaxCountBeforeAdd(__instance)) return;
                var house = houseGUID.ToGuid();
                for (int i = 0; i < list.Count; i++) if (list[i].ToGuid() == house) return;   // owned already: the game adds nothing
                stashList = list;
                for (int i = 1; i < list.Count; i++) stash.Add(list[i].ToGuid());
                while (list.Count > 1) list.RemoveAt(list.Count - 1);
            }
            catch (Exception e)
            {
                Unstash("the cap prefix failed");
                Plugin.L.LogOnce("unlock prefix", "The house cap check failed; the normal game's cap applies: " + e, LogLevel.Error);
            }
        }

        private static void AddHousePrefix()
        {
            if (stashList != null) Unstash(null);
        }

        private static Exception UnlockFinalizer(Exception __exception)
        {
            if (stashList != null) Unstash(null);
            return __exception;
        }

        /// <summary>Puts the stashed entries back at index 1. <paramref name="why"/>: log it as unexpected.</summary>
        private static void Unstash(string why)
        {
            var list = stashList;
            stashList = null;
            if (list == null) { stash.Clear(); return; }
            try
            {
                int at = Math.Min(1, list.Count);
                for (int i = stash.Count - 1; i >= 0; i--) list.Insert(at, stash[i].ToGame());
                if (why != null) Plugin.L.LogWarning($"Put {stash.Count} house(s) back in a player's list: {why}.");
            }
            catch (Exception e) { Plugin.L.LogError($"Couldn't put {stash.Count} house(s) back in a player's list: " + e); }
            finally { stash.Clear(); }
        }

        // A house just added to a player: if they bought it from the sign without "Make this my home", their old home goes
        // back to the end of the list. Runs on the buyer's own machine (on a client, when the host's unlock arrives).
        private static void UnlockPostfix(PlayerControllerUnlocker __instance, Scene scene, GameGuid houseGUID, bool __result)
        {
            try { if (__result) HomeButton.AfterUnlock(__instance, scene, houseGUID.ToGuid()); }
            catch (Exception e) { Plugin.L.LogError("Keeping the old home after a purchase failed: " + e); }
        }

        // ---- P3: no charge for a house the player can't own ----

        private static bool BuyPrefix(BuyableHouse __instance, PlayerController playerController, ref bool __result)
        {
            try
            {
                if (!Limit.Active || !playerController || !ModdingToolkit.Net.IsAuthority) return true;
                var unlocker = playerController.GetPlayerControllerUnlocker();
                if (!unlocker) return true;
                var scene = SceneManager.GetActiveScene();
                if (unlocker.IsHouseUnlocked(scene, __instance.GetHouseGUID())) return true;
                int count = unlocker.GetHousesUnlockedCount(scene);
                if (count <= Limit.MaxCountBeforeAdd(unlocker)) return true;
                Plugin.L.LogInfo($"Refused a house for a player who owns {count} here: over this world's limit, or their game has no Multiple Houses.");
                Notice.RefusedByHost(playerController, count);
                __result = false;
                return false;
            }
            catch (Exception e)
            {
                Plugin.L.LogError("House purchase check failed; the normal game's rules apply: " + e);
                return true;
            }
        }

        // ---- P1: the buy screen, on the buyer's PC ----

        private static bool PurchasePrefix(UIPlayerBasedHouseBuyHouse __instance)
        {
            try
            {
                if (!Limit.Active) return true;
                var houseSign = Fields.Sign(__instance);
                var pc = __instance.GetPlayerController();
                if (!pc || !houseSign) return true;
                var house = houseSign.GetBuyableHouse();
                var unlocker = pc.GetPlayerControllerUnlocker();
                if (!house || !unlocker || unlocker.IsHouseUnlocked(house)) return true;
                int count = unlocker.GetHousesUnlockedCount();
                int limit = Limit.AreaLimit;
                // With 0 or 1 houses at limit 1, the game's own "sell your house and buy this one?" is the normal game.
                if (limit == 1 && count <= 1) return true;

                if (limit != 0 && count >= limit)
                {
                    Notice.AtLimit(__instance, count, limit);
                    return false;
                }
                var employment = pc.GetPlayerControllerEmployment();
                int money = employment ? employment.GetLocalMoney() : 0;
                if (!house.IsEnoughMoney(money))
                {
                    // As the game does: the prompt one frame later.
                    __instance.StartCoroutine(NotEnoughMoney(__instance));
                    return false;
                }
                HomeButton.BeforeBuy(__instance, pc, house);
                houseSign.Buy(pc);
                var buyButton = Fields.Buy(__instance);
                if (buyButton) buyButton.interactable = false;
                return false;
            }
            catch (Exception e)
            {
                Plugin.L.LogError("Buy screen check failed; the normal game's screen runs: " + e);
                return true;
            }
        }

        private static IEnumerator NotEnoughMoney(UIPlayerBasedHouseBuyHouse screen)
        {
            yield return null;
            if (screen && screen.GetPlayerBasedUI()) screen.GetPlayerBasedUI().GetUIPromptCanvas().ShowPrompt_NotEnoughMoney();
        }

        // ---- the home button ----

        private static void ShowPostfix(UIPlayerBasedHouseBuyHouse __instance, BuyHouseSign houseSign)
        {
            try { HomeButton.OnShow(__instance, houseSign, Fields.Sell(__instance), Fields.Cancel(__instance), Fields.Buy(__instance)); }
            catch (Exception e) { Plugin.L.LogError("Couldn't add the home button: " + e); }
        }
    }
}

namespace MultipleHouses
{
    /// <summary>
    /// The private game fields the mod reads, as plain C# (on Game Pass they're interop properties). Each is its own
    /// non-inlined method, so a build without one throws MissingFieldException there, inside the caller's try.
    /// </summary>
    internal static class Fields
    {
        /// <summary>Touches every field once: called while patching, so a build that lacks one gets no patches at all.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Check()
        {
            UIPlayerBasedHouseBuyHouse s = null;
            PlayerControllerUnlocker u = null;
            BuyableHouseManager m = null;
            if (s != null) { _ = s.houseSign; _ = s.buyButton; _ = s.sellButton; _ = s.cancelButton; _ = s.moneyFormat; }
            if (u != null) _ = u.playerController;
            if (m != null) _ = m.houses;
        }

        [MethodImpl(MethodImplOptions.NoInlining)] internal static BuyHouseSign Sign(UIPlayerBasedHouseBuyHouse s) => s.houseSign;
        [MethodImpl(MethodImplOptions.NoInlining)] internal static Button Buy(UIPlayerBasedHouseBuyHouse s) => s.buyButton;
        [MethodImpl(MethodImplOptions.NoInlining)] internal static Button Sell(UIPlayerBasedHouseBuyHouse s) => s.sellButton;
        [MethodImpl(MethodImplOptions.NoInlining)] internal static Button Cancel(UIPlayerBasedHouseBuyHouse s) => s.cancelButton;
        [MethodImpl(MethodImplOptions.NoInlining)] internal static PlayerController UnlockerController(PlayerControllerUnlocker u) => u ? u.playerController : null;
    }
}
