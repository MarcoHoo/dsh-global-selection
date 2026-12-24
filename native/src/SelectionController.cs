// SelectionController.cs - global mouse hook state machine, capture pipeline,
// toolbar/card ownership, dismissal rules and live config application.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal enum CaptureTrigger
    {
        Drag,
        Click,
        Hotkey,
        Dev
    }

    // The normal lifetime and the copy confirmation share one UI-thread timer.
    // A running stopwatch means an ordinary selection, including a never-expiring one.
    internal sealed class ToolbarTimer
    {
        private readonly DispatcherTimer _timer = new DispatcherTimer();
        private readonly Stopwatch _age = new Stopwatch();

        public ToolbarTimer(Action hide)
        {
            _timer.Tick += delegate { Stop(); hide(); };
        }

        public void Show(int seconds)
        {
            _age.Restart();
            UpdateTimeout(seconds);
        }

        public void UpdateTimeout(int seconds)
        {
            if (!_age.IsRunning) return;
            _timer.Stop();
            if (seconds == 0) return;
            // Apply live changes from the original show time, not the config update.
            _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1L, seconds * 1000L - _age.ElapsedMilliseconds));
            _timer.Start();
        }

        public void ShowCopyFeedback(bool success)
        {
            Stop();
            _timer.Interval = TimeSpan.FromMilliseconds(success ? 950 : 1500);
            _timer.Start();
        }

        public void Stop()
        {
            _timer.Stop();
            _age.Reset();
        }
    }

    internal sealed class SelectionController : IDisposable
    {
        // Let the source app finish processing mouse-up before reading its selection.
        // These delays are independent of the visible toolbar's lifetime.
        private const int DragDelayMs = 30;
        private const int ClickDelayMs = 50;
        private const int HotkeyDelayMs = 15;
        internal readonly CapturePolicy Policy;
        internal Action<string> AppPaused;
        private readonly SelectionWorker _reader = new SelectionWorker();
        // 0 = idle, 1 = copying, 2 = timed out. A pending restore must not block read-only capture.
        private int _clipboardBusy;

        private readonly HostBridge _host;
        private readonly HelperConfig _cfg;
        private readonly Dispatcher _dispatcher;
        private readonly int _myPid;
        private readonly ToolbarTimer _toolbarTimer;

        private Palette _palette;
        private bool _paused;
        private bool _disposed;
        private bool _screenshotActive;
        private volatile int _captureGen;

        private ToolbarWindow _toolbar;
        private CardWindow _card;
        internal readonly HotkeyBinding Shortcut;

        // low-level mouse hook
        private Native.LowLevelMouseProc _mouseProc;
        private IntPtr _mouseHook;

        // selection / click state
        private string _selectionText = "";
        private Native.POINT _anchor;
        private CaptureTrigger _selectionTrigger;
        private bool _down;
        private bool _downOwn;
        private bool _dragging;
        private Native.POINT _downPt;
        private IntPtr _downWindow;
        private int _clickCount;
        private Native.POINT _lastClickPt;
        private uint _lastClickTime;
        private int _dragThresholdSq;
        private string _lastCaptureSkip = "";
        private uint _captureStartedAt;

        public HelperConfig Config { get { return _cfg; } }
        public bool IsPaused { get { return _paused; } }
        public bool ScreenshotActive { get { return _screenshotActive; } }
        public Palette CurrentPalette { get { return _palette; } }
        public ToolbarWindow Toolbar { get { return _toolbar; } }
        public CardWindow Card { get { return _card; } }
        public bool IsHotkeyRegistered { get { return Shortcut != null && Shortcut.IsRegistered; } }
        public string HotkeyError { get { return Shortcut != null ? Shortcut.LastError : ""; } }
        /// <summary>Invoked on a mouse-down outside all helper windows (used to dismiss the tray menu).</summary>
        public Action OutsideMouseDown;
        /// <summary>Invoked for every mouse-button-down (after the screenshot overlay closes); used for pin selection state.</summary>
        public Action<int, int> MouseDownObserver;
        /// <summary>Optional test/status hook: reports whether the tray menu is open.</summary>
        public Func<bool> TrayMenuOpenProvider;
        /// <summary>Returns the tray menu HWND while it is open (for own-window click detection).</summary>
        public Func<IntPtr> TrayMenuHwndProvider;

        public SelectionController(HostBridge host, HelperConfig cfg, Palette palette, string rulesPath = null)
        {
            Policy = new CapturePolicy(rulesPath);
            _host = host;
            _cfg = cfg;
            _palette = palette;
            _dispatcher = Dispatcher.CurrentDispatcher;
            _myPid = Process.GetCurrentProcess().Id;
            int t = Math.Max(Native.GetSystemMetrics(Native.SM_CXDRAG), 4);
            _dragThresholdSq = t * t;

            _toolbar = new ToolbarWindow(palette);
            _toolbar.View.SetSelectionAvailable(false);
            _toolbar.View.TranslateClicked += delegate { OnTranslateClicked(); };
            _toolbar.View.CopyClicked += delegate { OnCopyClicked(); };
            _toolbar.View.HistoryClicked += delegate { OnHistoryClicked(); };

            _toolbarTimer = new ToolbarTimer(HideToolbar);

            Shortcut = new HotkeyBinding("hotkey", c => c.Hotkey, OnHotkey);

            try
            {
                _mouseProc = new Native.LowLevelMouseProc(MouseHookProc);
                _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, Native.GetModuleHandle(null), 0);
                if (_mouseHook == IntPtr.Zero)
                {
                    Log.Warn("SetWindowsHookEx(WH_MOUSE_LL) failed win32=" + Marshal.GetLastWin32Error());
                }
                else
                {
                    Log.Info("mouse hook installed");
                }
            }
            catch (Exception ex)
            {
                Log.Exception("mouse hook install", ex);
            }
        }

        // ------------------------------------------------------------------
        // configuration
        // ------------------------------------------------------------------
        public void ApplyConfig(HelperConfig previous)
        {
            try
            {
                Palette p = Theme.Resolve(_cfg.Appearance);
                bool paletteChanged = !ReferenceEquals(p, _palette);
                bool languageChanged = previous == null || previous.UiLanguage != _cfg.UiLanguage;
                if (languageChanged)
                {
                    _toolbar.View.RefreshLanguage();
                    if (_card != null) _card.View.RefreshLanguage();
                }
                if (paletteChanged || languageChanged)
                {
                    _palette = p;
                    _toolbar.ApplyPalette(p);
                }
                if (previous != null && previous.TargetLanguage != _cfg.TargetLanguage)
                    CardWindow.ResetSessionTarget();
                if (_card != null) _card.ApplyConfig(_cfg);
                if (previous == null || previous.ToolbarTimeoutSeconds != _cfg.ToolbarTimeoutSeconds)
                    _toolbarTimer.UpdateTimeout(_cfg.ToolbarTimeoutSeconds);

                if (!_cfg.Enabled)
                {
                    _reader.Cancel();
                    HideToolbar();
                    if (_card != null) _card.CloseByUser();
                }
                else if (!_cfg.AutoCapture && _selectionTrigger != CaptureTrigger.Hotkey)
                {
                    CancelPendingCapture();
                    _reader.Cancel();
                }
            }
            catch (Exception ex) { Log.Exception("apply config", ex); }
        }

        public void TogglePauseLocal()
        {
            if (_disposed) return;
            _paused = !_paused;
            if (_paused)
            {
                _reader.Cancel();
                HideToolbar();
                if (_card != null) _card.CloseByUser();
            }
            try { _host.SendSuspended(_paused); } catch { }
            Log.Info("local pause=" + _paused);
        }

        private bool EffectiveEnabled { get { return _cfg.Enabled && !_paused; } }

        // ------------------------------------------------------------------
        // low-level mouse hook
        // ------------------------------------------------------------------
        private IntPtr MouseHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && !_screenshotActive)
            {
                try
                {
                    Native.MSLLHOOKSTRUCT info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    int msg = wParam.ToInt32();
                    if (msg == Native.WM_MOUSEMOVE || msg == Native.WM_LBUTTONDOWN || msg == Native.WM_LBUTTONUP
                        || msg == Native.WM_RBUTTONDOWN || msg == Native.WM_MBUTTONDOWN || msg == Native.WM_XBUTTONDOWN
                        || msg == Native.WM_MOUSEWHEEL || msg == Native.WM_MOUSEHWHEEL)
                    {
                        Native.POINT pt = info.pt;
                        uint time = info.time;
                        _dispatcher.BeginInvoke(new Action(delegate
                        {
                            try { OnMouseMessage(msg, pt, time); }
                            catch (Exception ex) { Log.Exception("mouse message", ex); }
                        }), DispatcherPriority.Input);
                    }
                }
                catch { }
            }
            return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private void OnMouseMessage(int msg, Native.POINT pt, uint time)
        {
            if (_disposed || _screenshotActive) return;
            if (msg == Native.WM_LBUTTONDOWN || msg == Native.WM_RBUTTONDOWN || msg == Native.WM_MBUTTONDOWN || msg == Native.WM_XBUTTONDOWN)
            {
                Action<int, int> mo = MouseDownObserver;
                if (mo != null)
                {
                    try { mo(pt.X, pt.Y); } catch (Exception ex) { Log.Exception("mouse down observer", ex); }
                }
            }
            switch (msg)
            {
                case Native.WM_LBUTTONDOWN:
                    HandleLeftDown(pt, time);
                    break;
                case Native.WM_MOUSEMOVE:
                    if (_down && !_downOwn && !_dragging)
                    {
                        int dx = pt.X - _downPt.X;
                        int dy = pt.Y - _downPt.Y;
                        if (dx * dx + dy * dy >= _dragThresholdSq) _dragging = true;
                    }
                    break;
                case Native.WM_LBUTTONUP:
                    HandleLeftUp(pt);
                    break;
                case Native.WM_RBUTTONDOWN:
                case Native.WM_MBUTTONDOWN:
                case Native.WM_XBUTTONDOWN:
                    if (!IsOwnPoint(pt.X, pt.Y))
                    {
                        _clickCount = 0;
                        NotifyOutsideMouseDown();
                        HideToolbar();
                        if (_card != null) _card.CloseByUser();
                    }
                    break;
                case Native.WM_MOUSEWHEEL:
                case Native.WM_MOUSEHWHEEL:
                    if (!IsOwnPoint(pt.X, pt.Y))
                    {
                        HideToolbar();
                    }
                    break;
            }
        }

        private void HandleLeftDown(Native.POINT pt, uint time)
        {
            _lastCaptureSkip = "";
            bool own = IsOwnPoint(pt.X, pt.Y);
            if (own)
            {
                _down = true;
                _downOwn = true;
                _dragging = false;
                _clickCount = 0;
                return;
            }

            _down = true;
            _downOwn = false;
            _dragging = false;
            _downPt = pt;
            _downWindow = _cfg.AutoCapture ? Native.WindowFromPoint(pt) : IntPtr.Zero;

            uint dt = time - _lastClickTime;
            int dblW = Math.Max(Native.GetSystemMetrics(Native.SM_CXDOUBLECLK), 6);
            int dblH = Math.Max(Native.GetSystemMetrics(Native.SM_CYDOUBLECLK), 6);
            int dx = Math.Abs(pt.X - _lastClickPt.X);
            int dy = Math.Abs(pt.Y - _lastClickPt.Y);
            if (_clickCount > 0 && dt <= Native.GetDoubleClickTime() && dx <= dblW && dy <= dblH) _clickCount++;
            else _clickCount = 1;
            _lastClickTime = time;
            _lastClickPt = pt;
            NotifyOutsideMouseDown();

            // A click outside the popup dismisses it and cancels any in-flight capture.
            HideToolbar();
            if (_card != null) _card.CloseByUser();
        }

        private void HandleLeftUp(Native.POINT pt)
        {
            if (!_down) return;
            bool own = _downOwn;
            bool drag = _dragging;
            _down = false;
            _downOwn = false;
            _dragging = false;
            if (own) return;

            if (drag)
            {
                _clickCount = 0;
                if (!_cfg.AutoCapture) return;
                StartCapture(pt, CaptureTrigger.Drag);
            }
            else
            {
                if (_clickCount >= 2 && _cfg.AutoCapture)
                {
                    StartCapture(pt, CaptureTrigger.Click);
                }
            }
        }

        private bool IsOwnPoint(int x, int y)
        {
            try
            {
                IntPtr root = Native.RootWindowAt(x, y);
                if (root != IntPtr.Zero)
                {
                    if (root == _toolbar.Hwnd) return true;
                    if (_card != null && root == _card.Hwnd) return true;
                    if (Native.PidOfWindow(root) == _myPid) return true;
                }
            }
            catch { }
            // WindowFromPoint can report a window on the input desktop (e.g. the lock screen)
            // rather than our own topmost layered window. Fall back to the visible window rects
            // so clicks in our pill/card (including their shadow margins) are always "own".
            try
            {
                if (_toolbar.IsShown && PointInVisibleWindow(_toolbar.Hwnd, x, y)) return true;
                if (_card != null && _card.IsOpen)
                {
                    if (PointInVisibleWindow(_card.Hwnd, x, y)) return true;
                    IntPtr menu = _card.View.LanguageMenuHandle;
                    if (menu != IntPtr.Zero && PointInVisibleWindow(menu, x, y)) return true;
                }
                // Real-input finding: WindowFromPoint does not reliably return our layered WPF
                // tray-menu window, so clicks on the menu were treated as "outside", which closed
                // it on mouse-down before a row could handle its click. Include its window rect.
                IntPtr tm = TrayMenuHwndProvider != null ? TrayMenuHwndProvider() : IntPtr.Zero;
                if (tm != IntPtr.Zero && PointInVisibleWindow(tm, x, y)) return true;
            }
            catch { }
            return false;
        }

        private static bool PointInVisibleWindow(IntPtr hwnd, int x, int y)
        {
            if (hwnd == IntPtr.Zero) return false;
            if (!Native.IsWindowVisible(hwnd)) return false;
            Native.RECT r;
            if (!Native.GetWindowRect(hwnd, out r)) return false;
            return r.Contains(x, y);
        }

        private void NotifyOutsideMouseDown()
        {
            Action a = OutsideMouseDown;
            if (a != null)
            {
                try { a(); } catch (Exception ex) { Log.Exception("outside mouse down", ex); }
            }
        }

        private bool IsOwnWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            try
            {
                IntPtr root = Native.RootWindow(hwnd);
                if (root == _toolbar.Hwnd) return true;
                if (_card != null && root == _card.Hwnd) return true;
                return Native.PidOfWindow(root) == _myPid;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------
        // screenshot session isolation
        // ------------------------------------------------------------------
        /// <summary>Pause selection gestures while the screenshot overlay owns the desktop.</summary>
        public void BeginScreenshotSession()
        {
            _screenshotActive = true;
            _reader.Cancel();
            HideToolbar();
            _down = false;
            _downOwn = false;
            _dragging = false;
            _clickCount = 0;
            Log.Info("screenshot session: selection hook suspended");
        }

        public void EndScreenshotSession()
        {
            _screenshotActive = false;
            _down = false;
            _downOwn = false;
            _dragging = false;
            _clickCount = 0;
            Log.Info("screenshot session: selection hook resumed");
        }

        // ------------------------------------------------------------------
        // trigger entry points
        // ------------------------------------------------------------------
        private void OnHotkey()
        {
            if (_disposed || !EffectiveEnabled || _screenshotActive) return;
            try
            {
                Native.POINT cur;
                Native.GetCursorPos(out cur);
                StartCapture(cur, CaptureTrigger.Hotkey);
            }
            catch (Exception ex) { Log.Exception("hotkey", ex); }
        }

        private void StartCapture(Native.POINT anchor, CaptureTrigger trigger)
        {
            try
            {
                if (_disposed || !EffectiveEnabled || _screenshotActive) return;
                if (trigger == CaptureTrigger.Drag || trigger == CaptureTrigger.Click)
                {
                    if (!_cfg.AutoCapture) { _lastCaptureSkip = "autoCapture disabled"; return; }
                }
                IntPtr fg = Native.GetForegroundWindow();
                uint pid = fg == IntPtr.Zero ? 0 : Native.PidOfWindow(fg);
                string proc = pid == 0 ? "" : Native.ProcessNameOfPid(pid);
                if (AppRules.IsLockOrLogon(proc))
                {
                    _lastCaptureSkip = "lock/logon foreground";
                    Log.Info("capture skipped: lock/logon foreground");
                    return;
                }
                if (_cfg.SkipDSH && AppRules.IsDshProcess(proc))
                {
                    _lastCaptureSkip = "DSH process";
                    Log.Info("capture skipped: DSH process");
                    return;
                }

                int gen = BeginCapture(anchor, trigger, proc);
                if (fg == IntPtr.Zero) { _lastCaptureSkip = "no foreground window"; return; }
                if (IsOwnWindow(fg)) { _lastCaptureSkip = "own window is foreground"; return; }
                string blocked = Policy.BlockReason(proc, trigger == CaptureTrigger.Hotkey);
                if (blocked != null) { _lastCaptureSkip = blocked; return; }
                if (_reader.Busy || Volatile.Read(ref _clipboardBusy) == 1) { _lastCaptureSkip = "reader busy"; return; }
                // Never hit-test or query the WPS web surface. A manual invocation
                // already opened the empty toolbar for History in BeginCapture.
                if (AppRules.IsWpsProcess(proc) && WpsCapture.IsWebEditor(fg))
                {
                    _lastCaptureSkip = "WPS web editor";
                    Log.Info("capture skipped: " + _lastCaptureSkip + " trigger=" + trigger);
                    return;
                }
                string cls = Native.ClassNameOf(fg);
                if (AppRules.IsShellSurfaceForClicks(proc, cls))
                {
                    // Explorer/desktop/taskbar/start-menu: dragging there selects files or nothing, UIA
                    // on the desktop can hang for >1s (observed live: 1100ms timeout on an Explorer drag),
                    // and Ctrl+C on file selections would churn the clipboard with file lists. Skip.
                    _lastCaptureSkip = "shell surface";
                    Log.Info("capture skipped: shell surface (" + proc + ")");
                    return;
                }
                if (trigger == CaptureTrigger.Drag || trigger == CaptureTrigger.Click)
                {
                    Native.RECT fr = Native.GetWindowRectSafe(fg);
                    if (fr.Width <= 0 || !fr.Contains(anchor.X, anchor.Y))
                    {
                        _lastCaptureSkip = "anchor outside foreground window";
                        Log.Info("capture skipped: anchor outside foreground window");
                        return;
                    }
                }
                bool allowClipboard = Policy.Mode == "compatible" && pid != (uint)_myPid &&
                    AppRules.CanUseClipboardFallback(trigger, proc, cls);
                _lastCaptureSkip = "";
                RunCaptureAsync(gen, new SelectionRequest {
                    Frame = fg, Pid = pid, ProcessName = proc, Trigger = trigger, Anchor = anchor,
                    Down = trigger == CaptureTrigger.Drag ? _downPt : anchor
                }, allowClipboard);
            }
            catch (Exception ex)
            {
                Log.Exception("start capture", ex);
            }
        }

        private void CancelPendingCapture()
        {
            _captureGen++;
        }

        internal int BeginCapture(Native.POINT anchor, CaptureTrigger trigger, string sourceProc)
        {
            // History is usable immediately, even on the desktop. Never keep an
            // earlier selection enabled while resolving the current one.
            HideToolbar();
            int gen = _captureGen;
            _selectionTrigger = trigger;
            _anchor = anchor;
            _captureStartedAt = unchecked((uint)Environment.TickCount);
            if (trigger == CaptureTrigger.Hotkey) ShowToolbar("", sourceProc);
            return gen;
        }

        internal void CompleteCapture(int gen, string text, string sourceProc)
        {
            if (gen != _captureGen || _disposed || !EffectiveEnabled || _screenshotActive) return;
            if (string.IsNullOrWhiteSpace(text)) return;
            if (_selectionTrigger != CaptureTrigger.Dev &&
                Policy.BlockReason(sourceProc, _selectionTrigger == CaptureTrigger.Hotkey) != null) return;
            if (_selectionTrigger == CaptureTrigger.Hotkey)
            {
                // A slow result must not move the toolbar or reset its timer.
                if (_toolbar.IsShown) SetToolbarText(text);
            }
            else ShowToolbar(text, sourceProc);
        }

        // ------------------------------------------------------------------
        // capture pipeline
        // ------------------------------------------------------------------
        internal void RulesChanged()
        {
            HideToolbar();
            _reader.Cancel();
        }

        private void PauseApplication(string process)
        {
            if (_disposed || !Policy.Pause(process)) return;
            Log.Warn("selection auto-paused proc=" + process);
            if (AppPaused != null) AppPaused(CapturePolicy.Normalize(process));
        }

        private async void RunCaptureAsync(int gen, SelectionRequest request, bool allowClipboard)
        {
            try
            {
                string process = request.ProcessName;
                var trigger = request.Trigger;
                // Capture only the WPS window identity here. COM and TextPattern
                // calls are exclusively made inside the supervised child.
                WpsCapture wps = null;
                if (AppRules.IsWpsProcess(process))
                {
                    if (!WpsCapture.TryResolve(request.Frame, out wps) || wps == null ||
                        !wps.Accepts(trigger, _downWindow, request.Anchor)) return;
                    request.Pane = wps.Identity;
                }
                await Task.Delay(trigger == CaptureTrigger.Hotkey ? HotkeyDelayMs
                    : trigger == CaptureTrigger.Click ? ClickDelayMs : DragDelayMs);
                if (gen != _captureGen || _disposed || !EffectiveEnabled || !request.IsForeground() ||
                    Policy.BlockReason(process, trigger == CaptureTrigger.Hotkey) != null ||
                    (wps != null && !wps.IsCurrent()) || Volatile.Read(ref _clipboardBusy) == 1) return;

                int budget = wps != null ? wps.BudgetMs : (AppRules.IsChromiumLike(process) ? 1250 : 1100);
                if (_reader.WorkerId == 0) budget += 400; // includes cold CLR startup
                var read = await _reader.Query(request, budget);
                Log.Info("selection result proc=" + process + " path=" + read.Path + " ms=" + read.ElapsedMs + " chars=" + read.Text.Length);
                // Even if the user clicked elsewhere, remember which application
                // timed out. Never retry, send Ctrl+C or apply a late response.
                if (read.Path == "timeout" || read.Path == "worker-error")
                {
                    PauseApplication(process);
                    return;
                }
                if (gen != _captureGen || _disposed || !EffectiveEnabled || read.Stale || !request.IsForeground()
                    || (wps != null && !wps.IsCurrent())) return;
                string text = read.Text;
                if (text.Length == 0 && read.Path == "no-selection" && !read.SelectionKnown &&
                    allowClipboard && Policy.Mode == "compatible")
                    text = await RunClipboardFallbackAsync(request.Frame, gen, process);

                if (gen == _captureGen && !_disposed && request.IsForeground())
                    CompleteCapture(gen, text, process);
            }
            catch (Exception ex) { Log.Exception("capture pipeline", ex); }
        }

        // Manual clipboard fallback is a single transaction. Keep its snapshot in
        // the helper so cancellation never kills a pending clipboard restore.
        private Task<string> RunClipboardFallbackAsync(IntPtr targetHwnd, int gen, string process)
        {
            if (Interlocked.CompareExchange(ref _clipboardBusy, 1, 0) != 0) return Task.FromResult("");
            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                var th = new Thread(delegate()
                {
                    string r = "";
                    try { r = TryClipboardFallback(targetHwnd, gen); }
                    catch (Exception ex) { Log.Exception("clipboard fallback worker", ex); }
                    finally
                    {
                        Interlocked.Exchange(ref _clipboardBusy, 0);
                        tcs.TrySetResult(r ?? "");
                    }
                });
                th.IsBackground = true;
                th.SetApartmentState(ApartmentState.STA);
                th.Name = "clipboard-fallback";
                th.Start();
                return WaitFallbackAsync(tcs.Task, gen, process);
            }
            catch { Interlocked.Exchange(ref _clipboardBusy, 0); throw; }
        }

        private async Task<string> WaitFallbackAsync(Task<string> task, int gen, string process)
        {
            if (await Task.WhenAny(task, Task.Delay(3000)) == task) return task.Result;
            Interlocked.CompareExchange(ref _clipboardBusy, 2, 1);
            if (gen == _captureGen) CancelPendingCapture();
            PauseApplication(process);
            return "";
        }

        /// <summary>
        /// Careful Ctrl+C fallback on an STA worker: snapshot clipboard ->
        /// SendInput Ctrl+C (once) -> wait for a sequence change and
        /// text -> restore the old clipboard once. Logs only lengths/timings/
        /// sequence numbers, never clipboard contents.
        /// </summary>
        private string TryClipboardFallback(IntPtr targetHwnd, int gen)
        {
            if (_disposed || gen != _captureGen) return "";
            if (Native.GetForegroundWindow() != targetHwnd) return "";

            // Do not synthesize chords while the user is still holding modifiers.
            for (int i = 0; i < 8 && Native.AnyModifierDown(); i++) Thread.Sleep(15);
            if (Native.AnyModifierDown())
            {
                Log.Info("clipboard fallback skipped: modifier keys still held");
                return "";
            }

            if (gen != _captureGen) return "";
            if (ClipboardService.IsProtectedClipboard())
            {
                Log.Info("clipboard fallback skipped: protected clipboard");
                return "";
            }
            uint seqBefore = ClipboardService.Sequence();
            ClipboardSnapshot snap = ClipboardSnapshot.Capture();
            if (!snap.Captured)
            {
                Log.Info("clipboard fallback skipped: current clipboard could not be snapshotted");
                return "";
            }
            if (Native.GetForegroundWindow() != targetHwnd)
            {
                Log.Info("clipboard fallback skipped: foreground changed");
                return "";
            }

            Stopwatch total = Stopwatch.StartNew();
            string text = "";
            bool changed = false;
            bool restored = false;
            bool sendFailed = false;
            uint seqAfter = seqBefore;
            try
            {
                if (gen != _captureGen || _disposed) return "";
                if (ClipboardService.Sequence() != seqBefore || ClipboardService.IsProtectedClipboard() ||
                    Native.GetForegroundWindow() != targetHwnd)
                {
                    Log.Info("clipboard fallback stopped: foreground or clipboard changed");
                    return "";
                }
                if (gen != _captureGen || _disposed) return "";
                if (!Native.SendCtrlC())
                {
                    sendFailed = true;
                    Log.Warn("clipboard fallback: SendInput Ctrl+C failed");
                }
                else
                {
                    long attemptStart = total.ElapsedMilliseconds;
                    long changedAt = -1;
                    while (total.ElapsedMilliseconds - attemptStart < 400)
                    {
                        Thread.Sleep(5);
                        seqAfter = ClipboardService.Sequence();
                        if (seqAfter == seqBefore) continue;
                        if (!changed)
                        {
                            changed = true;
                            changedAt = total.ElapsedMilliseconds;
                        }
                        string t = ClipboardService.GetTextWithRetry(2);
                        if (!string.IsNullOrEmpty(t))
                        {
                            text = ClipboardService.NormalizeText(t);
                            break;
                        }
                        if (total.ElapsedMilliseconds - changedAt > 170) break; // clipboard changed to a non-text payload
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Exception("clipboard fallback", ex);
            }
            if (changed)
            {
                Thread.Sleep(6);
                if (ClipboardService.Sequence() == seqAfter) restored = snap.Restore();
            }
            Log.Info("clipboard fallback captured=" + (text.Length > 0) + " chars=" + text.Length
                + " changed=" + changed + " sendFailed=" + sendFailed
                + " seqBefore=" + seqBefore + " seqAfter=" + seqAfter
                + " restored=" + restored + " ms=" + total.ElapsedMilliseconds);
            return text;
        }

        private void SetToolbarText(string text)
        {
            _selectionText = string.IsNullOrWhiteSpace(text) ? "" : text;
            _toolbar.View.SetSelectionAvailable(_selectionText.Length > 0);
        }

        private void ShowToolbar(string text, string sourceProc)
        {
            SetToolbarText(text);
            _toolbarTimer.Stop();
            _toolbar.ShowAt(_anchor);
            _toolbarTimer.Show(_cfg.ToolbarTimeoutSeconds);
            uint totalMs = unchecked((uint)Environment.TickCount - _captureStartedAt);
            Log.Info("toolbar shown chars=" + text.Length + " trigger=" + _selectionTrigger + " proc=" + sourceProc
                + " anchor=" + _anchor.X + "," + _anchor.Y + " totalMs=" + totalMs);
        }

        // ------------------------------------------------------------------
        // toolbar actions
        // ------------------------------------------------------------------
        private void OnTranslateClicked()
        {
            if (_disposed || !EffectiveEnabled || !_toolbar.IsShown) return;
            if (string.IsNullOrEmpty(_selectionText)) return;
            try
            {
                string text = _selectionText;
                Native.POINT anchor = _anchor;
                HideToolbar();
                OpenCard(text, anchor);
            }
            catch (Exception ex) { Log.Exception("translate click", ex); }
        }

        private void OpenCard(string text, Native.POINT anchor)
        {
            CardWindow card = PrepareCard();
            Log.Info("opening card anchor=" + anchor.X + "," + anchor.Y + " chars=" + text.Length);
            card.OpenForSelection(text, anchor);
        }

        private CardWindow PrepareCard()
        {
            if (_card != null)
            {
                CardWindow old = _card;
                _card = null;
                try { old.CloseSilently(); } catch { }
            }
            CardWindow card = new CardWindow(_palette, _cfg, _host);
            _card = card;
            card.CardClosed += delegate(CardWindow c)
            {
                if (ReferenceEquals(_card, c)) _card = null;
            };
            return card;
        }

        private void OnHistoryClicked()
        {
            if (_disposed || !EffectiveEnabled) return;
            try
            {
                Native.POINT anchor = _anchor;
                HideToolbar();
                CardWindow card = PrepareCard();
                card.OpenHistory(anchor);
            }
            catch (Exception ex) { Log.Exception("history click", ex); }
        }

        private void OnCopyClicked()
        {
            if (_disposed || !EffectiveEnabled || !_toolbar.IsShown || string.IsNullOrEmpty(_selectionText)) return;
            try
            {
                bool ok = ClipboardService.SetText(_selectionText);
                _toolbar.View.SetFeedback(ok ? ToolbarFeedback.Copied : ToolbarFeedback.CopyFailed);
                _toolbarTimer.ShowCopyFeedback(ok);
                Log.Info("copy-selection ok=" + ok + " chars=" + _selectionText.Length);
            }
            catch (Exception ex) { Log.Exception("copy click", ex); }
        }

        private void HideToolbar()
        {
            CancelPendingCapture();
            try
            {
                _toolbarTimer.Stop();
                if (_toolbar.IsShown) _toolbar.HideToolbar();
                SetToolbarText("");
                _toolbar.View.SetFeedback(ToolbarFeedback.None);
            }
            catch (Exception ex) { Log.Exception("hide toolbar", ex); }
        }

        // ------------------------------------------------------------------
        // dev/test helpers (only reachable when the process was started with --dev)
        // ------------------------------------------------------------------
        public void DevSimulateSelection(string text, int x, int y, bool hotkey)
        {
            if (_card != null) _card.CloseByUser();
            _lastCaptureSkip = "";
            if (!EffectiveEnabled || _screenshotActive)
            {
                HideToolbar();
                return;
            }
            int gen = BeginCapture(new Native.POINT(x, y), hotkey ? CaptureTrigger.Hotkey : CaptureTrigger.Dev, "dev");
            CompleteCapture(gen, text, "dev");
        }

        /// <summary>
        /// Test-only: feed synthetic mouse messages into the same handler the WH_MOUSE_LL
        /// callback posts to (OnMouseMessage). Because the desktop is locked, StartCapture
        /// stops at the foreground check, but click counting, drag threshold, own-window
        /// detection and dismissal logic are exercised for real.
        /// </summary>
        public string DevMouse(string kind, int x, int y)
        {
            Native.POINT pt = new Native.POINT(x, y);
            uint t = unchecked((uint)Environment.TickCount);
            switch (kind)
            {
                case "down":
                    HandleLeftDown(pt, t);
                    return "ok";
                case "move":
                    if (_down && !_downOwn && !_dragging)
                    {
                        int dx = pt.X - _downPt.X;
                        int dy = pt.Y - _downPt.Y;
                        if (dx * dx + dy * dy >= _dragThresholdSq) _dragging = true;
                    }
                    return "ok";
                case "up":
                    HandleLeftUp(pt);
                    return "ok";
                case "rdown":
                    OnMouseMessage(Native.WM_RBUTTONDOWN, pt, t);
                    return "ok";
                case "wheel":
                    OnMouseMessage(Native.WM_MOUSEWHEEL, pt, t);
                    return "ok";
                default:
                    return "unknown";
            }
        }

        public string DevClick(string target)
        {
            string t = target ?? "";
            if (t == "toolbar-translate")
            {
                if (!_toolbar.IsShown) return "toolbar-hidden";
                ((DshButton)_toolbar.View.TranslateButton).PerformClick();
                return "ok";
            }
            if (t == "toolbar-copy")
            {
                if (!_toolbar.IsShown) return "toolbar-hidden";
                ((DshButton)_toolbar.View.CopyButton).PerformClick();
                return "ok";
            }
            if (t == "toolbar-history")
            {
                if (!_toolbar.IsShown) return "toolbar-hidden";
                ((DshButton)_toolbar.View.HistoryButton).PerformClick();
                return "ok";
            }
            if (t == "outside-click")
            {
                HideToolbar();
                if (_card != null) _card.CloseByUser();
                return "ok";
            }
            if (t == "card-copy" || t == "card-stop" || t == "card-retry" || t == "card-close" || t == "card-action")
            {
                if (_card == null) return "card-not-open";
                return _card.DevClick(t.StartsWith("card-") ? t.Substring(5) : t);
            }
            return "unknown-target";
        }

        public Dictionary<string, object> DevState()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["toolbarVisible"] = _toolbar.IsShown;
            d["toolbarTranslateEnabled"] = _toolbar.View.TranslateButton.IsEnabled;
            d["toolbarCopyEnabled"] = _toolbar.View.CopyButton.IsEnabled;
            d["toolbarHistoryEnabled"] = _toolbar.View.HistoryButton.IsEnabled;
            d["toolbarFeedback"] = _toolbar.View.Feedback.ToString();
            d["toolbarAnchor"] = new int[] { _anchor.X, _anchor.Y };
            try
            {
                Native.RECT tr = _toolbar.PillRectPhysical();
                d["toolbarRect"] = new int[] { tr.Left, tr.Top, tr.Width, tr.Height };
                d["toolbarDpi"] = Native.DpiForWindowSafe(_toolbar.Hwnd);
            }
            catch { }
            d["paused"] = _paused;
            d["mouseDown"] = _down;
            d["mouseOwn"] = _downOwn;
            d["mouseDrag"] = _dragging;
            d["clickCount"] = _clickCount;
            d["lastCaptureSkip"] = _lastCaptureSkip;
            try { if (TrayMenuOpenProvider != null) d["trayMenuOpen"] = TrayMenuOpenProvider(); } catch { }
            d["enabled"] = _cfg.Enabled;
            d["autoCapture"] = _cfg.AutoCapture;
            d["toolbarTimeoutSeconds"] = _cfg.ToolbarTimeoutSeconds;
            d["appearance"] = _palette != null ? _palette.Name : "";
            d["hotkey"] = _cfg.Hotkey;
            d["hotkeyRegistered"] = IsHotkeyRegistered;
            d["hotkeyError"] = HotkeyError;
            try { d["toolbarExStyle"] = _toolbar.ExStyle; } catch { }
            try { d["foregroundHwnd"] = Native.HwndValue(Native.GetForegroundWindow()); } catch { }
            try
            {
                Native.RECT wa, ma;
                uint wdpi;
                if (Native.TryGetWorkArea(_anchor, out wa, out ma, out wdpi))
                {
                    d["workArea"] = new int[] { wa.Left, wa.Top, wa.Right, wa.Bottom };
                    d["monitorRect"] = new int[] { ma.Left, ma.Top, ma.Right, ma.Bottom };
                    d["anchorMonitorDpi"] = (int)wdpi;
                }
            }
            catch { }
            d["selectionLength"] = _selectionText != null ? _selectionText.Length : 0;
            CardWindow c = _card;
            if (c != null)
            {
                try { d["card"] = c.DevState(); } catch { d["card"] = null; }
            }
            else
            {
                d["card"] = null;
            }
            return d;
        }

        // ------------------------------------------------------------------
        // dispose
        // ------------------------------------------------------------------
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _reader.Dispose();
            _captureGen++;
            try { _toolbarTimer.Stop(); } catch { }
            try
            {
                if (_mouseHook != IntPtr.Zero)
                {
                    Native.UnhookWindowsHookEx(_mouseHook);
                    _mouseHook = IntPtr.Zero;
                }
            }
            catch { }
            try
            {
                if (_card != null)
                {
                    CardWindow c = _card;
                    _card = null;
                    c.CloseSilently();
                }
            }
            catch { }
            try { if (_toolbar != null) _toolbar.Close(); } catch { }
            Log.Info("controller disposed");
        }
    }
}
