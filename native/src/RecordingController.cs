using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace DshGlobalSelection
{
    // Owns the hand-off from a reversible, frozen screenshot to a live capture.
    // Only the dispatcher touches windows. Worker callbacks are asynchronous so
    // shutdown can wait for finalization without deadlocking the encoder.
    internal sealed class RecordingController : IDisposable
    {
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private readonly DispatcherTimer _tick = new DispatcherTimer();
        private readonly Stopwatch _countdown = new Stopwatch();
        private readonly HostBridge _host;
        private readonly Func<string> _hotkey;
        private readonly Action _finished;
        private readonly Action<string, string> _notify;
        private volatile RecordingSession _session;
        private ScreenshotOverlayWindow _editor;
        private RecordingHud _hud;
        private volatile bool _disposed;
        private bool _live, _discard, _menu, _autoPaused, _resumeRequested;
        private RecordingState? _shown;
        private string _hint;
        private Rectangle _area;
        public event Action Changed;
        public event Action<string> Incomplete;
        public Func<bool> TrayAvailable;
        internal Func<RecordingOptions, Rectangle, Rectangle, RecordingSession> CreateSession =
            delegate(RecordingOptions options, Rectangle area, Rectangle monitor) { return new RecordingSession(options, area, monitor); };

        public RecordingController(HostBridge host, Func<string> hotkey, Action finished, Action<string, string> notify)
        {
            _host = host;
            _hotkey = hotkey;
            _finished = finished;
            _notify = notify;
            _tick.Interval = TimeSpan.FromMilliseconds(80);
            _tick.Tick += Tick;
        }

        public bool Active { get { return _session != null; } }
        public RecordingState State { get { var s = _session; return s == null ? RecordingState.Finished : s.State; } }
        public bool Started { get { return _live || State == RecordingState.Running || State == RecordingState.Paused; } }
        public bool Paused { get { return State == RecordingState.Paused && !_autoPaused; } }
        public string Status
        {
            get
            {
                var s = _session;
                if (s == null) return "";
                switch (s.State)
                {
                    case RecordingState.Preparing: return UiText.Rec("preparing");
                    case RecordingState.Ready: return UiText.Rec("ready");
                    case RecordingState.Starting: return UiText.Rec("starting");
                    case RecordingState.Saving:
                    case RecordingState.Finished: return UiText.Rec("saving");
                    default: return UiText.Rec(Paused ? "paused" : "recording") + "  " + RecordingHud.Time(s.Elapsed);
                }
            }
        }

        public void DismissResult()
        {
            if (!Active && _hud != null) { _hud.Dispose(); _hud = null; }
        }

        public void Start(ScreenshotOverlayWindow editor, RecordingOptions options, Rectangle area)
        {
            if (Active || _disposed) return;
            Rectangle monitor;
            uint dpi;
            if (!RecordingArea.MonitorFor(area, out monitor, out dpi))
            {
                editor.SetStatus(UiText.Rec("single"), true);
                return;
            }
            var format = new VideoFormat(area.Width, area.Height, options.CurrentQuality, options.Gif);
            if (format.ContentWidth < 16 || format.ContentHeight < 16)
            {
                editor.SetStatus(UiText.Rec("tiny"), true);
                return;
            }
            DismissResult();
            _hud = new RecordingHud(area, monitor, dpi);
            string hotkey = _hotkey();
            bool tray = TrayAvailable != null && TrayAvailable();
            if (_hud.BarBounds.IsEmpty && string.IsNullOrEmpty(hotkey) && !tray)
            {
                editor.SetStatus(UiText.Rec("stopUnavailable"), true);
                return;
            }
            _hint = string.IsNullOrEmpty(hotkey) ? "" : string.Format(UiText.Rec("hotkey"), hotkey);
            if (tray) _hint += (_hint.Length > 0 ? "\n" : "") + UiText.Rec("tray");
            if (_hint.Length == 0) _hint = UiText.Rec("stop");
            if (_hud.BarBounds.IsEmpty) _hint = UiText.Rec("fullscreen") + "\n" + _hint;
            _editor = editor;
            _area = area;
            _live = _discard = _menu = _autoPaused = _resumeRequested = false;
            _shown = null;
            try
            {
                editor.PreparingRecording(true);
                _session = CreateSession(options, area, monitor);
                _session.Changed += OnChanged;
                _session.Completed += OnCompleted;
                HookSystemEvents(true);
                Publish();
                _session.Prepare();
            }
            catch (Exception ex)
            {
                Log.Exception("start recording", ex);
                Complete(new RecordingResult { Error = "failed" });
            }
        }

        private void Post(RecordingSession sender, Action action)
        {
            if (_disposed || _dispatcher.HasShutdownStarted) return;
            try
            {
                _dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate
                {
                    if (_disposed || sender != _session) return;
                    try { action(); }
                    catch (Exception ex) { Log.Exception("recording controls", ex); sender.Stop("failed"); }
                }));
            }
            catch (InvalidOperationException) { if (!_dispatcher.HasShutdownStarted) throw; }
        }

        private void OnChanged(RecordingSession sender)
        {
            Post(sender, ShowState);
        }

        private void OnCompleted(RecordingSession sender, RecordingResult result)
        {
            Post(sender, delegate { Complete(result); });
        }

        private void Publish()
        {
            try
            {
                if (_host != null) _host.SendRecordingState(Active ? State.ToString() : "Finished");
                if (Changed != null) Changed();
            }
            catch (Exception ex) { Log.Exception("recording status", ex); }
        }

        private void ReleaseEditor()
        {
            ScreenshotOverlayWindow w = _editor;
            _editor = null;
            if (w != null) w.CloseSilently();
        }

        private void ShowState()
        {
            RecordingState state = State;
            if (state == _shown) return;
            _shown = state;
            _tick.Stop();
            if (state != RecordingState.Ready) _countdown.Reset();
            if (state == RecordingState.Ready)
            {
                _editor.Hide();
                if (!_hud.Countdown(_hint, Stop)) { _session.Stop("failed"); return; }
                _countdown.Restart();
                _tick.Start();
            }
            else if (state == RecordingState.Starting) _hud.Clear();
            else if (state == RecordingState.Running || state == RecordingState.Paused)
            {
                _live = true;
                ReleaseEditor();
                var lost = _session.LostDevice;
                if (lost != null)
                {
                    _autoPaused = false;
                    _hud.DeviceLost(DeviceMessage("audioLost", lost), delegate { Resume(false); },
                        delegate { Resume(true); }, Stop);
                }
                else if (!_autoPaused)
                {
                    bool visible = _hud.Controls(state == RecordingState.Paused, _session.Elapsed, TogglePause, Stop);
                    if (!visible && string.IsNullOrEmpty(_hotkey()) && (TrayAvailable == null || !TrayAvailable()))
                        _session.Stop("stopUnavailable");
                }
                if (state == RecordingState.Running) _tick.Start();
            }
            else if (state == RecordingState.Saving)
            {
                if (_live) _hud.Saving(); else _hud.Clear();
            }
            Publish();
        }

        private void Tick(object sender, EventArgs args)
        {
            if (!Active || _disposed) { _tick.Stop(); return; }
            if (State == RecordingState.Ready)
            {
                if (Native.IsKeyDown(0x1b)) { Stop(); return; }
                int left = 3 - (int)(_countdown.ElapsedMilliseconds / 1000);
                if (left <= 0)
                {
                    if (_menu) return;
                    _tick.Stop();
                    _hud.Clear();
                    _session.Begin();
                }
                else _hud.UpdateClock(left.ToString());
            }
            else if (State == RecordingState.Running) _hud.UpdateClock(RecordingHud.Time(_session.Elapsed));
        }

        public void Stop()
        {
            _autoPaused = false;
            if (Active) _session.Stop(null);
        }

        public void Disable()
        {
            _discard = true;
            Stop();
        }

        public void TogglePause()
        {
            if (!Active) return;
            if (_autoPaused)
            {
                _autoPaused = false;
                _shown = null;
                ShowState();
            }
            else if (State == RecordingState.Paused)
            {
                if (_menu) _resumeRequested = true;
                else Resume(false);
            }
            else _session.Pause();
        }

        private void Resume(bool mute)
        {
            if (!Active || State != RecordingState.Paused) return;
            _hud.Clear();
            _shown = null;
            _session.Resume(mute);
        }

        // Hold only while the tray can enter the capture. An explicit pause in
        // the menu takes ownership of this hold. Dismissal otherwise resumes it.
        public void MenuOpening(Point anchor, Size size)
        {
            _menu = true;
            // NotifyIcon may flip the menu on either axis at a work-area edge.
            int dx = size.Width + 32, dy = size.Height + 32;
            bool overlaps = _area.IntersectsWith(new Rectangle(anchor.X - dx, anchor.Y - dy, 2 * dx, 2 * dy));
            if (Active && overlaps) _autoPaused = _session.Pause(true);
        }

        public void MenuClosed()
        {
            var session = _session;
            if (session == null) return;
            Post(session, delegate
            {
                _menu = false;
                session.MenuClosed();
                bool resume = _resumeRequested || (_autoPaused && session.LostDevice == null);
                _autoPaused = _resumeRequested = false;
                if (resume) Resume(false);
            });
        }

        private static string DeviceMessage(string key, AudioDeviceException error)
        {
            return string.Format(UiText.Rec(key), UiText.Rec(error.Microphone ? "mic" : "system"));
        }

        private void Complete(RecordingResult result)
        {
            _tick.Stop();
            _countdown.Reset();
            HookSystemEvents(false);
            _hud.Clear();
            bool keep = _editor != null && !_live && !_discard && result.Frames == 0 && result.Error != "displayLost";
            if (!keep) ReleaseEditor();
            var w = _editor;
            _editor = null;
            _session = null;
            _live = _autoPaused = _menu = false;
            Publish();
            if (keep)
            {
                w.PreparingRecording(false);
                if (!w.IsVisible) w.ShowForScreenshot();
                if (result.DeviceError != null) w.SetStatus(DeviceMessage("audioError", result.DeviceError), true);
                else if (result.Error != null) w.SetStatus(UiText.Rec(result.Error), true);
                if (result.Error == "storage") ChooseFolder(w);
                return;
            }
            _finished();
            if (result.IncompletePath != null && Incomplete != null)
                Incomplete(System.IO.Path.GetDirectoryName(result.IncompletePath));
            if (result.Path == null && result.Error == null && result.DeviceError == null) return;
            Log.Info("recording ended: frames=" + result.Frames + " duration=" + RecordingHud.Time(result.Duration)
                + " saved=" + (result.Path != null) + " reason=" + (result.Error ?? "stop"));
            try { _hud.Result(result); }
            catch (Exception ex)
            {
                Log.Exception("recording result", ex);
                if (_notify != null) _notify(UiText.Rec("record"), result.Path ?? result.IncompletePath ?? UiText.Rec("failed"));
            }
        }

        private sealed class FolderOwner : Forms.IWin32Window
        {
            public IntPtr Handle { get; set; }
        }

        private static void ChooseFolder(ScreenshotOverlayWindow w)
        {
            try
            {
                using (var chooser = new Forms.FolderBrowserDialog())
                {
                    chooser.Description = UiText.Rec("storage");
                    if (chooser.ShowDialog(new FolderOwner { Handle = w.Hwnd }) == Forms.DialogResult.OK)
                    {
                        w.Options.Folder = chooser.SelectedPath;
                        w.SetStatus(UiText.Rec("chooseFolder") + "  ·  " + chooser.SelectedPath, false);
                    }
                }
            }
            catch (Exception ex) { Log.Exception("choose recording folder", ex); }
        }

        private void HookSystemEvents(bool subscribe)
        {
            try
            {
                if (subscribe)
                {
                    SystemEvents.DisplaySettingsChanged += DisplayChanged;
                    SystemEvents.SessionSwitch += SessionChanged;
                    SystemEvents.PowerModeChanged += PowerChanged;
                }
                else
                {
                    SystemEvents.DisplaySettingsChanged -= DisplayChanged;
                    SystemEvents.SessionSwitch -= SessionChanged;
                    SystemEvents.PowerModeChanged -= PowerChanged;
                }
            }
            catch (Exception ex) { Log.Exception("recording events", ex); }
        }

        private void DisplayChanged(object sender, EventArgs args)
        {
            var s = _session;
            if (s != null) s.Stop("displayLost");
        }

        private void SessionChanged(object sender, SessionSwitchEventArgs args)
        {
            if (args.Reason == SessionSwitchReason.SessionLock || args.Reason == SessionSwitchReason.SessionLogoff ||
                args.Reason == SessionSwitchReason.ConsoleDisconnect || args.Reason == SessionSwitchReason.RemoteDisconnect)
                DisplayChanged(sender, args);
        }

        private void PowerChanged(object sender, PowerModeChangedEventArgs args)
        {
            if (args.Mode == PowerModes.Suspend) DisplayChanged(sender, args);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _tick.Stop();
            var s = _session;
            if (s != null)
            {
                HookSystemEvents(false);
                s.Stop(null);
                Publish();
                if (!s.Wait(10000)) Log.Warn("recording: timed out waiting for file finalization");
                _session = null;
                Publish();
            }
            if (_hud != null) _hud.Dispose();
            _editor = null;
        }
    }
}
