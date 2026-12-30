using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SteamOskKorean
{
    /// <summary>
    /// How letters from the on-screen keyboard are delivered:
    /// Auto    - SIX mode when SIX System Keyboard redirects the Desktop keyboard, otherwise vanilla.
    /// Six     - leave Steam's own text output untouched (SIX System Keyboard -> VIIPER HID scancodes).
    /// Vanilla - intercept ASCII letters and inject them as real key events (plain Steam).
    /// </summary>
    internal enum InputMode
    {
        Auto,
        Six,
        Vanilla
    }

    /// <summary>Per-user settings stored next to the log file (writable without elevation).</summary>
    internal static class Settings
    {
        private const string InputModeKey = "input_mode";

        public static InputMode LoadInputMode()
        {
            try
            {
                string path = Config.SettingsPath;
                if (!File.Exists(path))
                {
                    return InputMode.Auto;
                }

                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    if (string.Equals(key, InputModeKey, StringComparison.OrdinalIgnoreCase))
                    {
                        InputMode parsed;
                        if (TryParse(value, out parsed))
                        {
                            return parsed;
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                Log.Warn("settings load: " + exception.GetType().Name + ": " + exception.Message);
            }

            return InputMode.Auto;
        }

        public static void SaveInputMode(InputMode mode)
        {
            try
            {
                var lines = new List<string>();
                lines.Add("# Steam Korean Keyboard settings");
                lines.Add(InputModeKey + "=" + ToText(mode));
                File.WriteAllLines(Config.SettingsPath, lines.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception exception)
            {
                Log.Warn("settings save: " + exception.GetType().Name + ": " + exception.Message);
            }
        }

        public static bool TryParse(string text, out InputMode mode)
        {
            mode = InputMode.Auto;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            switch (text.Trim().ToLowerInvariant())
            {
                case "auto":
                    mode = InputMode.Auto;
                    return true;
                case "six":
                    mode = InputMode.Six;
                    return true;
                case "vanilla":
                    mode = InputMode.Vanilla;
                    return true;
                default:
                    return false;
            }
        }

        public static string ToText(InputMode mode)
        {
            switch (mode)
            {
                case InputMode.Six: return "six";
                case InputMode.Vanilla: return "vanilla";
                default: return "auto";
            }
        }
    }
}
