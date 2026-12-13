using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MultipleHouses
{
    /// <summary>
    /// "Make this my home" on an owned house's sign, for a player who owns two or more houses here. Home is the last house
    /// in the player's own list (where the game spawns you when the world loads, and where your pet sleeps), so the button
    /// moves this house to the end of that list and saves. Nothing to patch, and it stays if the mod is removed.
    /// </summary>
    internal static class HomeButton
    {
        internal const string CloneName = "Home Button (Multiple Houses)";
        private const string MakeHome = "Make this my home", IsHomeText = "This is your home";

        // The sign screen (1.0 to 1.2) has no layout group: Buy and Back sit on the bottom row, Sell above Buy, and the
        // space above Back is free. The button goes there, Sell's size, and the arrows go round:
        // Back <-> Home (up/down), Home <-> Sell (left/right), Sell <-> Buy (up/down), Buy <-> Back (left/right).
        internal static void OnShow(UIPlayerBasedHouseBuyHouse screen, BuyHouseSign sign, Button sell, Button back)
        {
            if (!Patches.Active || !screen || !sign || !sell || !back) return;
            var old = screen.transform.Find(CloneName);
            if (old) Object.Destroy(old.gameObject);
            var pc = screen.GetPlayerController();
            var house = sign.GetBuyableHouse();
            var unlocker = pc ? pc.GetPlayerControllerUnlocker() : null;
            if (!house || !unlocker || !unlocker.IsHouseUnlocked(house) || unlocker.GetHousesUnlockedCount() < 2) return;
            if (sell.transform.parent != back.transform.parent || sell.transform.parent.GetComponent<LayoutGroup>())
            {
                Plugin.L.LogWarning("The sign screen's layout isn't the one the home button was made for; no button.");
                return;
            }

            var staging = new GameObject("Multiple Houses staging");
            staging.SetActive(false);   // no Awake/OnEnable (localizers) on the copy until it's fixed
            Button home;
            try
            {
                var go = Object.Instantiate(sell.gameObject, staging.transform, false);
                go.name = CloneName;
                foreach (var c in go.GetComponentsInChildren<Component>(true))
                    if (c && c.GetType().Name.IndexOf("Locali", StringComparison.OrdinalIgnoreCase) >= 0) Object.DestroyImmediate(c);
                home = go.GetComponent<Button>();
                home.onClick = new Button.ButtonClickedEvent();
                go.transform.SetParent(sell.transform.parent, false);
                go.transform.SetSiblingIndex(sell.transform.GetSiblingIndex() + 1);
                var rt = (RectTransform)go.transform;
                var b = (RectTransform)back.transform;
                float backCentre = b.localPosition.x + b.rect.center.x;
                rt.localPosition = new Vector3(backCentre - rt.rect.center.x, sell.transform.localPosition.y, sell.transform.localPosition.z);
            }
            finally { Object.Destroy(staging); }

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

        /// <summary>Moves the house to the end of the player's own list (home) and saves. Takes effect at the next world load.</summary>
        internal static bool Set(PlayerController pc, BuyableHouse house)
        {
            var list = pc ? pc.GetPlayerPersistentData()?.HousesData?.GetHouses(SceneManager.GetActiveScene()) : null;
            var guid = house.GetHouseGUID();
            if (list == null || !list.Remove(guid)) return false;
            list.Add(guid);
            // No ClientSendPersistentData: each resend adds duplicate owner entries in BuyableHouseManager, and a sale
            // removes only one. The player's own copy is the one that's saved, so a save is enough.
            var saves = SaveGameManager.Instance;
            if (saves) saves.ForceSaveNextFrame();
            Plugin.L.LogInfo($"Home is now '{house.name}' ({guid}); saving.");
            return true;
        }
    }
}
