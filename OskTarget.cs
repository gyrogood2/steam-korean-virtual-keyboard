using System;

namespace SteamOskKorean
{
    /// <summary>
    /// Decides which Steam CEF target is really the on-screen keyboard window.
    /// Only the keyboard window is ever inspected or touched: SIX's desktop
    /// virtual-menu overlay, the Steam UI pages and SharedJSContext are never
    /// candidates.
    /// </summary>
    internal static class OskTarget
    {
        // Targets that must never be touched even if a title happens to match.
        private static readonly string[] ExcludedTitleMarkers =
        {
            "SIX Desktop Overlay",
            "virtualmenus_uid",
            "SharedJSContext"
        };

        public static bool IsCandidate(CdpTarget target)
        {
            if (target == null
                || !string.Equals(target.Type, "page", StringComparison.Ordinal)
                || string.IsNullOrEmpty(target.WebSocketUrl))
            {
                return false;
            }

            string title = target.Title ?? string.Empty;

            foreach (string excluded in ExcludedTitleMarkers)
            {
                if (title.IndexOf(excluded, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return false;
                }
            }

            // SIX's desktop overlay popup and the Steam overlay popups use
            // internal names such as "virtualmenus_uid41" or "MainMenu_uid41".
            if (title.EndsWith("_uid0", StringComparison.OrdinalIgnoreCase)
                || title.IndexOf("_uid", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            return OskTitles.IsOskTitle(title);
        }

        public static string Describe(CdpTarget target)
        {
            if (target == null)
            {
                return "(null)";
            }

            string title = target.Title ?? string.Empty;
            return title.Length > 0 ? title : (target.Id ?? "(no title)");
        }
    }
}
