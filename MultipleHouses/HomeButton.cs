using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MultipleHouses
{
    /// <summary>
    /// Home is the last house in the player's own list: where the game starts you when the world loads, and where your pet
    /// sleeps. The sign screen gets one extra control, in its free spot above Back:
    /// - buying another house: a "Make this my home: No / Yes" toggle, No by default. The game adds a bought house at the
    ///   end of the list, so with No, AfterUnlock puts the old home back at the end.
    /// - a house you own, with two or more owned: "Make this my home" moves it to the end of the list.
    /// Only the order of the game's own list changes, and it's saved, so it stays if the mod is removed.
    /// </summary>
    // TOOLKIT-GAP: ModUI.CloneButton (toolkit 0.4.1).
    internal static class HomeButton
    {
        internal const string CloneName = "Home Button (Multiple Houses)";
        private const string MakeHome = "Make this my home", IsHomeText = "This is your home";

        // The toggle's state, per screen (the game makes a fresh screen each time a sign is entered).
        private static readonly ConditionalWeakTable<UIPlayerBasedHouseBuyHouse, StrongBox<bool>> Choices =
            new ConditionalWeakTable<UIPlayerBasedHouseBuyHouse, StrongBox<bool>>();

        // Purchases sent from a sign, until the house arrives in the buyer's list. KeepHome is the home to keep, or empty
        // when the new house is to be home.
        private struct Pending { internal PlayerController Pc; internal Guid House, KeepHome; internal float Time; }
        private static readonly List<Pending> Purchases = new List<Pending>();

        internal static string ToggleText(bool on) => MakeHome + (on ? ": Yes" : ": No");

        // The sign screen (1.0 to 1.2) has no layout group: Buy and Back sit on the bottom row, Sell above Buy, and the
        // space above Back is free. The control goes there, Sell's size, with explicit arrows to its neighbours.
        internal static void OnShow(UIPlayerBasedHouseBuyHouse screen, BuyHouseSign sign, Button sell, Button back, Button buy)
        {
            if (!Patches.Active || !screen || !sign || !sell || !back || !buy) return;
            var old = sell.transform.parent ? sell.transform.parent.Find(CloneName) : null;
            if (old) Object.Destroy(old.gameObject);
            var pc = screen.GetPlayerController();
            var house = sign.GetBuyableHouse();
            var unlocker = pc ? pc.GetPlayerControllerUnlocker() : null;
            if (!house || !unlocker) return;
            bool owned = unlocker.IsHouseUnlocked(house);
            int count = unlocker.GetHousesUnlockedCount();
            if (owned ? count < 2 : !(Limit.Active && Limit.BuyAddsHouse(count))) return;
            if (sell.transform.parent != back.transform.parent || sell.transform.parent.GetComponent<LayoutGroup>())
            {
                Plugin.L.LogWarning("The sign screen's layout isn't the one the home button was made for; no button.");
                return;
            }

            var button = CloneSell(sell, back);
            if (owned) ForOwnedHouse(screen, pc, house, unlocker, button, sell, back);
            else ForPurchase(screen, button, sell, back, buy);
        }

        private static Button CloneSell(Button sell, Button back)
        {
            var staging = new GameObject("Multiple Houses staging");
            staging.SetActive(false);   // no Awake/OnEnable (localizers) on the copy until it's fixed
            try
            {
                var go = Object.Instantiate(sell.gameObject, staging.transform, false);
                go.name = CloneName;
                foreach (var c in go.GetComponentsInChildren<Component>(true))
                    if (c && c.GetType().Name.IndexOf("Locali", StringComparison.OrdinalIgnoreCase) >= 0) Object.DestroyImmediate(c);
                var button = go.GetComponent<Button>();
                button.onClick = new Button.ButtonClickedEvent();
                go.transform.SetParent(sell.transform.parent, false);
                go.transform.SetSiblingIndex(sell.transform.GetSiblingIndex() + 1);
                var rt = (RectTransform)go.transform;
                var b = (RectTransform)back.transform;
                float backCentre = b.localPosition.x + b.rect.center.x;
                rt.localPosition = new Vector3(backCentre - rt.rect.center.x, sell.transform.localPosition.y, sell.transform.localPosition.z);
                return button;
            }
            finally { Object.Destroy(staging); }
        }

        // Buying: the toggle. Sell is greyed out for a house you don't own, so the arrows go Back <-> toggle (up/down),
        // toggle <-> Buy (left/right, and Buy's up/down).
        private static void ForPurchase(UIPlayerBasedHouseBuyHouse screen, Button toggle, Button sell, Button back, Button buy)
        {
            var choice = Choices.GetOrCreateValue(screen);
            choice.Value = false;
            SetLabel(toggle, ToggleText(false));
            toggle.interactable = true;
            Selectable side = sell.IsInteractable() && sell.gameObject.activeInHierarchy ? (Selectable)sell : buy;
            toggle.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = side, selectOnRight = side, selectOnUp = back, selectOnDown = back };
            var bn = back.navigation; bn.mode = Navigation.Mode.Explicit; bn.selectOnUp = toggle; bn.selectOnDown = toggle; back.navigation = bn;
            if (side == buy) { var un = buy.navigation; un.mode = Navigation.Mode.Explicit; un.selectOnUp = toggle; un.selectOnDown = toggle; buy.navigation = un; }
            else { var sn = sell.navigation; sn.mode = Navigation.Mode.Explicit; sn.selectOnLeft = toggle; sn.selectOnRight = toggle; sell.navigation = sn; }
            toggle.onClick.AddListener(() =>
            {
                choice.Value = !choice.Value;
                SetLabel(toggle, ToggleText(choice.Value));
            });
        }

        // An owned house: "Make this my home", or "This is your home" (greyed out) if it already is.
        private static void ForOwnedHouse(UIPlayerBasedHouseBuyHouse screen, PlayerController pc, BuyableHouse house,
            PlayerControllerUnlocker unlocker, Button home, Button sell, Button back)
        {
            var sellNav = sell.navigation;
            var backNav = back.navigation;
            if (unlocker.GetLastHouseBrought() == house)
            {
                ShowAsHome(home);
                return;
            }
            SetLabel(home, MakeHome);
            home.interactable = true;
            home.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = sell, selectOnRight = sell, selectOnUp = back, selectOnDown = back };
            var sn = sellNav; sn.mode = Navigation.Mode.Explicit; sn.selectOnLeft = home; sn.selectOnRight = home; sell.navigation = sn;
            var bn = backNav; bn.mode = Navigation.Mode.Explicit; bn.selectOnUp = home; bn.selectOnDown = home; back.navigation = bn;

            home.onClick.AddListener(() =>
            {
                try
                {
                    if (!Set(pc, house)) return;
                    ShowAsHome(home);
                    sell.navigation = sellNav;
                    back.navigation = backNav;
                    screen.SetSelected(back.gameObject);
                    Notice.NewHome(screen);
                }
                catch (Exception e) { Plugin.L.LogError("Making this house home failed: " + e); }
            });
        }

        private static void ShowAsHome(Button home)
        {
            SetLabel(home, IsHomeText);
            home.interactable = false;
            home.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        private static void SetLabel(Button b, string text)
        {
            foreach (var t in b.GetComponentsInChildren<TMP_Text>(true)) t.text = text;
        }

        private static List<Guid> HousesOf(PlayerController pc, Scene scene) =>
            pc ? pc.GetPlayerPersistentData()?.HousesData?.GetHouses(scene) : null;

        // No ClientSendPersistentData: each resend adds duplicate owner entries in BuyableHouseManager, and a sale removes
        // only one. The player's own copy is the one that's saved, so a save is enough.
        private static void Save()
        {
            var saves = SaveGameManager.Instance;
            if (saves) saves.ForceSaveNextFrame();
        }

        /// <summary>Moves the house to the end of the player's own list (home) and saves. Takes effect at the next world load.</summary>
        internal static bool Set(PlayerController pc, BuyableHouse house)
        {
            var list = HousesOf(pc, SceneManager.GetActiveScene());
            var guid = house.GetHouseGUID();
            if (list == null || !list.Remove(guid)) return false;
            list.Add(guid);
            Save();
            Plugin.L.LogInfo($"Home is now '{house.name}' ({guid}); saving.");
            return true;
        }

        /// <summary>Called just before the buy screen sends a purchase that adds a house: remembers the toggle.</summary>
        internal static void BeforeBuy(UIPlayerBasedHouseBuyHouse screen, PlayerController pc, BuyableHouse house)
        {
            var list = HousesOf(pc, SceneManager.GetActiveScene());
            if (list == null || list.Count == 0) return;   // a first house is home anyway
            bool makeHome = Choices.TryGetValue(screen, out var choice) && choice.Value;
            float now = Time.realtimeSinceStartup;
            Purchases.RemoveAll(p => !p.Pc || p.Pc == pc || now - p.Time > 120f);
            Purchases.Add(new Pending { Pc = pc, House = house.GetHouseGUID(), KeepHome = makeHome ? Guid.Empty : list[list.Count - 1], Time = now });
        }

        /// <summary>A house was just added to a player's list. For a purchase from the sign with the toggle at No, the old home goes back to the end.</summary>
        internal static void AfterUnlock(PlayerControllerUnlocker unlocker, Scene scene, Guid houseGUID)
        {
            if (Purchases.Count == 0) return;
            var pc = Limit.UnlockerController(unlocker);
            int i = Purchases.FindIndex(p => p.Pc == pc && p.House == houseGUID);
            if (i < 0) return;
            var bought = Purchases[i];
            Purchases.RemoveAt(i);
            if (bought.KeepHome == Guid.Empty)
            {
                Plugin.L.LogInfo($"Bought house {houseGUID}; it's the new home.");
                return;
            }
            var list = HousesOf(pc, scene);
            if (list == null || !list.Remove(bought.KeepHome)) return;
            list.Add(bought.KeepHome);
            Save();
            Plugin.L.LogInfo($"Bought house {houseGUID}; home stays {bought.KeepHome}; saving.");
        }
    }
}
