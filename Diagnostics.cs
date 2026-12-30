using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SteamOskKorean
{
    internal enum SixKeyboardState
    {
        Unknown,
        Disabled,
        EnabledWithoutDesktopKeyboard,
        EnabledForDesktop
    }

    /// <summary>Human-readable connection status for the tray menu and SIX detection.</summary>
    internal static class Diagnostics
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        public static string Describe(AppMode mode, InputMode inputMode, InputMode effective)
        {
            bool steamRunning = IsSteamRunning();
            bool marker = DebugSetup.IsReady();
            bool reachable = CdpClient.IsReachable();
            SixKeyboardState six = ReadSixKeyboardState();

            var text = new StringBuilder();
            text.AppendLine("Steam 실행: " + (steamRunning ? "예" : "아니오"));
            text.AppendLine("표시 파일: " + (marker ? "있음" : "없음"));
            text.AppendLine("디버그 포트: " + DescribeEndpoint(reachable));
            text.AppendLine("SIX System Keyboard: " + DescribeSix(six));
            text.AppendLine("입력 방식: " + InputModeLabel(inputMode) + " → 실제 " + EffectiveLabel(effective));
            text.AppendLine("현재 모드: " + ModeLabel(mode));
            text.AppendLine();

            if (!reachable)
            {
                if (!steamRunning)
                {
                    text.AppendLine("Steam이 실행되어 있지 않습니다.");
                    text.AppendLine("Steam을 실행한 뒤 다시 확인해 주세요.");
                }
                else if (!marker)
                {
                    text.AppendLine("Steam 표시 파일이 없습니다.");
                    text.AppendLine("Steam을 완전히 종료한 뒤");
                    text.AppendLine("바탕화면의 \"Steam (Korean)\" 바로가기로 실행하세요.");
                    text.AppendLine("(관리자 권한 없이 디버그 옵션으로 Steam을 켭니다.)");
                }
                else
                {
                    text.AppendLine("Steam이 실행 중이지만 연결 통로가 닫혀 있습니다.");
                    text.AppendLine("Steam을 트레이 메뉴에서 완전히 종료한 뒤");
                    text.AppendLine("다시 실행해 주세요.");
                    text.AppendLine();
                    text.AppendLine("(Steam은 켤 때만 표시 파일을 읽습니다.)");
                }
            }
            else
            {
                text.AppendLine("Steam 연결: 정상");
                text.AppendLine("Steam에서 가상 키보드를 열면 자모 표시가 나타납니다.");
            }

            text.AppendLine();
            if (effective == InputMode.Six)
            {
                text.AppendLine("SIX 방식: OSK 글자를 가로채지 않고 Steam 원래 경로로 보냅니다.");
                if (six != SixKeyboardState.EnabledForDesktop)
                {
                    text.AppendLine("[주의] SIX System Keyboard(Desktop)가 켜져 있지 않습니다.");
                    text.AppendLine("SIX 설정 → System Keyboard & Mouse → Desktop 조건(keyboard)이");
                    text.AppendLine("켜져 있어야 글자가 실제 키보드 스캔코드로 나가 한글 IME가 조합됩니다.");
                }
            }
            else
            {
                text.AppendLine("순정 방식: 영문자만 가로채 실제 키 이벤트로 보냅니다.");
                text.AppendLine("(SIX 없이 쓰는 일반 Steam 환경)");
            }

            return text.ToString();
        }

        public static string DescribeSixSummary()
        {
            return DescribeSix(ReadSixKeyboardState());
        }

        public static bool IsSteamRunning()
        {
            try
            {
                return Process.GetProcessesByName("steam").Length > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool IsSixInstalled(string steamPath)
        {
            try
            {
                return !string.IsNullOrEmpty(steamPath)
                       && File.Exists(Path.Combine(steamPath, "SteamInputExtended.dll"));
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// SIX's local API port: default 5118, overridden by "api_port" in
        /// SteamInputExtended.toml when the user changed it.
        /// </summary>
        public static int ReadSixApiPort(string steamPath)
        {
            try
            {
                if (!string.IsNullOrEmpty(steamPath))
                {
                    string toml = Path.Combine(steamPath, Config.SixTomlFileName);
                    if (File.Exists(toml))
                    {
                        string text = File.ReadAllText(toml, Encoding.UTF8);
                        Match match = Regex.Match(text, @"(?m)^\s*api_port\s*=\s*(\d+)");
                        int port;
                        if (match.Success
                            && int.TryParse(match.Groups[1].Value, out port)
                            && port > 0 && port <= 65535)
                        {
                            return port;
                        }
                    }
                }
            }
            catch (Exception)
            {
            }

            return Config.DefaultSixApiPort;
        }

        public static SixKeyboardState ReadSixKeyboardState()
        {
            try
            {
                string steamPath = DebugSetup.FindSteamPath(null);
                int port = ReadSixApiPort(steamPath);

                var request = (HttpWebRequest)WebRequest.Create(Config.SixConfigUrl(port));
                request.Timeout = 1200;
                request.Proxy = null;
                request.Method = "GET";

                string body;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    body = reader.ReadToEnd();
                }

                var root = Serializer.DeserializeObject(body) as Dictionary<string, object>;
                var config = GetMap(root, "Config");
                var steamInput = GetMap(config, "SteamInput");
                var kbm = GetMap(steamInput, "SystemKeyboardMouse");
                if (kbm == null)
                {
                    return SixKeyboardState.Unknown;
                }

                object enabledValue;
                bool enabled = kbm.TryGetValue("Enabled", out enabledValue)
                               && enabledValue is bool
                               && (bool)enabledValue;
                if (!enabled)
                {
                    return SixKeyboardState.Disabled;
                }

                object raw;
                if (kbm.TryGetValue("Options", out raw))
                {
                    var array = raw as object[];
                    if (array != null)
                    {
                        foreach (object item in array)
                        {
                            var option = item as Dictionary<string, object>;
                            if (option == null)
                            {
                                continue;
                            }

                            if (IsDesktopKeyboardOption(
                                    GetString(option, "type"),
                                    GetString(option, "appname"),
                                    GetString(option, "appid")))
                            {
                                return SixKeyboardState.EnabledForDesktop;
                            }
                        }
                    }
                }

                return SixKeyboardState.EnabledWithoutDesktopKeyboard;
            }
            catch (Exception)
            {
                return SixKeyboardState.Unknown;
            }
        }

        /// <summary>
        /// Mirrors SIX's systemkeyboardmouse condition matching for the Desktop
        /// pseudo app (appid 413080, appname "Desktop", or a "*" wildcard).
        /// </summary>
        internal static bool IsDesktopKeyboardOption(string type, string appname, string appid)
        {
            if (!string.Equals(type, "keyboard", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (string.Equals(appname, "Desktop", StringComparison.OrdinalIgnoreCase)
                || string.Equals(appname, "*", StringComparison.Ordinal))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(appid)
                && string.Equals(appid.Trim(), Config.DesktopAppId.ToString(), StringComparison.Ordinal))
            {
                return true;
            }

            return false;
        }

        private static string DescribeSix(SixKeyboardState state)
        {
            switch (state)
            {
                case SixKeyboardState.EnabledForDesktop:
                    return "켜짐 (Desktop 키보드 리다이렉트)";
                case SixKeyboardState.EnabledWithoutDesktopKeyboard:
                    return "켜짐 (Desktop 키보드 조건 없음)";
                case SixKeyboardState.Disabled:
                    return "꺼짐";
                default:
                    return "확인 못 함 (SIX API 응답 없음)";
            }
        }

        private static string DescribeEndpoint(bool reachable)
        {
            if (!reachable)
            {
                return "연결 안 됨";
            }

            string endpoint = CdpClient.LastEndpoint;
            if (string.IsNullOrEmpty(endpoint))
            {
                return "연결됨";
            }

            return "연결됨 (" + endpoint.Replace("http://", string.Empty).Replace("/json/list", string.Empty) + ")";
        }

        private static Dictionary<string, object> GetMap(Dictionary<string, object> source, string key)
        {
            if (source == null)
            {
                return null;
            }

            object value;
            return source.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
        }

        private static string GetString(Dictionary<string, object> source, string key)
        {
            object value;
            return source.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : null;
        }

        private static string ModeLabel(AppMode mode)
        {
            if (mode == AppMode.Full)
            {
                return "자동(창별 한/영 추적)";
            }

            if (mode == AppMode.Pure)
            {
                return "수동";
            }

            return "Off";
        }

        private static string InputModeLabel(InputMode mode)
        {
            switch (mode)
            {
                case InputMode.Six: return "SIX";
                case InputMode.Vanilla: return "순정";
                default: return "자동";
            }
        }

        private static string EffectiveLabel(InputMode mode)
        {
            return mode == InputMode.Six ? "SIX" : "순정";
        }
    }
}
