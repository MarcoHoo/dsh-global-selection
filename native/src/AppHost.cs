// AppHost.cs - wires the stdio bridge, selection controller, tray and system theme.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DshGlobalSelection
{
    internal sealed class AppHost : IDisposable
    {
        private readonly HostBridge _bridge;
        private readonly HelperConfig _cfg = new HelperConfig();
        private readonly Dispatcher _dispatcher;
        private readonly string _iconPath;
        private readonly string _dshExe;
        private readonly bool _devMode;

        private SelectionController _controller;
        private ScreenshotController _screenshot;
        private TrayService _tray;
        private Application _app;
        private bool _started;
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
                _controller = new SelectionController(_bridge, _cfg, palette);
                _screenshot = new ScreenshotController(_bridge, _cfg, _controller, delegate(string title, string text)
                {
                    if (_tray != null) _tray.ShowBalloon(title, text);
                });
                _tray = new TrayService(
                    delegate { return _controller.CurrentPalette; },
                    delegate { return _cfg; },
                    delegate { return _controller.IsPaused; },
                    delegate { _controller.TogglePauseLocal(); _tray.Refresh(); },
                    OpenDsh,
                    _iconPath,
                    delegate { if (_screenshot != null) _screenshot.StartFromTray(); });
                _controller.OutsideMouseDown = delegate { if (_tray != null) _tray.CloseMenu(); };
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
                Thread t = new Thread(delegate()
                {
                    Thread.Sleep(3500);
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
            try { if (_screenshot != null) _screenshot.Dispose(); } catch (Exception ex) { Log.Exception("dispose screenshot", ex); }
            try { if (_controller != null) _controller.Dispose(); } catch (Exception ex) { Log.Exception("dispose controller", ex); }
            try { _bridge.Dispose(); } catch { }
            try { if (_tray != null) _tray.Dispose(); } catch (Exception ex) { Log.Exception("dispose tray", ex); }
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
                        if (!string.IsNullOrEmpty(tl) && tl.Trim().Length > 0) _cfg.TargetLanguage = tl.Trim();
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
            Log.Info("config applied: " + _cfg.Describe());
            if (_controller != null) _controller.ApplyConfig(before);
            if (_screenshot != null) _screenshot.ApplyConfig(before);
            if (_tray != null) _tray.Refresh();
        }

        // ------------------------------------------------------------------
        // --dev test hooks (never active unless the process was launched with --dev)
        // ------------------------------------------------------------------
        private void HandleDev(Dictionary<string, object> msg, string type)
        {
            if (_controller == null) return;
            switch (type)
            {
                case "dev-simulate-selection":
                    {
                        string text = Json.Str(msg, "text") ?? "";
                        int x = Json.Int(msg, "x") ?? 400;
                        int y = Json.Int(msg, "y") ?? 300;
                        _controller.DevSimulateSelection(text, x, y);
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-wheel":
                    {
                        int delta = Json.Int(msg, "delta") ?? 1;
                        if (_screenshot != null) _screenshot.DevWheel(delta);
                        Log.Info("dev-screenshot-wheel delta=" + delta);
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-font":
                    {
                        string family = Json.Str(msg, "family") ?? "";
                        bool ok = _screenshot != null && _screenshot.DevSetTextFontFamily(family);
                        Log.Info("dev-screenshot-font ok=" + ok + " family=" + Safe(family));
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-fontsize":
                    {
                        string raw = Json.Str(msg, "value") ?? "";
                        double px;
                        bool parsed = double.TryParse(raw, out px);
                        bool ok = parsed && _screenshot != null && _screenshot.DevSetTextFontSize(px);
                        Log.Info("dev-screenshot-fontsize ok=" + ok + " value=" + Safe(raw));
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-typing":
                    {
                        string text = Json.Str(msg, "text") ?? "";
                        bool ok = _screenshot != null && _screenshot.DevTypeText(text);
                        Log.Info("dev-screenshot-typing ok=" + ok + " chars=" + text.Length);
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-key":
                    {
                        string key = Json.Str(msg, "key") ?? "Enter";
                        bool ok = _screenshot != null && _screenshot.DevScreenshotKey(key);
                        Log.Info("dev-screenshot-key key=" + Safe(key) + " handled=" + ok);
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-text":
                    {
                        string text = Json.Str(msg, "text") ?? "";
                        bool ok = _screenshot != null && _screenshot.DevSetText(text);
                        Log.Info("dev-screenshot-text ok=" + ok + " chars=" + text.Length);
                        SendDevState();
                        break;
                    }
                case "dev-click":
                    {
                        string target = Json.Str(msg, "target") ?? "";
                        string result = target.StartsWith("screenshot-", StringComparison.Ordinal)
                            ? (_screenshot != null ? _screenshot.DevClick(target) : "no-controller")
                            : _controller.DevClick(target);
                        Log.Info("dev-click target=" + Safe(target) + " result=" + Safe(result));
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-start":
                    {
                        bool ok = _screenshot != null && _screenshot.DevStart();
                        Log.Info("dev-screenshot-start ok=" + ok);
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-pointer":
                    {
                        string kind = Json.Str(msg, "kind") ?? "";
                        int sx = Json.Int(msg, "x") ?? 0;
                        int sy = Json.Int(msg, "y") ?? 0;
                        string result = _screenshot != null ? _screenshot.DevPointer(kind, sx, sy) : "no-controller";
                        Log.Info("dev-screenshot-pointer kind=" + Safe(kind) + " x=" + sx + " y=" + sy + " result=" + Safe(result));
                        SendDevState();
                        break;
                    }
                case "dev-state":
                    SendDevState();
                    break;
                case "dev-history-hover":
                    {
                        string hid = Json.Str(msg, "id") ?? "";
                        bool hover = Json.Bool(msg, "on") ?? true;
                        CardWindow hc = _controller.Card;
                        bool ok = hc != null && hc.View.DevSetHistoryHover(hid, hover);
                        Log.Info("dev-history-hover id=" + Safe(hid) + " on=" + hover + " ok=" + ok);
                        SendDevState();
                        break;
                    }
                case "dev-history-delete":
                    {
                        string hid = Json.Str(msg, "id") ?? "";
                        CardWindow dc = _controller.Card;
                        bool ok = dc != null && dc.View.DevClickHistoryTrash(hid);
                        Log.Info("dev-history-delete id=" + Safe(hid) + " ok=" + ok);
                        SendDevState();
                        break;
                    }
                case "dev-history-scroll":
                    {
                        CardWindow sc = _controller.Card;
                        int off = Json.Int(msg, "offset") ?? 100;
                        if (sc != null && sc.View.HistoryScrollViewer != null)
                        {
                            sc.View.HistoryScrollViewer.ScrollToVerticalOffset(off);
                            sc.View.HistoryScrollViewer.UpdateLayout();
                        }
                        Log.Info("dev-history-scroll offset=" + off);
                        SendDevState();
                        break;
                    }
                case "dev-source-height":
                    {
                        CardWindow hc = _controller.Card;
                        if (hc != null)
                        {
                            int? h = Json.Int(msg, "height");
                            hc.View.SetSourceHeight(h.HasValue && h.Value > 0 ? (double)h.Value : double.NaN);
                            hc.View.UpdateLayout();
                        }
                        Log.Info("dev-source-height value=" + (Json.Int(msg, "height") ?? -1));
                        SendDevState();
                        break;
                    }
                case "dev-text-scroll":
                    {
                        CardWindow hc = _controller.Card;
                        string tgt = Json.Str(msg, "target") ?? "translation";
                        int off = Json.Int(msg, "offset") ?? 0;
                        if (hc != null)
                        {
                            hc.View.DevScrollText(tgt, off);
                            hc.View.UpdateLayout();
                        }
                        Log.Info("dev-text-scroll target=" + Safe(tgt) + " offset=" + off);
                        SendDevState();
                        break;
                    }
                case "dev-mouse":
                    {
                        string kind = Json.Str(msg, "kind") ?? "";
                        int mx = Json.Int(msg, "x") ?? 0;
                        int my = Json.Int(msg, "y") ?? 0;
                        string r = _controller.DevMouse(kind, mx, my);
                        Log.Info("dev-mouse kind=" + Safe(kind) + " x=" + mx + " y=" + my + " result=" + Safe(r));
                        SendDevState();
                        break;
                    }
                case "dev-tray-menu":
                    if (_tray != null) _tray.ShowMenuForDev();
                    SendDevState();
                    break;
                case "dev-tray-close":
                    if (_tray != null) _tray.CloseMenu();
                    SendDevState();
                    break;
                case "dev-tray-pause":
                    _controller.TogglePauseLocal();
                    if (_tray != null) _tray.Refresh();
                    SendDevState();
                    break;
                case "dev-snapshot":
                    {
                        string dir = Json.Str(msg, "dir") ?? "";
                        string target = Json.Str(msg, "target") ?? "both";
                        string name = Json.Str(msg, "name") ?? "";
                        List<string> files = new List<string>();
                        try { files = PreviewRenderer.SnapshotLive(_controller, dir, target, name); }
                        catch (Exception ex) { Log.Exception("dev snapshot", ex); }
                        if ((target == "screenshot" || target == "both") && _screenshot != null && !string.IsNullOrEmpty(dir))
                        {
                            try
                            {
                                string sf = _screenshot.DevSnapshot(dir, name);
                                if (!string.IsNullOrEmpty(sf)) files.Add(sf);
                            }
                            catch (Exception ex) { Log.Exception("dev snapshot screenshot", ex); }
                        }
                        if ((target == "tray" || target == "both") && _tray != null && !string.IsNullOrEmpty(dir))
                        {
                            try
                            {
                                System.Windows.Window mw = _tray.MenuWindowForSnapshot;
                                if (mw != null)
                                {
                                    Directory.CreateDirectory(dir);
                                    string prefix = string.IsNullOrEmpty(name) ? "" : name + "-";
                                    string f = Path.Combine(dir, prefix + "tray.png");
                                    if (PreviewRenderer.SnapshotWindow(mw, f)) files.Add(f);
                                }
                            }
                            catch (Exception ex) { Log.Exception("dev snapshot tray", ex); }
                        }
                        Dictionary<string, object> res = new Dictionary<string, object>();
                        res["type"] = "dev-snapshot-done";
                        res["files"] = files.ToArray();
                        _bridge.SendDevState(res);
                        break;
                    }
                case "dev-exit":
                    RequestExit("dev-exit");
                    break;
                default:
                    Log.Info("unknown dev command ignored");
                    break;
            }
        }

        private void SendDevState()
        {
            try
            {
                Dictionary<string, object> d = _controller.DevState();
                if (_screenshot != null)
                {
                    try { d["screenshot"] = _screenshot.DevState(); } catch (Exception ex) { Log.Exception("screenshot dev state", ex); }
                }
                _bridge.SendDevState(d);
            }
            catch (Exception ex) { Log.Exception("dev state", ex); }
        }
    }
}
