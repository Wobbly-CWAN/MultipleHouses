using System;
using System.Collections.Generic;
using System.IO;
using ModdingToolkit;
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
    internal static class HomeButton
    {
        private const string MakeHome = "Make this my home", IsHomeText = "This is your home";
        private static ModChannel _channel;

        internal static void Init()
        {
            _channel = Net.Channel(Plugin.Self, "home");
            if (_channel != null) _channel.Received += OnHomeMessage;
        }

        private static void SyncHomeToHost(PlayerController pc, Scene scene, Guid homeGuid)
        {
            if (Net.IsAuthority || _channel == null || !pc) return;
            var player = Net.PlayerFor(pc);
            if (player == null) return;
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write((byte)1);
                bw.Write(player.LocalPlayerId);
                bw.Write(scene.name ?? "");
                bw.Write(homeGuid.ToByteArray());
                _channel.SendToHost(ms.ToArray());
            }
        }

        private static void OnHomeMessage(ModPeer from, byte[] data)
        {
            if (!Net.IsAuthority || from == null || data == null || data.Length < 22) return;
            try
            {
                using (var br = new BinaryReader(new MemoryStream(data)))
                {
                    if (br.ReadByte() != 1) return;
                    int localId = br.ReadInt32();
                    string sceneName = br.ReadString();
                    var guidBytes = br.ReadBytes(16);
                    if (guidBytes.Length != 16) return;
                    var homeGuid = new Guid(guidBytes);
                    PlayerController pc = null;
                    foreach (var p in Net.Players)
                        if (p.ConnectionId == from.ConnectionId && p.LocalPlayerId == localId && p.GameController is PlayerController c && c)
                        { pc = c; break; }
                    if (!pc) return;
                    var scene = string.IsNullOrEmpty(sceneName) ? SceneManager.GetActiveScene() : SceneManager.GetSceneByName(sceneName);
                    if (!scene.IsValid()) scene = SceneManager.GetActiveScene();
                    if (!MoveToEnd(HousesOf(pc, scene), homeGuid)) return;
                    Plugin.L.LogInfo($"Synced home {homeGuid} for remote player {from.Name} (#{localId + 1}) in '{scene.name}'.");
                }
            }
            catch (Exception e) { Plugin.L.LogError("Applying remote player's home order failed: " + e); }
        }

        // Per screen (the game makes a fresh screen each time a sign is entered), keyed on the screen's instance id: the
        // toggle's state, and the button, so a screen shown again gets a fresh one. Not a weak table keyed on the screen
        // object: on Game Pass that's a wrapper, and the same screen can come back as a new one. Entries of destroyed
        // screens go when a new one is added.
        private sealed class PerScreen { internal UIPlayerBasedHouseBuyHouse Screen; internal bool Choice; internal ModUIButton Button; }
        private static readonly Dictionary<int, PerScreen> Screens = new Dictionary<int, PerScreen>();

        private static PerScreen Of(UIPlayerBasedHouseBuyHouse screen)
        {
            int id = screen.GetInstanceID();
            if (Screens.TryGetValue(id, out var s)) return s;
            List<int> gone = null;
            foreach (var kv in Screens) if (!kv.Value.Screen) (gone ?? (gone = new List<int>())).Add(kv.Key);
            if (gone != null) foreach (var g in gone) Screens.Remove(g);
            return Screens[id] = new PerScreen { Screen = screen };
        }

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
            var per = Of(screen);
            if (per.Button != null) { per.Button.Dispose(); per.Button = null; }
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

            if (owned) ForOwnedHouse(screen, pc, house, unlocker, sell, back);
            else ForPurchase(screen, sell, back, buy);
        }

        // The toolkit's copy of Sell, placed by hand (Manual): Sell's size, centred over Back, as Sell's next sibling.
        private static ModUIButton Make(UIPlayerBasedHouseBuyHouse screen, Button sell, Button back, string label, Action onClick)
        {
            var made = ModUI.CloneButton(Plugin.Self, sell, label, onClick, ModUIPlacement.Manual);
            if (!made.Active)
            {
                Plugin.L.LogWarning("Couldn't make the home button: " + made.Error);
                return null;
            }
            Of(screen).Button = made;
            var rt = (RectTransform)made.Button.transform;
            var b = (RectTransform)back.transform;
            float backCentre = b.localPosition.x + b.rect.center.x;
            rt.localPosition = new Vector3(backCentre - rt.rect.center.x, sell.transform.localPosition.y, sell.transform.localPosition.z);
            return made;
        }

        // Buying: the toggle. Sell is greyed out for a house you don't own, so the arrows go Back <-> toggle (up/down),
        // toggle <-> Buy (left/right, and Buy's up/down).
        private static void ForPurchase(UIPlayerBasedHouseBuyHouse screen, Button sell, Button back, Button buy)
        {
            var choice = Of(screen);
            choice.Choice = false;
            ModUIButton handle = null;
            handle = Make(screen, sell, back, ToggleText(false), () =>
            {
                choice.Choice = !choice.Choice;
                handle.Label = ToggleText(choice.Choice);
            });
            if (handle == null) return;
            var toggle = handle.Button;
            toggle.interactable = true;
            Selectable side = sell.IsInteractable() && sell.gameObject.activeInHierarchy ? (Selectable)sell : buy;
            toggle.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = side, selectOnRight = side, selectOnUp = back, selectOnDown = back };
            var bn = back.navigation; bn.mode = Navigation.Mode.Explicit; bn.selectOnUp = toggle; bn.selectOnDown = toggle; back.navigation = bn;
            if (side == buy) { var un = buy.navigation; un.mode = Navigation.Mode.Explicit; un.selectOnUp = toggle; un.selectOnDown = toggle; buy.navigation = un; }
            else { var sn = sell.navigation; sn.mode = Navigation.Mode.Explicit; sn.selectOnLeft = toggle; sn.selectOnRight = toggle; sell.navigation = sn; }
        }

        // An owned house: "Make this my home", or "This is your home" (greyed out) if it already is.
        private static void ForOwnedHouse(UIPlayerBasedHouseBuyHouse screen, PlayerController pc, BuyableHouse house,
            PlayerControllerUnlocker unlocker, Button sell, Button back)
        {
            if (unlocker.GetLastHouseBrought() == house)
            {
                var already = Make(screen, sell, back, IsHomeText, () => { });
                if (already != null) ShowAsHome(already);
                return;
            }
            var sellNav = sell.navigation;
            var backNav = back.navigation;
            ModUIButton handle = null;
            handle = Make(screen, sell, back, MakeHome, () =>
            {
                try
                {
                    if (!Set(pc, house)) return;
                    ShowAsHome(handle);
                    sell.navigation = sellNav;
                    back.navigation = backNav;
                    screen.SetSelected(back.gameObject);
                    Notice.NewHome(screen);
                }
                catch (Exception e) { Plugin.L.LogError("Making this house home failed: " + e); }
            });
            if (handle == null) return;
            var home = handle.Button;
            home.interactable = true;
            home.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = sell, selectOnRight = sell, selectOnUp = back, selectOnDown = back };
            // Fresh copies from the getters, not sellNav/backNav: on Game Pass Navigation is a class in the interop, so a
            // copy by assignment is the same object, and the saved arrows would point at the home button too.
            var sn = sell.navigation; sn.mode = Navigation.Mode.Explicit; sn.selectOnLeft = home; sn.selectOnRight = home; sell.navigation = sn;
            var bn = back.navigation; bn.mode = Navigation.Mode.Explicit; bn.selectOnUp = home; bn.selectOnDown = home; back.navigation = bn;
        }

        private static void ShowAsHome(ModUIButton home)
        {
            home.Label = IsHomeText;
            var b = home.Button;
            if (!b) return;
            b.interactable = false;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        /// <summary>The player's own house list for a scene: the game's live list, or null.</summary>
        internal static GameGuidList HousesOf(PlayerController pc, Scene scene) =>
            pc ? pc.GetPlayerPersistentData()?.HousesData?.GetHouses(scene) : null;

        /// <summary>Moves <paramref name="guid"/> to the end of the list (home). False when it isn't in it.</summary>
        private static bool MoveToEnd(GameGuidList list, Guid guid)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].ToGuid() != guid) continue;
                var g = list[i];
                list.RemoveAt(i);
                list.Add(g);
                return true;
            }
            return false;
        }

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
            var scene = SceneManager.GetActiveScene();
            var guid = house.GetHouseGUID().ToGuid();
            if (!MoveToEnd(HousesOf(pc, scene), guid)) return false;
            Save();
            SyncHomeToHost(pc, scene, guid);
            Plugin.L.LogInfo($"Home is now '{house.name}' ({guid}); saving.");
            return true;
        }

        /// <summary>Called just before the buy screen sends a purchase that adds a house: remembers the toggle.</summary>
        internal static void BeforeBuy(UIPlayerBasedHouseBuyHouse screen, PlayerController pc, BuyableHouse house)
        {
            var list = HousesOf(pc, SceneManager.GetActiveScene());
            if (list == null || list.Count == 0) return;   // a first house is home anyway
            bool makeHome = Of(screen).Choice;
            float now = Time.realtimeSinceStartup;
            Purchases.RemoveAll(p => !p.Pc || p.Pc == pc || now - p.Time > 120f);
            Purchases.Add(new Pending { Pc = pc, House = house.GetHouseGUID().ToGuid(), KeepHome = makeHome ? Guid.Empty : list[list.Count - 1].ToGuid(), Time = now });
        }

        /// <summary>A house was just added to a player's list. For a purchase from the sign with the toggle at No, the old home goes back to the end.</summary>
        internal static void AfterUnlock(PlayerControllerUnlocker unlocker, Scene scene, Guid houseGUID)
        {
            if (Purchases.Count == 0) return;
            var pc = Fields.UnlockerController(unlocker);
            int i = Purchases.FindIndex(p => p.Pc == pc && p.House == houseGUID);
            if (i < 0) return;
            var bought = Purchases[i];
            Purchases.RemoveAt(i);
            if (bought.KeepHome == Guid.Empty)
            {
                Plugin.L.LogInfo($"Bought house {houseGUID}; it's the new home.");
                return;
            }
            if (!MoveToEnd(HousesOf(pc, scene), bought.KeepHome)) return;
            Save();
            SyncHomeToHost(pc, scene, bought.KeepHome);
            Plugin.L.LogInfo($"Bought house {houseGUID}; home stays {bought.KeepHome}; saving.");
        }
    }
}
