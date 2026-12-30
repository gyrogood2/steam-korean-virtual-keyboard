using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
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

    /// <summary>Human-readable connection status for the tray menu.</summary>
    internal static class Diagnostics
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        public static string Describe(AppMode mode)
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

            if (six != SixKeyboardState.EnabledForDesktop)
            {
                text.AppendLine();
                text.AppendLine("[주의] SIX System Keyboard(Desktop)가 켜져 있지 않습니다.");
                text.AppendLine("SIX 설정 → System Keyboard & Mouse →");
                text.AppendLine("Desktop 조건(keyboard)이 켜져 있어야");
                text.AppendLine("글자가 실제 키보드 스캔코드로 나가 한글 IME가 조합됩니다.");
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

        public static SixKeyboardState ReadSixKeyboardState()
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(Config.SixConfigUrl);
                request.Timeout = 1500;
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

                            string type = GetString(option, "type");
                            if (!string.Equals(type, "keyboard", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            string appname = GetString(option, "appname");
                            string appid = GetString(option, "appid");
                            if (string.Equals(appname, "Desktop", StringComparison.OrdinalIgnoreCase)
                                || appid == "413080")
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
                return "자동";
            }

            if (mode == AppMode.Pure)
            {
                return "수동";
            }

            return "Off";
        }
    }
}
