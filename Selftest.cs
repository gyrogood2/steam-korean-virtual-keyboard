using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SteamOskKorean
{
    /// <summary>
    /// Headless checks for target selection and payload invariants.
    /// Run: SteamKoreanKeyboard.exe --selftest [output-file]
    /// </summary>
    internal static class Selftest
    {
        public static void Run(string[] args)
        {
            string output = null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--selftest", StringComparison.OrdinalIgnoreCase))
                {
                    output = args[i + 1];
                }
            }

            if (string.IsNullOrEmpty(output))
            {
                output = Path.Combine(Path.GetTempPath(), "SteamKoreanKeyboard_selftest.txt");
            }

            var lines = new List<string>();
            bool pass = true;

            Action<bool, string> check = delegate(bool ok, string name)
            {
                lines.Add((ok ? "PASS " : "FAIL ") + name);
                if (!ok)
                {
                    pass = false;
                }
            };

            try
            {
                string steam = DebugSetup.FindSteamPath(null);
                OskTitles.Load(steam);
                string[] titles = OskTitles.All;
                lines.Add("steam=" + steam);
                lines.Add("titles=" + titles.Length);
                check(titles.Length >= 4, "title catalog loaded");
                check(OskTitles.IsOskTitle("Steam Input \uAC00\uC0C1 \uD0A4\uBCF4\uB4DC"), "korean osk title recognized");
                check(OskTitles.IsOskTitle("Steam Input Virtual Keyboard"), "english osk title recognized");
                check(!OskTitles.IsOskTitle("Steam"), "plain Steam title rejected");

                check(!OskTarget.IsCandidate(MakeTarget("SIX Desktop Overlay")), "SIX Desktop Overlay rejected");
                check(!OskTarget.IsCandidate(MakeTarget("virtualmenus_uid41")), "virtualmenus rejected");
                check(!OskTarget.IsCandidate(MakeTarget("SharedJSContext")), "SharedJSContext rejected");
                check(!OskTarget.IsCandidate(MakeTarget("MainMenu_uid41")), "MainMenu rejected");
                check(!OskTarget.IsCandidate(MakeTarget("QuickAccess_uid41")), "QuickAccess rejected");
                check(!OskTarget.IsCandidate(MakeTarget("Steam")), "Steam window rejected");
                check(!OskTarget.IsCandidate(MakeTarget("Steam Input \uAC00\uC0C1 \uD0A4\uBCF4\uB4DC", "background")), "non-page target rejected");
                check(OskTarget.IsCandidate(MakeTarget("Steam Input \uAC00\uC0C1 \uD0A4\uBCF4\uB4DC")), "osk target accepted");
                check(OskTarget.IsCandidate(MakeTarget("Steam Input Virtual Keyboard")), "english osk target accepted");

                string payload = Program.LoadPayload();
                check(payload.IndexOf(Config.TokenPlaceholder, StringComparison.Ordinal) >= 0, "payload has token placeholder");
                check(payload.IndexOf("ControllerKeyboardSendText", StringComparison.Ordinal) < 0, "payload has no keyboard output hook");
                check(payload.IndexOf("ControllerKeyboardSetKeyState", StringComparison.Ordinal) < 0, "payload injects no key states");
                check(payload.IndexOf("\"/key", StringComparison.Ordinal) < 0, "payload has no /key route");
                check(payload.IndexOf("/hangul?t=", StringComparison.Ordinal) >= 0, "payload uses /hangul");
                check(payload.IndexOf("/flip?t=", StringComparison.Ordinal) >= 0, "payload uses /flip");

                lines.Add("six=" + Diagnostics.DescribeSixSummary());

                check(Diagnostics.IsDesktopKeyboardOption("keyboard", "Desktop", null), "desktop keyboard option (appname)");
                check(Diagnostics.IsDesktopKeyboardOption("keyboard", null, "413080"), "desktop keyboard option (appid)");
                check(Diagnostics.IsDesktopKeyboardOption("keyboard", "*", null), "desktop keyboard option (wildcard)");
                check(!Diagnostics.IsDesktopKeyboardOption("mouse", "Desktop", "413080"), "mouse option rejected");
                check(!Diagnostics.IsDesktopKeyboardOption("keyboard", "Some Game", "123"), "other game option rejected");

                InputMode parsedMode;
                check(Settings.TryParse("auto", out parsedMode) && parsedMode == InputMode.Auto, "settings parse auto");
                check(Settings.TryParse("six", out parsedMode) && parsedMode == InputMode.Six, "settings parse six");
                check(Settings.TryParse("vanilla", out parsedMode) && parsedMode == InputMode.Vanilla, "settings parse vanilla");
                check(Settings.ToText(InputMode.Vanilla) == "vanilla", "settings serialize vanilla");
                lines.Add("six api port=" + Diagnostics.ReadSixApiPort(steam));
            }
            catch (Exception exception)
            {
                pass = false;
                lines.Add("EXCEPTION " + exception.GetType().Name + ": " + exception.Message);
            }

            lines.Add("RESULT " + (pass ? "PASS" : "FAIL"));
            try
            {
                File.WriteAllLines(output, lines.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception)
            {
            }

            Environment.ExitCode = pass ? 0 : 1;
        }

        private static CdpTarget MakeTarget(string title)
        {
            return MakeTarget(title, "page");
        }

        private static CdpTarget MakeTarget(string title, string type)
        {
            return new CdpTarget
            {
                Id = "test",
                Title = title,
                Type = type,
                Url = "about:blank",
                WebSocketUrl = "ws://127.0.0.1:8080/devtools/page/test"
            };
        }
    }
}
