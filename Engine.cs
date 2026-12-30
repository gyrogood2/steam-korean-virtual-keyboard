using System;
using System.Collections.Generic;
using System.Threading;

namespace SteamOskKorean
{
    internal enum AppMode
    {
        Off,
        Full,
        Pure
    }

    /// <summary>
    /// Owns the injection loop, the per-window Korean state, the input mode
    /// (SIX / vanilla) and the public operations used by the control server.
    /// </summary>
    internal sealed class Engine
    {
        private const int AutoDetectIntervalMs = 3000;

        private readonly InputService _input;
        private readonly VirtualKeyboardInjector _injector;
        private readonly object _sync = new object();
        private readonly Dictionary<IntPtr, bool> _states = new Dictionary<IntPtr, bool>();

        private bool _lastKnown = true;
        private bool _globalKorean = true;
        private AppMode _mode = AppMode.Off;
        private InputMode _inputSetting = InputMode.Auto;
        private InputMode _effectiveInput = InputMode.Vanilla;
        private bool _inputResolved;
        private long _lastAutoCheckMs;
        private Thread _injectThread;
        private volatile bool _running;

        public Engine(InputService input, VirtualKeyboardInjector injector, InputMode inputMode)
        {
            _input = input;
            _injector = injector;
            _inputSetting = inputMode;
        }

        public AppMode Mode
        {
            get { lock (_sync) { return _mode; } }
        }

        public InputMode InputSetting
        {
            get { lock (_sync) { return _inputSetting; } }
        }

        public InputMode EffectiveInput
        {
            get { lock (_sync) { return _effectiveInput; } }
        }

        /// <summary>Current Korean/English state for the focused window.</summary>
        public bool IsKorean
        {
            get
            {
                if (Mode == AppMode.Full)
                {
                    IntPtr foreground = GetForegroundTarget();
                    return foreground != IntPtr.Zero ? GetState(foreground) : _lastKnown;
                }

                lock (_sync)
                {
                    return _globalKorean;
                }
            }
        }

        public void Start(AppMode mode)
        {
            // Stop() also restores the injected UI, which costs a network round
            // trip. Skip it on the very first start so launch stays instant.
            if (_running)
            {
                Stop();
            }

            lock (_sync)
            {
                _mode = mode;
            }

            _running = true;
            _injectThread = new Thread(InjectLoop);
            _injectThread.IsBackground = true;
            _injectThread.Name = "osk-injector";
            _injectThread.Start();

            if (mode == AppMode.Full)
            {
                _input.StartTracking(OnPhysicalHangul);
            }

            Log.Info("engine start mode=" + mode);
        }

        public void Stop()
        {
            _running = false;
            _input.StopTracking();

            // Let an in-flight CDP round finish so the old loop cannot race
            // with RestoreAll or with a quick Off -> On toggle.
            Thread thread = _injectThread;
            _injectThread = null;
            if (thread != null && thread != Thread.CurrentThread)
            {
                thread.Join(2500);
            }

            // Restoring needs a live Steam page. When Steam is gone there is
            // nothing to undo, and probing would only delay the exit.
            if (Diagnostics.IsSteamRunning())
            {
                _injector.RestoreAll();
            }

            lock (_sync)
            {
                _mode = AppMode.Off;
                _inputResolved = false;
            }

            Log.Info("engine stop");
        }

        public void SetInputMode(InputMode mode)
        {
            bool changed;
            lock (_sync)
            {
                changed = _inputSetting != mode;
                _inputSetting = mode;
                _inputResolved = false;
            }

            if (changed)
            {
                Log.Info("input mode selected: " + InputModeName(mode));
            }
        }

        /// <summary>
        /// Toggles the state. When <paramref name="sendKey"/> is true the actual
        /// Windows 한/영 key is sent; otherwise only the label state changes.
        /// </summary>
        public bool Toggle(bool sendKey)
        {
            IntPtr foreground = GetForegroundTarget();
            bool korean;

            if (Mode == AppMode.Full)
            {
                korean = !(foreground != IntPtr.Zero ? GetState(foreground) : _lastKnown);
                SetState(foreground, korean);
            }
            else
            {
                lock (_sync)
                {
                    _globalKorean = !_globalKorean;
                    korean = _globalKorean;
                }
            }

            if (sendKey)
            {
                _input.SendHangul();
            }

            Log.Info((sendKey ? "hangul" : "flip") + " -> " + (korean ? "ko" : "en"));
            return korean;
        }

        /// <summary>
        /// Vanilla input mode only: forwards one ASCII letter from the OSK.
        /// Returns false in SIX/Off mode so the page hook falls back to Steam.
        /// </summary>
        public bool SendLetter(char letter)
        {
            if (Mode != AppMode.Off && EffectiveInput == InputMode.Vanilla)
            {
                _input.SendLetter(letter);
                return true;
            }

            return false;
        }

        private void InjectLoop()
        {
            while (_running)
            {
                try
                {
                    if (!_running)
                    {
                        break;
                    }

                    InputMode desired = ResolveInputMode();

                    lock (_sync)
                    {
                        if (!_inputResolved || desired != _effectiveInput)
                        {
                            _effectiveInput = desired;
                            _inputResolved = true;
                            Log.Info("input mode: " + InputModeName(_inputSetting)
                                     + " -> " + (desired == InputMode.Six ? "SIX" : "vanilla"));
                        }
                    }

                    _injector.InjectAll(desired == InputMode.Vanilla);
                }
                catch (Exception exception)
                {
                    Log.Error("inject loop", exception);
                }

                Thread.Sleep(Config.InjectIntervalMs);
            }
        }

        private InputMode ResolveInputMode()
        {
            InputMode setting;
            lock (_sync)
            {
                setting = _inputSetting;
            }

            if (setting == InputMode.Six)
            {
                return InputMode.Six;
            }

            if (setting == InputMode.Vanilla)
            {
                return InputMode.Vanilla;
            }

            // Auto: ask SIX at a modest interval so startup and OSK open stay fast.
            long now = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
            lock (_sync)
            {
                if (_inputResolved && now - _lastAutoCheckMs < AutoDetectIntervalMs)
                {
                    return _effectiveInput;
                }

                _lastAutoCheckMs = now;
            }

            SixKeyboardState six = Diagnostics.ReadSixKeyboardState();
            if (six == SixKeyboardState.EnabledForDesktop)
            {
                return InputMode.Six;
            }

            if (six == SixKeyboardState.Disabled || six == SixKeyboardState.EnabledWithoutDesktopKeyboard)
            {
                return InputMode.Vanilla;
            }

            // SIX API unreachable: never install the letter hook when SIX is
            // present but only temporarily unreachable; without SIX files the
            // vanilla mode is the right choice.
            string steam = DebugSetup.FindSteamPath(null);
            if (!Diagnostics.IsSixInstalled(steam))
            {
                return InputMode.Vanilla;
            }

            lock (_sync)
            {
                return _inputResolved ? _effectiveInput : InputMode.Six;
            }
        }

        private static string InputModeName(InputMode mode)
        {
            switch (mode)
            {
                case InputMode.Six: return "six";
                case InputMode.Vanilla: return "vanilla";
                default: return "auto";
            }
        }

        private void OnPhysicalHangul(IntPtr window)
        {
            SetState(window, !GetState(window));
        }

        private IntPtr GetForegroundTarget()
        {
            IntPtr foreground = _input.ForegroundWindow;
            return _input.IsOskWindow(foreground) ? IntPtr.Zero : foreground;
        }

        private bool GetState(IntPtr window)
        {
            lock (_sync)
            {
                bool value;
                if (_states.TryGetValue(window, out value))
                {
                    return value;
                }

                value = _input.ReadImeState(window);
                _states[window] = value;
                _lastKnown = value;
                return value;
            }
        }

        private void SetState(IntPtr window, bool value)
        {
            lock (_sync)
            {
                if (window != IntPtr.Zero)
                {
                    _states[window] = value;
                }

                _lastKnown = value;
            }
        }
    }
}
