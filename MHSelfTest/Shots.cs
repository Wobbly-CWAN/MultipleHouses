using System.Collections;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace MHSelfTest
{
    // Mode "shots": the four README/CWAN screenshots of Multiple Houses, at 1920x1080, daylight, clear weather.
    // 01 buying a second house (the home switch), 02 an owned house's "Make this my home", 03 the limit notice,
    // 04 the This world settings page. Files go to BepInEx/mhshots; the runner copies them into its run folder.
    public partial class SelfTest
    {
        private IEnumerator Shots()
        {
            var pc = PC();
            Check("local player found", pc);
            if (!pc) yield break;
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            var dnc = DayNightCycle.Instance;
            AccessTools.Field(typeof(DayNightCycle), "startTimeOfDay").SetValue(dnc, 70f);
            dnc.ApplyStartTimeOfDay();
            dnc.SetSpeed(0f);
            UnitySingleton<WeatherSystem>.Instance.ServerSetWeatherByIndex(0, true, float.MaxValue);
            yield return new WaitForSecondsRealtime(3f);
            Check("window is 1920x1080", Screen.width == 1920 && Screen.height == 1080, $"{Screen.width}x{Screen.height}");

            yield return Run(PickHouses(pc, 6, h => true));
            Check("6 houses with the standard sign screen", _h.Count == 6, string.Join(", ", _h.Select(h => h.name)));
            if (_h.Count < 6) yield break;
            pc.GetPlayerControllerEmployment().UpdateMoney(50000 - Money(pc));
            yield return Run(SetLimit(-4));   // a fair share for 4 players: 5 of the island's 23 houses

            // 01: the first house, then a second one's sign with the switch (cursor on it).
            yield return Run(BuyUI(pc, _h[0]));
            yield return Run(Open(pc, _h[1]));
            var toggle = Clone(_ui);
            Check("01: the home switch is there", toggle && Label(toggle) == "Make this my home: No", toggle ? Label(toggle) : "none");
            if (toggle) yield return Run(Capture("01-buy-with-home-switch", toggle.gameObject));
            if (_ui) _ui.buyButton.onClick.Invoke();
            yield return new WaitForSecondsRealtime(2f);
            yield return Run(CloseScreen(pc));
            Check("01: second house bought, home kept", pc.GetPlayerControllerUnlocker().GetLastHouseBrought() == _h[0]);

            // 02: the second house's own sign: "Make this my home" (cursor on it).
            yield return Run(Open(pc, _h[1]));
            var home = Clone(_ui);
            Check("02: 'Make this my home' is there", home && home.interactable && Label(home) == "Make this my home", home ? Label(home) : "none");
            if (home) yield return Run(Capture("02-choose-home-later", home.gameObject));
            yield return Run(CloseScreen(pc));

            // 03: three more houses, then the sixth one's Buy: the notice.
            for (int i = 2; i < 5; i++) yield return Run(BuyUI(pc, _h[i]));
            Check("03: five houses owned", Owned(pc).Count == 5, Names(Owned(pc)));
            yield return Run(Open(pc, _h[5]));
            if (_ui)
            {
                int p0 = PromptWatch.Count;
                _ui.buyButton.onClick.Invoke();
                yield return new WaitForSecondsRealtime(1.5f);
                Check("03: the notice is up", PromptWatch.Count == p0 + 1 && PromptWatch.Title == "House limit reached", PromptWatch.Title);
                yield return Run(Capture("03-house-limit-reached", null));
                PromptWatch.Press(0);
                yield return new WaitForSecondsRealtime(1f);
            }
            yield return Run(CloseScreen(pc));

            // 04: pause > Mods > This world > Multiple Houses, opened the way the pause menu's Mods button does.
            var window = AccessTools.TypeByName("ModdingToolkit.ModsWindow");
            var view = window == null ? null : AccessTools.Method(window, "View")?.Invoke(null, null) as Component;
            Check("04: the toolkit's Mods window", view);
            if (!view) yield break;
            AccessTools.Method(view.GetType(), "Open").Invoke(view, new object[] { null, pc, true });
            yield return new WaitForSecondsRealtime(1.5f);
            var entry = view.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == "Mod: Multiple Houses");
            Check("04: Multiple Houses on the This world tab", entry, string.Join(", ", view.GetComponentsInChildren<Button>(true).Where(b => b.name.StartsWith("Mod: ")).Select(b => b.name).ToArray()));
            if (entry) entry.onClick.Invoke();
            yield return new WaitForSecondsRealtime(1.5f);
            var row = view.GetComponentsInChildren<TMPro.TMP_Text>(true).FirstOrDefault(t => t.text != null && t.text.Contains(ExpectedLabel(-4, AreaHouses())));
            Check("04: the limit shows its fair share", row, row ? row.text : "no '4 players' text");
            yield return Run(Capture("04-this-world-settings", null));
        }

        private IEnumerator Capture(string name, GameObject select)
        {
            var sd = SkipDialogs(); while (sd.MoveNext()) yield return sd.Current;
            if (select && _ui) _ui.SetSelected(select);
            yield return new WaitForSecondsRealtime(1f);
            Directory.CreateDirectory(_shots);
            var path = System.IO.Path.Combine(_shots, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(2f);
            Check("captured " + name, File.Exists(path));
        }
    }
}
