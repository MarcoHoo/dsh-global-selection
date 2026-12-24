// AppHost.cs - wires the stdio bridge, selection controller, tray and system theme.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DshScreenKit
{
    internal sealed partial class AppHost : IDisposable
    {
        private readonly HostBridge _bridge;
        private readonly HelperConfig _cfg = new HelperConfig();
        private readonly Dispatcher _dispatcher;
        private readonly string _iconPath;
        private readonly string _dshExe;
        private readonly bool _devMode;

        private SelectionController _controller;
        private ScreenshotController _screenshot;
        private PinManager _pins;
        private TrayService _tray;
        private HotkeyManager _hotkeys;
        private int _configRevision;
        private string _captureToken;
        private IntPtr _captureWindow;
        private int _captureStarted;
        private Application _app;
        private bool _started;
        private bool _unsupportedHost;
        private bool _disposed;
        private int _exitRequested;
        private bool _themeHooked;
        private UserPreferenceChangedEventHandler _themeHandler;

        public AppHost(Stream stdin, Stream stdout, Dispatcher dispatcher, string iconPath, string dshExe, bool devMode)
        {
            _dispatcher = dispatcher;
            _iconPath = iconPath ?? "";
            _dshExe = dshExe ?? "";
            _devMode = devMode;
            _bridge = new HostBridge(stdin, stdout, OnReaderMessage, OnReaderEof);
        }

        public HelperConfig Config { get { return _cfg; } }
        public SelectionController Controller { get { return _controller; } }
        public ScreenshotController Screenshot { get { return _screenshot; } }
        public HostBridge Bridge { get { return _bridge; } }
        public bool DevMode { get { return _devMode; } }
        public string LogPath { get { return Log.PathName; } }

        public void AttachApplication(Application app) { _app = app; }

        public void Start()
        {
            if (_started) return;
            _started = true;
            try
            {
                if (!string.IsNullOrEmpty(_dshExe))
                {
                    try { AppRules.DshExeName = Path.GetFileNameWithoutExtension(_dshExe); } catch { }
                }
                else
                {
                    AppRules.DshExeName = "DeepSeek Harness";
                }
                AppDiagnostics.Install();
                _bridge.Start();
                Log.Info("startup: initializing (dev=" + _devMode + " dshExe=" + (string.IsNullOrEmpty(_dshExe) ? "(none)" : "set") + " icon=" + (string.IsNullOrEmpty(_iconPath) ? "(none)" : "set") + ")");

                Palette palette = Theme.Resolve(_cfg.Appearance);
                _controller = new SelectionController(_bridge, _cfg, palette, Path.Combine(Log.DataDirectory, "selection-rules.json"));
                _controller.AppPaused = delegate(string app)
                {
                    if (!_devMode && _tray != null)
                        _tray.ShowBalloon(UiText.T("appTitle"), UiText.T("policyNotice").Replace("{app}", app + ".exe"));
                };
                _screenshot = new ScreenshotController(_bridge, _cfg, _controller, delegate(string title, string text)
                {
                    if (_tray != null) _tray.ShowBalloon(title, text);
                });
                _pins = new PinManager(_bridge, _cfg, delegate(string title, string text)
                {
                    if (_tray != null) _tray.ShowBalloon(title, text);
                }, delegate { return _screenshot != null && _screenshot.IsActive; }, delegate { return _screenshot != null && _screenshot.TryPinFromShortcut(); });
                _screenshot.Pins = _pins;
                _hotkeys = new HotkeyManager(_controller.Shortcut, _screenshot.Shortcut,
                    _screenshot.RecordingShortcut, _pins.PinShortcut, _pins.ClickThroughShortcut);
                _hotkeys.Capture = CaptureOwnHotkey;
                _hotkeys.FallbackPath = Path.Combine(Log.DataDirectory, "hotkey-fallbacks.json");
                _tray = new TrayService(
                    delegate { return _controller.CurrentPalette; },
                    delegate { return _cfg; },
                    delegate { return _controller.IsPaused; },
                    TogglePause,
                    OpenDsh,
                    _iconPath,
                    delegate { if (_screenshot != null) _screenshot.StartFromTray(); },
                    delegate { if (_pins != null) _pins.PinFromClipboard(); },
                    delegate { return _pins != null ? _pins.Count : 0; },
                    delegate { return _pins != null && _pins.PinsHidden; },
                    delegate { if (_pins != null) _pins.ToggleHideAllPins(); },
                    delegate { if (_pins != null) _pins.CancelAllClickThrough(); });
                _tray.AttachRecording(_screenshot.Recording);
                _tray.AttachHotkeys(_hotkeys, delegate { UpdateHotkeys("*", null, true); });
                if (_devMode)
                    _tray.HotkeyNotice = delegate(string title, string body) {
                        _bridge.SendDevState(new Dictionary<string, object> {
                            { "type", "dev-hotkey-notice" }, { "title", title }, { "body", body }
                        });
                    };
                _controller.OutsideMouseDown = delegate { if (_tray != null) _tray.CloseMenu(); if (_pins != null) _pins.ClearPinSelection(); };
                _controller.MouseDownObserver = delegate(int mx, int my) { if (_pins != null) _pins.HandlePinMouseDown(mx, my); };
                _controller.TrayMenuOpenProvider = delegate { return _tray != null && _tray.MenuHwnd != IntPtr.Zero; };
                _controller.TrayMenuHwndProvider = delegate { return _tray != null ? _tray.MenuHwnd : IntPtr.Zero; };
                HookSystemTheme();
                bool readyOk = _bridge.SendReady();
                Log.Info("startup: ready sent=" + readyOk + " pid=" + System.Diagnostics.Process.GetCurrentProcess().Id);
            }
            catch (Exception ex)
            {
                Log.Exception("AppHost.Start", ex);
                try { _bridge.SendLog("error", "helper failed to initialize"); } catch { }
            }
        }

        private void HookSystemTheme()
        {
            try
            {
                _themeHandler = new UserPreferenceChangedEventHandler(OnUserPreferenceChanged);
                SystemEvents.UserPreferenceChanged += _themeHandler;
                _themeHooked = true;
            }
            catch (Exception ex) { Log.Exception("hook system theme", ex); }
        }

        private void UnhookSystemTheme()
        {
            if (!_themeHooked) return;
            _themeHooked = false;
            try { SystemEvents.UserPreferenceChanged -= _themeHandler; } catch { }
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            try
            {
                if (_disposed) return;
                _dispatcher.BeginInvoke(new Action(delegate
                {
                    try
                    {
                        if (_disposed || _controller == null) return;
                        if (!string.Equals(_cfg.Appearance, "system", StringComparison.OrdinalIgnoreCase)) return;
                        HelperConfig before = _cfg.Clone();
                        _controller.ApplyConfig(before);
                        if (_tray != null) _tray.Refresh();
                    }
                    catch (Exception ex) { Log.Exception("system theme change", ex); }
                }), DispatcherPriority.Background);
            }
            catch { }
        }

        private bool OpenDsh()
        {
            bool ok = DshLauncher.Open(_dshExe);
            if (!ok) Log.Warn("open-dsh failed: no window / executable");
            return ok;
        }

        // ------------------------------------------------------------------
        // stdin (reader thread) -> UI dispatcher
        // ------------------------------------------------------------------
        private void OnReaderMessage(Dictionary<string, object> msg)
        {
            if (_disposed) return;
            try
            {
                _dispatcher.BeginInvoke(new Action(delegate
                {
                    try { HandleMessage(msg); }
                    catch (Exception ex) { Log.Exception("handle message", ex); }
                }), DispatcherPriority.Normal);
            }
            catch (Exception ex) { Log.Exception("dispatch message", ex); }
        }

        private void OnReaderEof()
        {
            Log.Info("stdin EOF");
            RequestExit("stdin-eof");
        }

        public void RequestExit(string reason)
        {
            if (Interlocked.Exchange(ref _exitRequested, 1) != 0) return;
            Log.Info("exit requested: " + reason);
            StartExitWatchdog();
            try
            {
                _dispatcher.BeginInvoke(new Action(delegate
                {
                    try { Shutdown(); }
                    catch (Exception ex) { Log.Exception("shutdown", ex); }
                    try { if (_app != null) _app.Shutdown(); } catch { }
                }), DispatcherPriority.Send);
            }
            catch (Exception ex)
            {
                Log.Exception("post shutdown", ex);
                try { Shutdown(); } catch { }
                try { Environment.Exit(0); } catch { }
            }
        }

        private void StartExitWatchdog()
        {
            try
            {
                int grace = _screenshot != null && _screenshot.Recording.Active ? 16500 : 5500;
                Thread t = new Thread(delegate()
                {
                    Thread.Sleep(grace);
                    // Should never be needed; guarantees no lingering tray icon/process.
                    try { Environment.Exit(0); } catch { }
                });
                t.IsBackground = true;
                t.Name = "exit-watchdog";
                t.Start();
            }
            catch { }
        }

        private void Shutdown()
        {
            if (_disposed) return;
            _disposed = true;
            UnhookSystemTheme();
            try { if (_hotkeys != null) _hotkeys.Dispose(); } catch (Exception ex) { Log.Exception("dispose hotkeys", ex); }
            try { if (_screenshot != null) _screenshot.Dispose(); } catch (Exception ex) { Log.Exception("dispose screenshot", ex); }
            try { if (_pins != null) _pins.Dispose(); } catch (Exception ex) { Log.Exception("dispose pins", ex); }
            try { if (_controller != null) _controller.Dispose(); } catch (Exception ex) { Log.Exception("dispose controller", ex); }
            try { _bridge.Dispose(); } catch { }
            try { if (_tray != null) _tray.Dispose(); } catch (Exception ex) { Log.Exception("dispose tray", ex); }
            if (!HistoryStore.Flush(1200)) Log.Warn("translation history flush incomplete");
            Log.Info("shutdown complete");
        }

        public void Dispose()
        {
            Shutdown();
        }

        // ------------------------------------------------------------------
        // message handling (UI thread)
        // ------------------------------------------------------------------
        private void HandleMessage(Dictionary<string, object> msg)
        {
            if (_disposed || msg == null) return;
            string type = Json.Str(msg, "type");
            if (string.IsNullOrEmpty(type)) return;

            if (type == "init" && !HostBridge.AcceptsInit(msg))
            {
                _unsupportedHost = true;
                _bridge.SendLog("error", "incompatible host protocol, update the complete plugin bundle");
            }
            if (_unsupportedHost && type != "shutdown") return;

            if (_devMode && type.StartsWith("dev-", StringComparison.Ordinal))
            {
                HandleDev(msg, type);
                return;
            }

            switch (type)
            {
                case "init":
                case "config":
                    ApplyConfigMessage(msg);
                    break;
                case "selection-policy":
                    if (Json.Str(msg, "action") == "listPrograms")
                    {
                        string requestId = Json.Str(msg, "requestId");
                        ThreadPool.QueueUserWorkItem(delegate {
                            string[] programs = null;
                            try { programs = RunningPrograms.Read(); }
                            catch (Exception) { Log.Warn("Unable to enumerate running programs"); }
                            _bridge.SendRunningPrograms(requestId, programs);
                        });
                        break;
                    }
                    string error = _controller.Policy.Update(msg);
                    if (error == null && Json.Str(msg, "action") != "read") _controller.RulesChanged();
                    _bridge.SendSelectionPolicy(Json.Str(msg, "requestId"), error, _controller.Policy);
                    break;
                case "hotkey-retry":
                    UpdateHotkeys(Json.Str(msg, "field") ?? "*", Json.Str(msg, "requestId"), false);
                    break;
                case "hotkey-listen":
                    _captureToken = Json.Str(msg, "token");
                    _captureWindow = Native.GetForegroundWindow();
                    _captureStarted = Environment.TickCount;
                    break;
                case "hotkey-end":
                    if (_captureToken == Json.Str(msg, "token")) _captureToken = null;
                    break;
                case "translation-status":
                    {
                        CardWindow c = _controller != null ? _controller.Card : null;
                        if (c != null) c.HandleStatus(msg);
                        break;
                    }
                case "translation-delta":
                    {
                        CardWindow c = _controller != null ? _controller.Card : null;
                        if (c != null) c.HandleDelta(msg);
                        break;
                    }
                case "translation-done":
                    {
                        CardWindow c = _controller != null ? _controller.Card : null;
                        if (c != null) c.HandleDone(msg);
                        break;
                    }
                case "translation-error":
                    {
                        CardWindow c = _controller != null ? _controller.Card : null;
                        if (c != null) c.HandleError(msg);
                        break;
                    }
                case "shutdown":
                    RequestExit("host-shutdown");
                    break;
                case "translation-target":
                    {
                        // Optional hint some hosts send after "ready". The label actually shown
                        // comes from translation-status/done; just remember the code for display
                        // fallbacks and stay quiet instead of logging "ignored message".
                        string tl = Json.Str(msg, "targetLanguage");
                        if (!string.IsNullOrEmpty(tl) && tl.Trim().Length > 0) _cfg.TargetLanguage = UiText.TargetCode(tl.Trim()) ?? "auto";
                        Log.Info("translation-target hint=" + (_cfg.TargetLanguage ?? "auto"));
                        break;
                    }
                default:
                    Log.Info("ignored message type='" + Safe(type) + "'");
                    break;
            }
        }

        private static string Safe(string s)
        {
            if (s == null) return "";
            s = s.Replace('\r', ' ').Replace('\n', ' ');
            return s.Length <= 48 ? s : s.Substring(0, 48) + "...";
        }

        private void ApplyConfigMessage(Dictionary<string, object> msg)
        {
            Dictionary<string, object> cfgObj = Json.Obj(msg, "config");
            if (cfgObj == null)
            {
                Log.Warn("init/config message without a 'config' object ignored");
                return;
            }
            HelperConfig before = _cfg.Clone();
            HelperConfig.ApplyFrom(_cfg, cfgObj);
            _configRevision = Json.Int(msg, "revision") ?? 0;
            UiText.SetLanguage(_cfg.UiLanguage);
            Log.Info("config applied: " + _cfg.Describe());
            UpdateHotkeys(null, null, false, Json.Bool(msg, "quiet") == true);
            if (_controller != null) _controller.ApplyConfig(before);
            if (_screenshot != null) _screenshot.ApplyConfig(before);
            if (_pins != null) _pins.ApplyConfig(before);
            if (_tray != null)
            {
                _tray.CheckRecordings(_cfg.RecordingSaveDir);
            }
        }

        private void TogglePause()
        {
            _controller.TogglePauseLocal();
            UpdateHotkeys(null, null, false);
        }

        private void UpdateHotkeys(string retry, string requestId, bool fromTray, bool quiet = false)
        {
            bool changed = _hotkeys.Apply(_cfg, _controller.IsPaused, retry);
            _bridge.SendHotkeys(_hotkeys.Entries, _configRevision, requestId);
            if (_tray == null) return;
            _tray.Refresh();
            if (changed || fromTray) _tray.ReportHotkeys(fromTray, quiet || requestId != null);
        }

        // Windows consumes our registered chords before the focused editor
        // sees keydown. Forward only those WM_HOTKEY messages, and only while
        // that DSH window is foreground and the editor renews its short lease.
        private bool CaptureOwnHotkey(string spec)
        {
            if (string.IsNullOrEmpty(_captureToken) || _screenshot.IsActive ||
                unchecked((uint)(Environment.TickCount - _captureStarted)) >= 3500) return false;
            IntPtr window = Native.GetForegroundWindow();
            if (window == IntPtr.Zero || window != _captureWindow ||
                !AppRules.IsDshProcess(Native.ProcessNameOfPid(Native.PidOfWindow(window)))) return false;
            return _bridge.SendCapturedHotkey(_captureToken, spec);
        }
    }
}
