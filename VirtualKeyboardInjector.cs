using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SteamOskKorean
{
    /// <summary>
    /// Injects the Hangul label payload into the Steam on-screen keyboard page
    /// and removes it again. In SIX mode no keyboard output is touched at all.
    /// In vanilla mode the ASCII-letter hook is installed ONLY in the single
    /// SharedJSContext target; other Steam UI pages are never touched.
    /// </summary>
    internal sealed class VirtualKeyboardInjector
    {
        // Only installed into the page that already looks like the Steam OSK.
        private const string ProbeExpression =
            "(document.querySelector('[data-key=VKMove],[data-key=VKPaste],[data-key=SwitchKeys_Steam]')?'1':'')";

        private const string RestoreExpression =
            "(function(){try{if(window.__oskKoCleanup)window.__oskKoCleanup();}catch(e){}return 'r';})()";

        private const string RestoreKeyHookExpression =
            "(function(){try{var I=window.SteamClient&&window.SteamClient.Input;" +
            "if(I&&I.__oskKoKeyHook){if(typeof I.__oskKoKeyOriginal==='function')I.ControllerKeyboardSendText=I.__oskKoKeyOriginal;" +
            "I.__oskKoKeyHook=false;I.__oskKoKeyOriginal=null;}" +
            "if(I&&I.__sixKeyHook){if(typeof I.__sixKeyOriginal==='function')I.ControllerKeyboardSendText=I.__sixKeyOriginal;" +
            "I.__sixKeyHook=false;I.__sixKeyOriginal=null;}" +
            "}catch(e){}return 'r';})()";

        private const int InstalledRecheckMs = 2000;
        private const int ProbeRetryMs = 1200;
        private const int ErrorBackoffMs = 5000;
        private const int KeyHookRecheckMs = 3000;

        private readonly CdpClient _cdp;
        private readonly string _payload;
        private readonly string _installedCheck;
        private readonly string _keyHookExpression;
        private readonly Dictionary<string, OskState> _states = new Dictionary<string, OskState>();
        private readonly object _sync = new object();
        private long _lastUnavailableLogMs;
        private long _nextKeyHookAttemptMs;
        private long _lastKeyHookErrorLogMs;
        private bool _keyHookInstalled;
        private bool _keyHookCheckedOnce;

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
            _keyHookExpression = BuildKeyHookExpression(token);
        }

        /// <summary>
        /// Checks the target list for the on-screen keyboard page and makes
        /// sure the label payload is installed there. Other CEF pages are not
        /// connected to at all. <paramref name="vanillaLetters"/> installs the
        /// ASCII-letter hook in SharedJSContext; when false any hook is removed.
        /// </summary>
        public void InjectAll(bool vanillaLetters)
        {
            lock (_sync)
            {
                InjectAllLocked(vanillaLetters);
            }
        }

        private void InjectAllLocked(bool vanillaLetters)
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

            if (vanillaLetters)
            {
                _keyHookCheckedOnce = false;
                EnsureKeyHook(targets, stamp);
            }
            else if (_keyHookInstalled || !_keyHookCheckedOnce)
            {
                // SIX mode: remove a hook left behind by vanilla mode or by a
                // previous process that was killed while vanilla mode was on.
                if (RestoreKeyHook(targets, _keyHookInstalled))
                {
                    _keyHookCheckedOnce = true;
                }
            }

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

        /// <summary>Removes the injected labels and the letter hook.</summary>
        public void RestoreAll()
        {
            lock (_sync)
            {
                RestoreAllLocked();
            }
        }

        private void RestoreAllLocked()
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

            RestoreKeyHook(targets, false);
            _keyHookCheckedOnce = false;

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

        private void EnsureKeyHook(IList<CdpTarget> targets, long now)
        {
            if (now < _nextKeyHookAttemptMs)
            {
                return;
            }

            CdpTarget context = FindSharedJsContext(targets);
            if (context == null)
            {
                _nextKeyHookAttemptMs = now + 1000;
                return;
            }

            try
            {
                string result = _cdp.Evaluate(context, _keyHookExpression);
                if (result == "installed" || result == "refreshed")
                {
                    _keyHookInstalled = true;
                    Log.Info("letter key hook " + result);
                    _nextKeyHookAttemptMs = now + KeyHookRecheckMs;
                }
                else if (result == "already")
                {
                    _keyHookInstalled = true;
                    _nextKeyHookAttemptMs = now + KeyHookRecheckMs;
                }
                else if (result == "skip")
                {
                    // SharedJSContext is not ready yet; try again shortly.
                    _keyHookInstalled = false;
                    _nextKeyHookAttemptMs = now + 1000;
                }
                else
                {
                    _nextKeyHookAttemptMs = now + 5000;
                    if (now - _lastKeyHookErrorLogMs >= 60000)
                    {
                        _lastKeyHookErrorLogMs = now;
                        Log.Warn("letter key hook result: " + (result ?? "(null)"));
                    }
                }
            }
            catch (Exception exception)
            {
                _nextKeyHookAttemptMs = now + 5000;
                if (now - _lastKeyHookErrorLogMs >= 60000)
                {
                    _lastKeyHookErrorLogMs = now;
                    Log.Warn("letter key hook failed: " + exception.GetType().Name + ": " + exception.Message);
                }
            }
        }

        private bool RestoreKeyHook(IList<CdpTarget> targets, bool log)
        {
            CdpTarget context = FindSharedJsContext(targets);
            if (context == null)
            {
                return false;
            }

            try
            {
                _cdp.Evaluate(context, RestoreKeyHookExpression);
            }
            catch (Exception exception)
            {
                if (log)
                {
                    Log.Warn("letter key hook restore failed: " + exception.Message);
                }

                return false;
            }

            if (_keyHookInstalled && log)
            {
                Log.Info("letter key hook restored");
            }

            _keyHookInstalled = false;
            _nextKeyHookAttemptMs = 0;
            return true;
        }

        private static CdpTarget FindSharedJsContext(IList<CdpTarget> targets)
        {
            foreach (CdpTarget target in targets)
            {
                if (string.Equals(target.Type, "page", StringComparison.Ordinal)
                    && string.Equals(target.Title, "SharedJSContext", StringComparison.Ordinal)
                    && !string.IsNullOrEmpty(target.WebSocketUrl))
                {
                    return target;
                }
            }

            return null;
        }

        private static string BuildKeyHookExpression(string token)
        {
            // Vanilla mode only: ASCII letters are forwarded to the local server,
            // which sends real key events so the Windows IME composes Hangul.
            // The token stays inline so a hook left behind by a killed process
            // can be told apart from the live one.
            return "(function(){try{var I=window.SteamClient&&window.SteamClient.Input;" +
                "if(!I||typeof I.ControllerKeyboardSendText!=='function')return 'skip';" +
                "if(I.__sixKeyHook){if(typeof I.__sixKeyOriginal==='function')I.ControllerKeyboardSendText=I.__sixKeyOriginal;" +
                "I.__sixKeyHook=false;I.__sixKeyOriginal=null;}" +
                "var stale=false;" +
                "if(I.__oskKoKeyHook){" +
                "var s=String(I.ControllerKeyboardSendText);" +
                "if(s.indexOf('" + token + "')>=0)return 'already';" +
                "if(s.indexOf('127.0.0.1:8793')>=0&&typeof I.__oskKoKeyOriginal==='function')I.ControllerKeyboardSendText=I.__oskKoKeyOriginal;" +
                "I.__oskKoKeyHook=false;I.__oskKoKeyOriginal=null;stale=true;}" +
                "var o=I.ControllerKeyboardSendText;" +
                "I.ControllerKeyboardSendText=function(x){" +
                "if(typeof x==='string'&&x.length===1&&/[A-Za-z]/.test(x)){" +
                "try{fetch('http://127.0.0.1:8793/key?t=" + token + "&c='+encodeURIComponent(x))" +
                ".then(function(r){if(!r.ok)o.call(I,x);})" +
                ".catch(function(){o.call(I,x);});}catch(e){o.call(I,x);}" +
                "return;}" +
                "return o.call(I,x);};" +
                "I.__oskKoKeyHook=true;I.__oskKoKeyOriginal=o;" +
                "return stale?'refreshed':'installed';" +
                "}catch(e){return 'e';}})()";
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
