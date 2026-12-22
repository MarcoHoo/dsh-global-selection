// ScreenshotController.cs - shared selection lifecycle: Alt+Q, Alt+R and tray entry,
// frozen-frame overlay, clipboard capture, PNG save and hotkey config.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DshScreenKit
{
    internal sealed class ScreenshotController : IDisposable
    {
        private readonly HostBridge _host;
        private readonly HelperConfig _cfg;
        private readonly SelectionController _selection;
        private readonly Action<string, string> _notify;
        private readonly Dispatcher _dispatcher;
        private readonly HotkeyManager _hotkey;
        private readonly HotkeyManager _recordingHotkey;
        private readonly DispatcherTimer _trayTimer;
        private readonly DesktopDuplication _duplication = new DesktopDuplication();
        internal Func<DesktopDuplication, ScreenCaptureSnapshot> Capture = ScreenCaptureService.CaptureVirtualScreen;
        public readonly RecordingController Recording;

        private bool _hotkeyInitialized;
        private bool _disposed;
        private bool _busy;
        private ScreenCaptureSnapshot _snapshot;
        private long _releasedFrameBytes;
        private ScreenshotOverlayWindow _overlay;
        private PinManager _pins;
        private IntPtr _previousForeground = IntPtr.Zero;

        private int _sessionCount = 0;
        private string _lastTrigger = "";
        private string _lastAction = "none";
        private string _lastError = "";
        private string _lastSavedPath = "";
        private int _lastSavedW = 0;
        private int _lastSavedH = 0;
        private long _lastSavedBytes = 0;
        private bool _lastAutoCopied = false;

        public ScreenshotController(HostBridge host, HelperConfig cfg, SelectionController selection, Action<string, string> notify)
        {
            _host = host;
            _cfg = cfg;
            _selection = selection;
            _notify = notify;
            _dispatcher = Dispatcher.CurrentDispatcher;
            _hotkey = new HotkeyManager();
            _hotkey.Pressed += delegate { OnHotkey(false); };
            _recordingHotkey = new HotkeyManager();
            _recordingHotkey.Pressed += delegate { OnHotkey(true); };
            Recording = new RecordingController(host,
                RecordingStopHotkey,
                delegate { _selection.EndScreenshotSession(); }, notify);
            _trayTimer = new DispatcherTimer();
            _trayTimer.Tick += delegate { _trayTimer.Stop(); StartSession("tray"); };
        }

        public bool IsActive { get { return _overlay != null || Recording.Active; } }
        public bool IsHotkeyRegistered { get { return _hotkey != null && _hotkey.IsRegistered; } }
        public string HotkeyError { get { return _hotkey != null ? _hotkey.LastError : ""; } }
        public Window OverlayWindow { get { return _overlay; } }
        public PinManager Pins { get { return _pins; } set { _pins = value; } }

        // ------------------------------------------------------------------
        // config / hotkey
        // ------------------------------------------------------------------
        public void ApplyConfig(HelperConfig previous)
        {
            try
            {
                if (_disposed) return;
                if (!_hotkeyInitialized || previous == null || previous.RecordingSaveDir != _cfg.RecordingSaveDir)
                {
                    // Let "Open folder" work before the first recording. A network
                    // share may be slow, so keep directory IO off the UI thread.
                    string folder = _cfg.RecordingSaveDir;
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate
                    {
                        try { RecordingFiles.EnsureFolder(folder); }
                        catch (Exception ex) { Log.Warn("recording folder unavailable: " + ex.GetType().Name); }
                    });
                }
                bool changed = !_hotkeyInitialized || previous == null
                    || !string.Equals(previous.ScreenshotHotkey ?? "", _cfg.ScreenshotHotkey ?? "", StringComparison.Ordinal)
                    || !string.Equals(previous.RecordingHotkey ?? "", _cfg.RecordingHotkey ?? "", StringComparison.Ordinal)
                    || previous.ScreenshotEnabled != _cfg.ScreenshotEnabled;
                if (changed)
                {
                    _hotkeyInitialized = true;
                    // Release both old bindings before applying a swap. Screenshot keeps priority on duplicates.
                    if (_recordingHotkey.IsRegistered) _recordingHotkey.Apply("");
                    ApplyShortcut(_hotkey, _cfg.ScreenshotHotkey, false);
                    ApplyShortcut(_recordingHotkey, _cfg.RecordingHotkey, true);
                }
                if (!_cfg.ScreenshotEnabled && Recording.Active) Recording.Disable();
                else if (!_cfg.ScreenshotEnabled && _overlay != null)
                {
                    CancelSession("disabled");
                }
                if (_overlay != null && previous != null && previous.UiLanguage != _cfg.UiLanguage)
                    _overlay.RefreshLanguage();
                _duplication.SetEnabled(_cfg.ScreenshotEnabled);
            }
            catch (Exception ex) { Log.Exception("screenshot apply config", ex); }
        }

        private void ApplyShortcut(HotkeyManager key, string spec, bool video)
        {
            if (key.Apply(_cfg.ScreenshotEnabled ? spec : "")) return;
            if (_host != null) _host.SendLog("warn", (video ? "recording" : "screenshot") + " hotkey unavailable: " + spec);
            if (_notify != null) _notify("DSH " + (video ? UiText.Rec("settingsTitle") : UiText.T("groupScreenshot")),
                UiText.Shortcut("hotkeyBusy", spec));
        }

        private string RecordingStopHotkey()
        {
            if (_recordingHotkey.IsRegistered && (_lastTrigger == "recording-hotkey" || !IsHotkeyRegistered))
                return _recordingHotkey.CurrentSpec;
            return IsHotkeyRegistered ? _hotkey.CurrentSpec : "";
        }

        internal void OnHotkey(bool video)
        {
            try
            {
                if (_disposed || _busy || !_cfg.ScreenshotEnabled) return;
                if (Recording.Active) { Recording.Stop(); return; }
                if (_overlay != null)
                {
                    if (!_overlay.HandleRecordingCancel()) CancelSession("hotkey-toggle");
                    return;
                }
                StartSession(video ? "recording-hotkey" : "hotkey", video);
            }
            catch (Exception ex) { Log.Exception("screenshot hotkey", ex); }
        }

        /// <summary>Tray entry: wait a beat so the native tray menu has closed before grabbing the screen.</summary>
        public void StartFromTray()
        {
            try
            {
                if (_disposed || _busy) return;
                if (!_cfg.ScreenshotEnabled)
                {
                    if (_notify != null) _notify("DSH " + UiText.T("groupScreenshot"), UiText.T("screenshotDisabled"));
                    return;
                }
                if (IsActive) return;
                _trayTimer.Stop();
                _trayTimer.Interval = TimeSpan.FromMilliseconds(150);
                _trayTimer.Start();
            }
            catch (Exception ex) { Log.Exception("screenshot tray start", ex); }
        }

        // ------------------------------------------------------------------
        // session start / finish
        // ------------------------------------------------------------------
        private void StartSession(string trigger, bool startInVideoMode = false)
        {
            if (_disposed || _busy || !_cfg.ScreenshotEnabled || IsActive) return;
            var started = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                _previousForeground = Native.GetForegroundWindow();
                Recording.DismissResult();
                _selection.BeginScreenshotSession();
                ScreenCaptureSnapshot snap = Capture(_duplication);
                if (snap == null)
                {
                    _lastAction = "start-failed";
                    _lastError = "capture failed";
                    _selection.EndScreenshotSession();
                    Log.Warn("screenshot: start failed (capture)");
                    if (_notify != null) _notify("DSH " + UiText.T("groupScreenshot"), UiText.T("captureFailed"));
                    return;
                }
                _snapshot = snap;
                _lastTrigger = trigger;
                _lastAction = "started";
                _lastError = "";
                Palette p = Theme.Resolve(_cfg.Appearance);
                ScreenshotOverlayWindow w = new ScreenshotOverlayWindow(snap.Image, snap.Bounds, p, _cfg.ScreenshotAutoCopy,
                    _cfg.ScreenshotStrokeWidth, _cfg.ScreenshotTextFontSize, _cfg.ScreenshotTextFontFamily,
                    _cfg.DefaultRecordingQuality, startInVideoMode);
                w.CopyRequested += delegate { OnCopyRequested(); };
                w.SaveRequested += delegate { OnSaveRequested(); };
                w.PinRequested += delegate { OnPinRequested(); };
                w.CancelRequested += delegate { if (Recording.Active) Recording.Stop(); else CancelSession("user"); };
                w.HasVisiblePins = _pins != null && _pins.Count > 0 && !_pins.PinsHidden;
                w.GetRecordingDevices = WasapiInput.Devices;
                w.RecordingRequested += delegate(RecordingOptions options)
                {
                    if (_disposed || _busy || _overlay != w || !w.HasSelection || !w.VideoMode || _snapshot == null) return;
                    Int32Rect sel = w.SelectionPx;
                    var area = new System.Drawing.Rectangle(_snapshot.Bounds.Left + sel.X, _snapshot.Bounds.Top + sel.Y,
                        sel.Width, sel.Height);
                    // This is a per-start copy. Keep a folder chosen on a failed
                    // attempt for this selection only, ahead of the live preference.
                    if (string.IsNullOrWhiteSpace(options.Folder)) options.Folder = _cfg.RecordingSaveDir;
                    Recording.Start(w, options, area);
                };
                w.ContentRendered += delegate
                {
                    if (!started.IsRunning) return;
                    started.Stop();
                    Log.Info("screenshot: first render backend=" + snap.Backend + " captureMs=" + snap.CaptureMs
                        + " totalMs=" + started.ElapsedMilliseconds);
                };
                w.Closed += delegate(object s, EventArgs e) { FinishSession(s as ScreenshotOverlayWindow); };
                _overlay = w;
                _sessionCount++;
                Log.Info("screenshot: started trigger=" + (trigger ?? "") + " snapshot=" + snap.Width + "x" + snap.Height + " bounds=" + snap.Bounds.Left + "," + snap.Bounds.Top + " captureMs=" + snap.CaptureMs);
                w.ShowForScreenshot();
            }
            catch (Exception ex)
            {
                _lastAction = "start-failed";
                _lastError = ex.GetType().Name;
                Log.Exception("screenshot start", ex);
                try { if (_overlay != null) { ScreenshotOverlayWindow w = _overlay; w.CloseSilently(); FinishSession(w); } } catch { }
                try { if (_overlay == null) _selection.EndScreenshotSession(); } catch { }
                if (_notify != null) _notify("DSH " + UiText.T("groupScreenshot"), UiText.T("captureFailed"));
            }
        }

        private void FinishSession(ScreenshotOverlayWindow w)
        {
            if (w == null || !ReferenceEquals(_overlay, w)) return;
            _overlay = null;
            if (_snapshot != null)
            {
                _releasedFrameBytes += (long)_snapshot.Width * _snapshot.Height * 4;
                _snapshot.Image = null;
                _snapshot = null;
                QueueFrameCleanup();
            }
            if (Recording.Active)
            {
                // Release the desktop bitmap, but retain the input gate until
                // the encoder exits. Do not steal focus from the live desktop.
                _previousForeground = IntPtr.Zero;
                _lastAction = "record";
                return;
            }
            try { _selection.EndScreenshotSession(); } catch (Exception ex) { Log.Exception("screenshot end session", ex); }
            if (_lastAction == "started") _lastAction = "closed";
            Log.Info("screenshot: session ended action=" + _lastAction);
            IntPtr prev = _previousForeground;
            _previousForeground = IntPtr.Zero;
            if (prev != IntPtr.Zero)
            {
                try
                {
                    _dispatcher.BeginInvoke(new Action(delegate
                    {
                        try { Native.SetForegroundWindow(prev); } catch { }
                    }), DispatcherPriority.Background);
                }
                catch { }
            }
        }

        // The managed wrapper for a dual-4K WIC image is small, but its pixels
        // occupy 63 MiB. Batch releases, then let the window and handlers unwind.
        // Skip cleanup if another shot started or the GC already ran in the meantime.
        private void QueueFrameCleanup()
        {
            if (_disposed || _releasedFrameBytes < 64L * 1024 * 1024) return;
            _releasedFrameBytes = 0;
            int collections = GC.CollectionCount(0);
            _dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate
            {
                if (!_disposed && _overlay == null && GC.CollectionCount(0) == collections)
                    GC.Collect(0, GCCollectionMode.Forced, false);
            }));
        }

        public void CancelSession(string reason)
        {
            ScreenshotOverlayWindow w = _overlay;
            if (w == null) return;
            _lastAction = "cancel";
            _lastError = "";
            Log.Info("screenshot: cancel requested reason=" + (reason ?? ""));
            try { w.CloseSilently(); } catch (Exception ex) { Log.Exception("screenshot cancel close", ex); }
            FinishSession(w);
        }

        private void CloseAfterSuccess()
        {
            ScreenshotOverlayWindow w = _overlay;
            if (w == null) return;
            try { w.CloseSilently(); } catch { }
            FinishSession(w);
        }

        /// <summary>Save the completed screenshot into the persistent, time-named pin history folder.</summary>
        private string StoreScreenshotHistory(BitmapSource crop, string action)
        {
            try
            {
                if (_pins == null) return "";
                string path = _pins.SaveScreenshotHistory(crop, action);
                if (!string.IsNullOrEmpty(path)) Log.Info("screenshot: auto-saved history action=" + action + " name=" + Path.GetFileName(path));
                return path ?? "";
            }
            catch (Exception ex) { Log.Exception("screenshot history save", ex); return ""; }
        }

        // ------------------------------------------------------------------
        // output actions
        // ------------------------------------------------------------------
        private BitmapSource CurrentCrop(out string error, bool forPin = false)
        {
            error = "";
            if (_overlay == null || _snapshot == null || !_overlay.HasSelection)
            {
                error = "no selection";
                return null;
            }
            Int32Rect sel = _overlay.SelectionPx;
            List<ScreenshotAnnotation> anns = _overlay.GetAnnotationsCopy();
            if (anns.Count > 0)
            {
                BitmapSource composed = ScreenshotAnnotationRenderer.RenderExport(_snapshot.Image, sel, anns);
                if (composed == null) error = "compose failed";
                return composed;
            }
            BitmapSource crop = ScreenCaptureService.Crop(_snapshot.Image, sel, forPin);
            if (crop == null) error = "empty selection";
            return crop;
        }

        private void OnCopyRequested()
        {
            if (_overlay == null || _busy) return;
            _busy = true;
            try
            {
                string err;
                BitmapSource crop = CurrentCrop(out err);
                if (crop == null) { Fail("copy-failed", UiText.T("invalidSelection"), err); return; }
                bool ok = ScreenCaptureService.SetClipboardImage(crop);
                if (ok)
                {
                    _lastAction = "copy";
                    _lastError = "";
                    _lastAutoCopied = true;
                    Log.Info("screenshot: copy ok w=" + crop.PixelWidth + " h=" + crop.PixelHeight);
                    StoreScreenshotHistory(crop, "copy");
                    CloseAfterSuccess();
                }
                else
                {
                    Fail("copy-failed", UiText.Shortcut("clipboardFailed", "Ctrl+S"), "clipboard set failed");
                }
            }
            catch (Exception ex) { Log.Exception("screenshot copy", ex); Fail("copy-failed", UiText.Shortcut("clipboardFailed", "Ctrl+S"), ex.GetType().Name); }
            finally { _busy = false; }
        }

        private void OnSaveRequested()
        {
            if (_overlay == null || _busy) return;
            _busy = true;
            try
            {
                string err;
                BitmapSource crop = CurrentCrop(out err);
                if (crop == null) { _lastAction = "save-failed"; _lastError = err; _overlay.SetStatus(UiText.T("invalidSelection"), true); return; }
                string dir = ScreenCaptureService.DefaultScreenshotSaveDir();
                SaveFileDialog dlg = new SaveFileDialog();
                dlg.Title = UiText.T("saveScreenshot");
                dlg.Filter = "PNG (*.png)|*.png";
                dlg.DefaultExt = ".png";
                dlg.AddExtension = true;
                dlg.OverwritePrompt = true;
                dlg.FileName = ScreenCaptureService.BuildFileName(DateTime.Now);
                try { Directory.CreateDirectory(dir); dlg.InitialDirectory = dir; } catch { try { if (Directory.Exists(dir)) dlg.InitialDirectory = dir; } catch { } }
                bool? res = null;
                try { res = dlg.ShowDialog(_overlay); } catch { try { res = dlg.ShowDialog(); } catch { res = null; } }
                if (res != true)
                {
                    _overlay.ActivateAndFocus();
                    return;
                }
                string path = dlg.FileName;
                if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) path += ".png";
                _busy = false;
                SaveAndFinish(crop, path, "save");
            }
            catch (Exception ex)
            {
                Log.Exception("screenshot save dialog", ex);
                if (_overlay != null) _overlay.SetStatus(UiText.T("saveError") + " · " + Short(ex.Message), true);
                _lastAction = "save-failed"; _lastError = ex.GetType().Name;
            }
            finally { _busy = false; }
        }


        private void OnPinRequested()
        {
            if (_overlay == null || _busy) return;
            if (_pins == null)
            {
                _overlay.SetStatus(UiText.T("pinFailed"), true);
                return;
            }
            string err;
            BitmapSource crop = CurrentCrop(out err, true);
            if (crop == null) { Fail("pin-failed", UiText.T("invalidSelection"), err); return; }
            Int32Rect sel = _overlay.SelectionPx;
            int screenX = _snapshot.Bounds.Left + sel.X;
            int screenY = _snapshot.Bounds.Top + sel.Y;
            PinWindow pin = _pins.PinBitmap(crop, screenX, screenY, 1.0, "screenshot");
            if (pin == null)
            {
                _overlay.SetStatus(UiText.T("pinFailed"), true);
                return;
            }
            _lastAction = "pin";
            _lastError = "";
            Log.Info("screenshot: pin ok w=" + crop.PixelWidth + " h=" + crop.PixelHeight + " at " + screenX + "," + screenY);
            string historyFile = StoreScreenshotHistory(crop, "pin");
            if (historyFile.Length > 0)
            {
                pin.HistoryFilePath = historyFile;
                _pins.MarkHistoryFileConsumed(historyFile);
            }
            CloseAfterSuccess();
        }

        /// <summary>Called from the global pin hotkey while this screenshot session is active.</summary>
        public bool TryPinFromShortcut()
        {
            if (_disposed || _overlay == null || _busy || Recording.Active) return false;
            return _overlay.TryPinFromShortcut();
        }

        private void SaveAndFinish(BitmapSource crop, string path, string action)
        {
            if (_overlay == null || _busy) return;
            _busy = true;
            try
            {
                string err;
                bool ok = ScreenCaptureService.SavePng(crop, path, out err);
                if (!ok)
                {
                    _lastAction = action + "-failed";
                    _lastError = err;
                    if (_overlay != null) _overlay.SetStatus(UiText.T("saveError") + " · " + Short(err), true);
                    Log.Warn("screenshot: save failed action=" + action + " error=" + Short(err));
                    return;
                }
                bool autoCopy = _cfg.ScreenshotAutoCopy;
                bool copied = false;
                if (autoCopy) copied = ScreenCaptureService.SetClipboardImage(crop);
                _lastAction = action;
                _lastError = (autoCopy && !copied) ? "copy-after-save-failed" : "";
                _lastSavedPath = path;
                _lastSavedW = crop.PixelWidth;
                _lastSavedH = crop.PixelHeight;
                _lastAutoCopied = autoCopy && copied;
                try { _lastSavedBytes = new FileInfo(path).Length; } catch { _lastSavedBytes = 0; }
                Log.Info("screenshot: " + action + " ok w=" + crop.PixelWidth + " h=" + crop.PixelHeight + " bytes=" + _lastSavedBytes + " autoCopy=" + autoCopy + " copied=" + copied + " name=" + Path.GetFileName(path));
                StoreScreenshotHistory(crop, action);
                if (autoCopy && !copied)
                {
                    Log.Warn("screenshot: saved but auto copy failed");
                    if (_notify != null) _notify("DSH " + UiText.T("groupScreenshot"), UiText.T("savedNotCopied"));
                }
                CloseAfterSuccess();
            }
            catch (Exception ex)
            {
                _lastAction = action + "-failed";
                _lastError = ex.GetType().Name;
                Log.Exception("screenshot save finish", ex);
                if (_overlay != null) _overlay.SetStatus(UiText.T("saveError") + " · " + Short(ex.Message), true);
            }
            finally { _busy = false; }
        }

        private void Fail(string action, string userMessage, string detail)
        {
            _lastAction = action;
            _lastError = detail ?? "";
            Log.Warn("screenshot: " + action + " " + Short(detail ?? ""));
            if (_overlay != null) _overlay.SetStatus(userMessage, true);
        }

        private static string Short(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace('\r', ' ').Replace('\n', ' ');
            return s.Length <= 180 ? s : s.Substring(0, 180) + "...";
        }

        // ------------------------------------------------------------------
        // dev/test helpers (only reachable when the process was started with --dev)
        // ------------------------------------------------------------------
        public bool DevStart()
        {
            if (_disposed || _busy || !_cfg.ScreenshotEnabled || IsActive) return false;
            StartSession("dev");
            return _overlay != null;
        }

        public string DevPointer(string kind, int x, int y)
        {
            if (_overlay == null || _snapshot == null) return "no-overlay";
            int lx = x - _snapshot.Bounds.Left;
            int ly = y - _snapshot.Bounds.Top;
            switch (kind)
            {
                case "down": _overlay.DevPointerDown(lx, ly); return "ok";
                case "move": _overlay.DevPointerMove(lx, ly); return "ok";
                case "up": _overlay.DevPointerUp(lx, ly); return "ok";
                default: return "unknown-kind";
            }
        }

        public string DevClick(string target)
        {
            if (_overlay == null) return "no-overlay";
            string t = target ?? "";
            if (t.StartsWith("screenshot-", StringComparison.Ordinal)) t = t.Substring("screenshot-".Length);
            if (t.StartsWith("tool-", StringComparison.Ordinal))
            {
                string n = t.Substring(5);
                if (n == "pin") return "disabled";
                return _overlay.DevActivateTool(n) ? "ok" : "unknown";
            }
            if (t.StartsWith("color-", StringComparison.Ordinal))
            {
                int ci;
                if (int.TryParse(t.Substring(6), out ci) && _overlay.DevSetColorIndex(ci)) return "ok";
                return "unknown";
            }
            switch (t)
            {
                case "copy": _overlay.DevClickButton("copy"); return "ok";
                case "pin": _overlay.DevClickButton("pin"); return "ok";
                case "save": _overlay.DevClickButton("save"); return "ok";
                case "cancel": _overlay.DevClickButton("cancel"); return "ok";
                case "undo": _overlay.DevUndo(); return "ok";
                case "redo": _overlay.DevRedo(); return "ok";
                case "toggle-variant": return _overlay.DevToggleVariant() ? "ok" : "not-applicable";
                case "toggle-fill": _overlay.DevToggleShapeFill(); return "ok";
                case "cycle-width": _overlay.DevCycleWidth(1); return "ok";
                case "text-bold": _overlay.DevToggleTextBold(); return "ok";
                case "text-italic": _overlay.DevToggleTextItalic(); return "ok";
                case "text-stroke": _overlay.DevToggleTextStroke(); return "ok";
                case "delete": return _overlay.DevDeleteActive() ? "ok" : "none";
                case "text-cancel": return _overlay.DevCancelText() ? "ok" : "none";
                default: return "unknown";
            }
        }

        public void DevWheel(int delta) { if (_overlay != null) _overlay.DevWheel(delta); }
        public bool DevSetTextFontFamily(string family) { if (_overlay == null) return false; _overlay.DevSetTextFontFamily(family); return true; }
        public bool DevSetTextFontSize(double px) { if (_overlay == null) return false; _overlay.DevSetTextFontSize(px); return true; }

        public bool DevSetText(string text)
        {
            return _overlay != null && _overlay.DevSetTextAndCommit(text);
        }
        public bool DevTypeText(string text)
        {
            return _overlay != null && _overlay.DevSetTypingText(text);
        }
        public bool DevScreenshotKey(string key)
        {
            return _overlay != null && _overlay.DevRaiseKey(key);
        }

        public string DevSnapshot(string dir, string name)
        {
            if (_overlay == null || string.IsNullOrEmpty(dir)) return "";
            try
            {
                Directory.CreateDirectory(dir);
                string prefix = string.IsNullOrEmpty(name) ? "" : name + "-";
                string file = Path.Combine(dir, prefix + "screenshot.png");
                return PreviewRenderer.SnapshotWindow(_overlay, file) ? file : "";
            }
            catch (Exception ex) { Log.Exception("screenshot dev snapshot", ex); return ""; }
        }

        public Dictionary<string, object> DevState()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["enabled"] = _cfg.ScreenshotEnabled;
            d["hotkey"] = _cfg.ScreenshotHotkey;
            d["hotkeyRegistered"] = IsHotkeyRegistered;
            d["hotkeyError"] = HotkeyError;
            d["recordingHotkey"] = _cfg.RecordingHotkey;
            d["recordingHotkeyRegistered"] = _recordingHotkey.IsRegistered;
            d["recordingHotkeyError"] = _recordingHotkey.LastError;
            d["autoCopy"] = _cfg.ScreenshotAutoCopy;
            d["configuredStrokeWidth"] = _cfg.ScreenshotStrokeWidth;
            d["configuredTextFontSizePx"] = _cfg.ScreenshotTextFontSize;
            d["configuredTextFontFamily"] = _cfg.ScreenshotTextFontFamily;
            d["active"] = IsActive;
            d["recording"] = Recording.Active ? Recording.State.ToString() : "idle";
            d["videoMode"] = _overlay != null && _overlay.VideoMode;
            d["overlayVisible"] = _overlay != null && _overlay.IsVisible;
            d["phase"] = _overlay != null ? _overlay.Phase : "idle";
            d["toolbarVisible"] = _overlay != null && _overlay.ToolbarVisible;
            d["statusText"] = _overlay != null ? _overlay.StatusText : "";
            d["hintText"] = _overlay != null ? _overlay.HintText : "";
            d["infoText"] = _overlay != null ? _overlay.InfoText : "";
            d["busy"] = _busy;
            d["sessionCount"] = _sessionCount;
            d["lastTrigger"] = _lastTrigger;
            d["lastAction"] = _lastAction;
            d["lastError"] = _lastError;
            d["lastSavedPath"] = _lastSavedPath;
            d["lastSavedW"] = _lastSavedW;
            d["lastSavedH"] = _lastSavedH;
            d["lastSavedBytes"] = _lastSavedBytes;
            d["lastAutoCopied"] = _lastAutoCopied;
            try
            {
                if (_overlay != null)
                {
                    IntPtr hwnd = _overlay.Hwnd;
                    d["overlayHwnd"] = Native.HwndValue(hwnd);
                    Native.RECT wr = Native.GetWindowRectSafe(hwnd);
                    d["overlayRect"] = new int[] { wr.Left, wr.Top, wr.Width, wr.Height };
                    d["overlayDpi"] = Native.DpiForWindowSafe(hwnd);
                    Int32Rect sel = _overlay.SelectionPx;
                    d["selectionPx"] = new int[] { sel.X, sel.Y, sel.Width, sel.Height };
                    d["tool"] = _overlay.ToolName;
                    d["annotations"] = _overlay.AnnotationCount;
                    d["redoDepth"] = _overlay.RedoCount;
                    d["canUndo"] = _overlay.CanUndo;
                    d["canRedo"] = _overlay.CanRedo;
                    d["handleCount"] = _overlay.HandleCount;
                    d["stylePanelVisible"] = _overlay.StylePanelVisible;
                    d["toolbarWidth"] = Math.Round(_overlay.ToolbarWidthDip, 1);
                    d["toolbarHeight"] = Math.Round(_overlay.ToolbarHeightDip, 1);
                    d["currentColor"] = _overlay.CurrentColorHex;
                    d["currentWidthPx"] = _overlay.CurrentWidthPx;
                    d["shapeFilled"] = _overlay.ShapeFilled;
                    d["thicknessSelected"] = _overlay.ThicknessSelected;
                    d["cursor"] = _overlay.CursorName;
                    d["annotationHandleCount"] = _overlay.AnnotationHandleCount;
                    d["activeAnnotationKind"] = _overlay.ActiveAnnotationKind;
                    d["annotationSummary"] = _overlay.AnnotationSummary;
                    d["editingText"] = _overlay.EditingText;
                    d["textEditing"] = _overlay.TextEditing;
                    d["textBold"] = _overlay.TextBold;
                    d["textItalic"] = _overlay.TextItalic;
                    d["textStroke"] = _overlay.TextStroke;
                    d["textFontFamily"] = _overlay.TextFontFamily;
                    d["textFontSizePx"] = _overlay.TextFontSizePx;
                    d["textBoxWidthPx"] = _overlay.TextBoxWidthPx;
                    d["textMeasuredHeightDip"] = _overlay.TextMeasuredHeightDip;
                    d["textBoxExtentHeightDip"] = _overlay.TextBoxExtentHeightDip;
                    d["textBoxExtentWidthDip"] = _overlay.TextBoxExtentWidthDip;
                    d["textBoxViewportHeightDip"] = _overlay.TextBoxViewportHeightDip;
                    d["textBoxViewportWidthDip"] = _overlay.TextBoxViewportWidthDip;
                    d["textBoxTextWrapping"] = _overlay.TextBoxTextWrapping;
                    d["textBoxVerticalScrollBarVisibility"] = _overlay.TextBoxVerticalScrollBarVisibility;
                    d["textBoxHorizontalScrollBarVisibility"] = _overlay.TextBoxHorizontalScrollBarVisibility;
                    d["textBoxLineCount"] = _overlay.TextBoxLineCount;
                    d["toolbarLeft"] = _overlay.ToolbarLeftDip;
                    d["mainToolbarWidth"] = _overlay.MainToolbarWidthDip;
                    d["textAngleDeg"] = _overlay.TextAngleDeg;
                    d["textBoxHeightPx"] = _overlay.TextBoxHeightPx;
                    d["textCenterX"] = _overlay.TextCenterX;
                    d["textCenterY"] = _overlay.TextCenterY;
                    if (_snapshot != null)
                    {
                        d["selectionScreenPx"] = new int[] { _snapshot.Bounds.Left + sel.X, _snapshot.Bounds.Top + sel.Y, sel.Width, sel.Height };
                    }
                }
                else
                {
                    d["overlayHwnd"] = 0;
                    d["selectionPx"] = new int[] { 0, 0, 0, 0 };
                }
            }
            catch { }
            if (_snapshot != null)
            {
                d["snapshotWidth"] = _snapshot.Width;
                d["snapshotHeight"] = _snapshot.Height;
                d["snapshotBounds"] = new int[] { _snapshot.Bounds.Left, _snapshot.Bounds.Top, _snapshot.Bounds.Width, _snapshot.Bounds.Height };
                d["captureMs"] = (int)_snapshot.CaptureMs;
                d["captureBackend"] = _snapshot.Backend;
            }
            else
            {
                d["snapshotWidth"] = 0;
                d["snapshotHeight"] = 0;
            }
            return d;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _trayTimer.Stop(); } catch { }
            try { Recording.Dispose(); } catch (Exception ex) { Log.Exception("dispose recording", ex); }
            try { if (_overlay != null) { ScreenshotOverlayWindow w = _overlay; w.CloseSilently(); FinishSession(w); } } catch { }
            try { if (_hotkey != null) _hotkey.Dispose(); } catch { }
            try { _recordingHotkey.Dispose(); } catch { }
            _duplication.Dispose();
            Log.Info("screenshot controller disposed");
        }
    }
}
