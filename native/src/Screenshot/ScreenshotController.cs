using System;
using System.Windows;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotController : IDisposable
    {
        private readonly HostBridge _host;
        private readonly HelperConfig _cfg;
        private readonly ScreenshotSession _session;
        private readonly Action<string, string> _notify;
        private readonly Dispatcher _dispatcher;
        internal readonly HotkeyBinding Shortcut;
        internal readonly HotkeyBinding RecordingShortcut;
        private readonly DispatcherTimer _trayTimer;
        private readonly DesktopDuplication _duplication = new DesktopDuplication();
        internal Func<DesktopDuplication, ScreenCaptureSnapshot> Capture = ScreenCaptureService.CaptureVirtualScreen;
        public readonly RecordingController Recording;

        private bool _configInitialized;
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
            _session = new ScreenshotSession(selection.BeginScreenshotSession, selection.EndScreenshotSession);
            _notify = notify;
            _dispatcher = Dispatcher.CurrentDispatcher;
            Shortcut = new HotkeyBinding("screenshotHotkey", c => c.ScreenshotHotkey, delegate { OnHotkey(false); });
            RecordingShortcut = new HotkeyBinding("recordingHotkey", c => c.RecordingHotkey, delegate { OnHotkey(true); });
            Recording = new RecordingController(host,
                RecordingStopHotkey,
                _session.RecordingFinished, notify);
            _trayTimer = new DispatcherTimer();
            _trayTimer.Tick += delegate { _trayTimer.Stop(); StartSession("tray"); };
        }

        public bool IsActive { get { return _overlay != null || Recording.Active; } }
        public bool IsHotkeyRegistered { get { return Shortcut != null && Shortcut.IsRegistered; } }
        public string HotkeyError { get { return Shortcut != null ? Shortcut.LastError : ""; } }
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
                if (!_configInitialized || previous == null || previous.RecordingSaveDir != _cfg.RecordingSaveDir)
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
                _configInitialized = true;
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

        private string RecordingStopHotkey()
        {
            if (RecordingShortcut.IsRegistered && (_lastTrigger == "recording-hotkey" || !IsHotkeyRegistered))
                return RecordingShortcut.CurrentSpec;
            return IsHotkeyRegistered ? Shortcut.CurrentSpec : "";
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
            if (_disposed || _busy || _session.Active || !_cfg.ScreenshotEnabled || IsActive) return;
            var started = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                _previousForeground = Native.GetForegroundWindow();
                Recording.DismissResult();
                _session.Begin();
                ScreenCaptureSnapshot snap = Capture(_duplication);
                if (snap == null)
                {
                    _lastAction = "start-failed";
                    _lastError = "capture failed";
                    _session.EditorClosed(false);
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
                    var area = ScreenshotSession.ScreenArea(_snapshot.Bounds, w.SelectionPx);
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
                if (_overlay == null)
                {
                    _snapshot = null;
                    _session.EditorClosed(false);
                }
                if (_notify != null) _notify("DSH " + UiText.T("groupScreenshot"), UiText.T("captureFailed"));
            }
        }

        private void FinishSession(ScreenshotOverlayWindow w)
        {
            if (w == null || !ReferenceEquals(_overlay, w)) return;
            _busy = false;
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
                _session.EditorClosed(true);
                // Release the desktop bitmap, but retain the input gate until
                // the encoder exits. Do not steal focus from the live desktop.
                _previousForeground = IntPtr.Zero;
                _lastAction = "record";
                return;
            }
            try { _session.EditorClosed(false); } catch (Exception ex) { Log.Exception("screenshot end session", ex); }
            if (_lastAction == "started") _lastAction = "closed";
            Log.Info("screenshot: session ended action=" + _lastAction);
            int generation = _session.Generation;
            IntPtr prev = _previousForeground;
            _previousForeground = IntPtr.Zero;
            if (prev != IntPtr.Zero)
            {
                try
                {
                    _dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_disposed || _session.Active || _session.Generation != generation) return;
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

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _trayTimer.Stop(); } catch { }
            try { Recording.Dispose(); } catch (Exception ex) { Log.Exception("dispose recording", ex); }
            try { if (_overlay != null) { ScreenshotOverlayWindow w = _overlay; w.CloseSilently(); FinishSession(w); } } catch { }
            _session.Dispose();
            if (!_exporter.Flush(1200)) Log.Warn("screenshot export busy at shutdown");
            _duplication.Dispose();
            Log.Info("screenshot controller disposed");
        }
    }
}
