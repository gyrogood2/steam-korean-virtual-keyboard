using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SteamOskKorean
{
    /// <summary>
    /// The Steam on-screen keyboard's CEF target title is localized. The title
    /// is read from Steam's own UI bundles (SP_WindowTitle_Keyboard) so the
    /// keyboard window is recognized in every Steam UI language without
    /// loosening the match to every page that happens to contain "keyboard".
    /// </summary>
    internal static class OskTitles
    {
        private static readonly List<string> Titles = new List<string>();
        private static readonly object Sync = new object();
        private static bool _loaded;

        // Used when Steam's UI files cannot be read (or in self-tests).
        private static readonly string[] BuiltIn =
        {
            "\uAC00\uC0C1 \uD0A4\uBCF4\uB4DC",
            "Virtual Keyboard",
            "Gamepad Keyboard",
            "On-Screen Keyboard",
            "Bildschirmtastatur"
        };

        public static void Load(string steamPath)
        {
            lock (Sync)
            {
                if (_loaded)
                {
                    return;
                }

                _loaded = true;

                foreach (string item in BuiltIn)
                {
                    AddTitle(item);
                }

                int fromSteam = 0;
                try
                {
                    string ui = Path.Combine(steamPath, "steamui");
                    if (Directory.Exists(ui))
                    {
                        foreach (string file in Directory.GetFiles(ui, "chunk~*.js"))
                        {
                            var info = new FileInfo(file);
                            // Localization chunks are a few hundred KB. The big
                            // application bundles (10 MB+) only reference the key.
                            if (info.Length < 100000 || info.Length > 3 * 1024 * 1024)
                            {
                                continue;
                            }

                            try
                            {
                                string text = File.ReadAllText(file, Encoding.UTF8);
                                string value = ExtractTitle(text);
                                if (value != null && AddTitle(value))
                                {
                                    fromSteam++;
                                }
                            }
                            catch (Exception)
                            {
                                // One unreadable bundle must not stop the scan.
                            }
                        }
                    }
                }
                catch (Exception exception)
                {
                    Log.Warn("osk titles scan: " + exception.GetType().Name + ": " + exception.Message);
                }

                Log.Info("osk titles: " + Titles.Count + " (steam=" + fromSteam + ")");
            }
        }

        public static string[] All
        {
            get
            {
                lock (Sync)
                {
                    return Titles.ToArray();
                }
            }
        }

        public static bool IsOskTitle(string title)
        {
            if (string.IsNullOrEmpty(title))
            {
                return false;
            }

            lock (Sync)
            {
                foreach (string value in Titles)
                {
                    if (value.Length > 0 && title.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool AddTitle(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            value = value.Trim();
            if (value.Length < 2 || value.Length > 80)
            {
                return false;
            }

            foreach (string existing in Titles)
            {
                if (string.Equals(existing, value, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            Titles.Add(value);
            return true;
        }

        /// <summary>
        /// Finds "SP_WindowTitle_Keyboard:VAR" and resolves VAR's template
        /// literal assignment ("VAR=`Steam Input ...`") in a minified bundle.
        /// </summary>
        internal static string ExtractTitle(string text)
        {
            const string key = "SP_WindowTitle_Keyboard:";
            int index = text.IndexOf(key, StringComparison.Ordinal);
            if (index < 0)
            {
                return null;
            }

            int start = index + key.Length;
            int end = start;
            while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_' || text[end] == '$'))
            {
                end++;
            }

            if (end == start)
            {
                return null;
            }

            string variable = text.Substring(start, end - start);
            string needle = variable + "=`";

            int cursor = 0;
            while (true)
            {
                int hit = text.IndexOf(needle, cursor, StringComparison.Ordinal);
                if (hit < 0)
                {
                    return null;
                }

                cursor = hit + needle.Length;

                // The assignment must start a statement/expression, not be the
                // tail of a longer identifier.
                if (hit > 0)
                {
                    char before = text[hit - 1];
                    if (char.IsLetterOrDigit(before) || before == '_' || before == '$')
                    {
                        continue;
                    }
                }

                int literalStart = hit + needle.Length;
                int literalEnd = FindTemplateEnd(text, literalStart);
                if (literalEnd < 0)
                {
                    return null;
                }

                return Unescape(text.Substring(literalStart, literalEnd - literalStart));
            }
        }

        private static int FindTemplateEnd(string text, int start)
        {
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\\')
                {
                    i++;
                    continue;
                }

                if (c == '`')
                {
                    return i;
                }

                if (c == '$' && i + 1 < text.Length && text[i + 1] == '{')
                {
                    return -1;
                }

                if (c == '\n' || c == '\r')
                {
                    return -1;
                }
            }

            return -1;
        }

        private static string Unescape(string value)
        {
            if (value.IndexOf('\\') < 0)
            {
                return value;
            }

            var builder = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\\' && i + 1 < value.Length)
                {
                    char next = value[++i];
                    switch (next)
                    {
                        case 'n': builder.Append('\n'); break;
                        case 'r': builder.Append('\r'); break;
                        case 't': builder.Append('\t'); break;
                        default: builder.Append(next); break;
                    }
                }
                else
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }
    }
}
