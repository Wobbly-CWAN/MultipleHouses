using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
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
        internal static bool Active { get; private set; }

        internal static void TryApply(Harmony harmony)
        {
            try
            {
                ApplyAll(harmony);
                Active = true;
                Plugin.L.LogInfo("House patches in.");
            }
            catch (Exception e)
            {
                // A missing game type can also fail when ApplyAll is compiled; both land here.
                try { harmony.UnpatchSelf(); } catch { }
                Active = false;
                Plugin.L.LogError("Switched off on this game version; houses work as in the normal game. " + e.GetBaseException().Message);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ApplyAll(Harmony h)
        {
            var screen = typeof(UIPlayerBasedHouseBuyHouse);
            var purchase = Need(AccessTools.Method(screen, "TryPurchaseHouse_Internal", new[] { typeof(bool) }), "buy screen purchase");
            var show = Need(AccessTools.Method(screen, "Show", new[] { typeof(BuyHouseSign) }), "buy screen Show");
            var unlock = Need(AccessTools.Method(typeof(PlayerControllerUnlocker), "UnlockHouse", new[] { typeof(Scene), typeof(Guid) }), "UnlockHouse");
            var buy = Need(AccessTools.Method(typeof(BuyableHouse), "Buy", new[] { typeof(PlayerController) }), "BuyableHouse.Buy");
            foreach (var f in new[] { "houseSign", "buyButton", "sellButton", "cancelButton", "moneyFormat" })
                Need(AccessTools.Field(screen, f), "buy screen field " + f);
            Need(AccessTools.Field(typeof(PlayerControllerUnlocker), "playerController"), "unlocker's player");

            h.Patch(unlock, transpiler: new HarmonyMethod(typeof(Patches), nameof(UnlockTranspiler)),
                postfix: new HarmonyMethod(typeof(Patches), nameof(UnlockPostfix)));
            h.Patch(buy, prefix: new HarmonyMethod(typeof(Patches), nameof(BuyPrefix)));
            h.Patch(purchase, prefix: new HarmonyMethod(typeof(Patches), nameof(PurchasePrefix)));
            h.Patch(show, postfix: new HarmonyMethod(typeof(Patches), nameof(ShowPostfix)));
        }

        private static T Need<T>(T member, string what) where T : MemberInfo =>
            member ?? throw new MissingMemberException("not found: " + what);

        // ---- P2: UnlockHouse's cap ----

        // Vanilla: if (houses == null || houses.Count <= 1) AddHouse(...), compiled as callvirt get_Count; ldc.i4.1; bgt(.s).
        // The 1 becomes Limit.MaxCountBeforeAdd(this). Anything but exactly one match throws, so nothing is patched.
        private static IEnumerable<CodeInstruction> UnlockTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            var getCount = AccessTools.PropertyGetter(typeof(List<Guid>), nameof(List<Guid>.Count));
            var cap = AccessTools.Method(typeof(Limit), nameof(Limit.MaxCountBeforeAdd));
            int hits = 0;
            for (int i = 0; i + 2 < list.Count; i++)
            {
                if (!list[i].Calls(getCount) || !list[i + 1].LoadsConstant(1L) || (list[i + 2].opcode != OpCodes.Bgt_S && list[i + 2].opcode != OpCodes.Bgt)) continue;
                hits++;
                var load = new CodeInstruction(OpCodes.Ldarg_0);
                load.labels.AddRange(list[i + 1].labels);
                load.blocks.AddRange(list[i + 1].blocks);
                list[i + 1] = load;
                list.Insert(i + 2, new CodeInstruction(OpCodes.Call, cap));
                i += 2;
            }
            if (hits != 1) throw new InvalidOperationException($"UnlockHouse's house cap found {hits} times, expected once");
            return list;
        }

        // A house just added to a player: if they bought it from the sign without "Make this my home", their old home goes
        // back to the end of the list. Runs on the buyer's own machine (on a client, when the host's unlock arrives).
        private static void UnlockPostfix(PlayerControllerUnlocker __instance, Scene scene, Guid houseGUID, bool __result)
        {
            try { if (__result) HomeButton.AfterUnlock(__instance, scene, houseGUID); }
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

        private static bool PurchasePrefix(UIPlayerBasedHouseBuyHouse __instance, BuyHouseSign ___houseSign, Button ___buyButton)
        {
            try
            {
                if (!Limit.Active) return true;
                var pc = __instance.GetPlayerController();
                if (!pc || !___houseSign) return true;
                var house = ___houseSign.GetBuyableHouse();
                var unlocker = pc.GetPlayerControllerUnlocker();
                if (!house || !unlocker || unlocker.IsHouseUnlocked(house)) return true;
                int count = unlocker.GetHousesUnlockedCount();
                int limit = Limit.WorldLimit;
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
                ___houseSign.Buy(pc);
                if (___buyButton) ___buyButton.interactable = false;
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

        private static void ShowPostfix(UIPlayerBasedHouseBuyHouse __instance, BuyHouseSign houseSign, Button ___sellButton, Button ___cancelButton, Button ___buyButton)
        {
            try { HomeButton.OnShow(__instance, houseSign, ___sellButton, ___cancelButton, ___buyButton); }
            catch (Exception e) { Plugin.L.LogError("Couldn't add the home button: " + e); }
        }
    }
}
