using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SteamOskKorean
{
    /// <summary>
    /// Injects the Hangul label payload into the Steam on-screen keyboard page
    /// and removes it again. No keyboard/mouse output is intercepted: every key
    /// the keyboard emits keeps going through Steam Input (and SIX) untouched.
    /// </summary>
    internal sealed class VirtualKeyboardInjector
    {
        // Only installed into the page that already looks like the Steam OSK.
        private const string ProbeExpression =
            "(document.querySelector('[data-key=VKMove],[data-key=VKPaste],[data-key=SwitchKeys_Steam]')?'1':'')";

        private const string RestoreExpression =
            "(function(){try{if(window.__oskKoCleanup)window.__oskKoCleanup();}catch(e){}return 'r';})()";

        private const int InstalledRecheckMs = 2000;
        private const int ProbeRetryMs = 1200;
        private const int ErrorBackoffMs = 5000;

        private readonly CdpClient _cdp;
        private readonly string _payload;
        private readonly string _installedCheck;
        private readonly Dictionary<string, OskState> _states = new Dictionary<string, OskState>();
        private long _lastUnavailableLogMs;

        private sealed class OskState
        {
            public string Title;
            public long LastAttemptMs;
            public long NextTryMs;
            public int Failures;
            public bool Installed;
            public bool ProbeFailedLogged;
        }

        public VirtualKeyboardInjector(CdpClient cdp, string payload, string token)
        {
            _cdp = cdp;
            _payload = payload;
            _installedCheck = BuildInstalledCheck(payload, token);
        }

        /// <summary>
        /// Checks the target list for the on-screen keyboard page and makes
        /// sure the label payload is installed there. Other CEF pages are not
        /// connected to at all.
        /// </summary>
        public void InjectAll()
        {
            IList<CdpTarget> targets;
            try
            {
                targets = _cdp.GetTargets();
            }
            catch (Exception exception)
            {
                long now = NowMs();
                if (now - _lastUnavailableLogMs >= 60000)
                {
                    _lastUnavailableLogMs = now;
                    Log.Warn("cdp unavailable: " + exception.Message);
                }

                return;
            }

            long stamp = NowMs();
            var live = new HashSet<string>();

            foreach (CdpTarget target in targets)
            {
                if (!OskTarget.IsCandidate(target))
                {
                    continue;
                }

                live.Add(target.WebSocketUrl);

                OskState state;
                if (!_states.TryGetValue(target.WebSocketUrl, out state))
                {
                    state = new OskState { Title = OskTarget.Describe(target) };
                    _states[target.WebSocketUrl] = state;
                    Log.Info("osk target found: " + state.Title);
                }

                if (stamp < state.NextTryMs)
                {
                    continue;
                }

                state.LastAttemptMs = stamp;

                try
                {
                    if (_cdp.Evaluate(target, ProbeExpression) != "1")
                    {
                        // The title matched but the keyboard DOM is not there
                        // yet (still loading) or the title was misleading.
                        state.Failures++;
                        state.NextTryMs = stamp + ProbeRetryMs;
                        if (!state.ProbeFailedLogged)
                        {
                            state.ProbeFailedLogged = true;
                            Log.Info("not an osk page (dom check failed): " + state.Title);
                        }

                        continue;
                    }

                    state.ProbeFailedLogged = false;
                    state.Failures = 0;

                    if (_cdp.Evaluate(target, _installedCheck) == "u")
                    {
                        state.Installed = true;
                        state.NextTryMs = stamp + InstalledRecheckMs;
                        continue;
                    }

                    string result = _cdp.Evaluate(target, _payload);
                    if (result != null && result.IndexOf("installed", StringComparison.Ordinal) >= 0)
                    {
                        state.Installed = true;
                        Log.Info("osk ui installed: " + state.Title + " => " + result);
                    }
                    else if (result != null && result.IndexOf("already", StringComparison.Ordinal) >= 0)
                    {
                        state.Installed = true;
                    }

                    state.NextTryMs = stamp + InstalledRecheckMs;
                }
                catch (Exception exception)
                {
                    state.Failures++;
                    state.NextTryMs = stamp + (state.Failures >= 3 ? 60000 : ErrorBackoffMs);
                    if (state.Failures == 1 || state.Failures % 12 == 0)
                    {
                        Log.Warn("osk evaluate failed (" + state.Title + "): "
                                 + exception.GetType().Name + ": " + exception.Message);
                    }
                }
            }

            if (_states.Count > 0)
            {
                var closed = new List<string>();
                foreach (string url in _states.Keys)
                {
                    if (!live.Contains(url))
                    {
                        closed.Add(url);
                    }
                }

                foreach (string url in closed)
                {
                    OskState state = _states[url];
                    _states.Remove(url);
                    if (state.Installed)
                    {
                        Log.Info("osk target closed: " + state.Title);
                    }
                }
            }
        }

        /// <summary>Removes the injected labels from the keyboard page(s).</summary>
        public void RestoreAll()
        {
            _states.Clear();
            _lastUnavailableLogMs = 0;

            IList<CdpTarget> targets;
            try
            {
                targets = _cdp.GetTargets();
            }
            catch (Exception)
            {
                return;
            }

            foreach (CdpTarget target in targets)
            {
                if (!OskTarget.IsCandidate(target))
                {
                    continue;
                }

                try
                {
                    _cdp.Evaluate(target, RestoreExpression);
                    Log.Info("restored " + OskTarget.Describe(target));
                }
                catch (Exception exception)
                {
                    Log.Warn("restore failed (" + OskTarget.Describe(target) + "): " + exception.Message);
                }
            }
        }

        private static long NowMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private static string BuildInstalledCheck(string payload, string token)
        {
            Match match = Regex.Match(payload, @"var VERSION = (\d+)");
            if (!match.Success)
            {
                return "(window.__oskKo ? 'u' : '')";
            }

            // The version alone is not enough: a payload injected by a previous
            // process carries a dead token and must be replaced.
            return "(window.__oskKo && window.__oskKo.version === "
                 + match.Groups[1].Value
                 + " && window.__oskKo.token === '" + token + "' ? 'u' : '')";
        }
    }
}
