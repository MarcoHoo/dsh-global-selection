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

namespace DshGlobalSelection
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
        private const int ChromiumRetryDelayMs = 60;
        private const int RetryDelayMs = 45;

        private readonly HostBridge _host;
        private readonly HelperConfig _cfg;
        private readonly Dispatcher _dispatcher;
        private readonly int _myPid;
        private readonly ToolbarTimer _toolbarTimer;

        private Palette _palette;
        private bool _paused;
        private bool _disposed;
        private bool _capturing;
        private bool _screenshotActive;
        private int _captureGen;
        private bool _hotkeyInitialized;

        private ToolbarWindow _toolbar;
        private CardWindow _card;
        private HotkeyManager _hotkey;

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
        public bool IsHotkeyRegistered { get { return _hotkey != null && _hotkey.IsRegistered; } }
        public string HotkeyError { get { return _hotkey != null ? _hotkey.LastError : ""; } }
        /// <summary>Invoked on a mouse-down outside all helper windows (used to dismiss the tray menu).</summary>
        public Action OutsideMouseDown;
        /// <summary>Invoked for every mouse-button-down (after the screenshot overlay closes); used for pin selection state.</summary>
        public Action<int, int> MouseDownObserver;
        /// <summary>Optional test/status hook: reports whether the tray menu is open.</summary>
        public Func<bool> TrayMenuOpenProvider;
        /// <summary>Returns the tray menu HWND while it is open (for own-window click detection).</summary>
        public Func<IntPtr> TrayMenuHwndProvider;

        public SelectionController(HostBridge host, HelperConfig cfg, Palette palette)
        {
            _host = host;
            _cfg = cfg;
            _palette = palette;
            _dispatcher = Dispatcher.CurrentDispatcher;
            _myPid = Process.GetCurrentProcess().Id;
            int t = Math.Max(Native.GetSystemMetrics(Native.SM_CXDRAG), 4);
            _dragThresholdSq = t * t;

            _toolbar = new ToolbarWindow(palette);
            _toolbar.View.TranslateClicked += delegate { OnTranslateClicked(); };
            _toolbar.View.CopyClicked += delegate { OnCopyClicked(); };
            _toolbar.View.HistoryClicked += delegate { OnHistoryClicked(); };

            _toolbarTimer = new ToolbarTimer(HideToolbar);

            _hotkey = new HotkeyManager();
            _hotkey.Pressed += delegate { OnHotkey(); };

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
            UiaCapture.Prewarm();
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

                if (!_hotkeyInitialized || previous == null || !string.Equals(previous.Hotkey ?? "", _cfg.Hotkey ?? "", StringComparison.Ordinal))
                {
                    _hotkeyInitialized = true;
                    bool ok = _hotkey.Apply(_cfg.Hotkey);
                    if (!ok && !string.IsNullOrEmpty(_cfg.Hotkey) && _cfg.Hotkey.Trim().Length > 0)
                    {
                        try { _host.SendLog("warn", "hotkey unavailable: " + _cfg.Hotkey); } catch { }
                    }
                }
                if (!_cfg.Enabled)
                {
                    CancelPendingCapture();
                    HideToolbar();
                    if (_card != null) _card.CloseByUser();
                }
                else if (!_cfg.AutoCapture)
                {
                    CancelPendingCapture();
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
                CancelPendingCapture();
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
                        CancelPendingCapture();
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
            CancelPendingCapture();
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
            CancelPendingCapture();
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
                IntPtr fg = Native.GetForegroundWindow();
                if (fg == IntPtr.Zero || IsOwnWindow(fg)) return;
                string cls = Native.ClassNameOf(fg);
                string proc = Native.ProcessNameOfPid(Native.PidOfWindow(fg));
                if (AppRules.IsLockOrLogon(proc)) return;
                if (AppRules.IsShellSurfaceForClicks(proc, cls)) { Log.Info("hotkey: skipped (shell surface " + proc + ")"); return; }
                if (_cfg.SkipDSH && AppRules.IsDshProcess(proc)) { Log.Info("hotkey: skipped (DSH process)"); return; }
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
                CancelPendingCapture();

                IntPtr fg = Native.GetForegroundWindow();
                if (fg == IntPtr.Zero) { _lastCaptureSkip = "no foreground window"; return; }
                if (IsOwnWindow(fg)) { _lastCaptureSkip = "own window is foreground"; return; }
                string cls = Native.ClassNameOf(fg);
                uint pid = Native.PidOfWindow(fg);
                string proc = Native.ProcessNameOfPid(pid);
                if (AppRules.IsLockOrLogon(proc))
                {
                    _lastCaptureSkip = "lock/logon foreground";
                    Log.Info("capture skipped: lock/logon foreground");
                    return;
                }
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
                if (_cfg.SkipDSH && AppRules.IsDshProcess(proc))
                {
                    _lastCaptureSkip = "DSH process";
                    Log.Info("capture skipped: DSH process");
                    return;
                }

                bool allowClipboard = !AppRules.IsTerminal(proc, cls) && pid != (uint)_myPid
                    && !string.Equals(proc, "GlobalSelection", StringComparison.OrdinalIgnoreCase);
                bool isClick = trigger == CaptureTrigger.Click;
                Native.POINT downPoint = trigger == CaptureTrigger.Drag ? _downPt : anchor;
                if (trigger == CaptureTrigger.Drag || trigger == CaptureTrigger.Click)
                {
                    // Title-bar / scrollbar / border / menu drags and clicks are window chrome,
                    // never a text selection: skip them before any capture or synthetic Ctrl+C.
                    int hit = Native.HitTestAt(downPoint);
                    if (hit >= 2 && hit <= 21)
                    {
                        _lastCaptureSkip = "non-client mouse gesture (" + hit + ")";
                        Log.Info("capture skipped: non-client mouse gesture (nchittest=" + hit + ")");
                        return;
                    }
                }

                _lastCaptureSkip = "";
                _captureStartedAt = unchecked((uint)Environment.TickCount);
                int gen = ++_captureGen;
                _capturing = true;
                _selectionTrigger = trigger;
                HideToolbar();
                // UIA bounding-rect sanity (physical pixels, verified for Notepad / WPF / WinForms /
                // Chrome by the selection probe) runs on top of the WM_NCHITTEST rejection:
                // click => mouse-up near the selected glyphs; drag => mouse-down near them.
                int geometry = trigger == CaptureTrigger.Click ? 1 : (trigger == CaptureTrigger.Drag ? 2 : 0);
                Log.Info("capture start trigger=" + trigger + " proc=" + proc + " clipboardFallback=" + allowClipboard);
                RunCaptureAsync(gen, anchor, trigger, fg, pid, proc, allowClipboard, isClick, downPoint, geometry);
            }
            catch (Exception ex)
            {
                Log.Exception("start capture", ex);
            }
        }

        private void CancelPendingCapture()
        {
            _captureGen++;
            _capturing = false;
        }

        // ------------------------------------------------------------------
        // capture pipeline
        // ------------------------------------------------------------------
        private async void RunCaptureAsync(int gen, Native.POINT anchor, CaptureTrigger trigger, IntPtr targetHwnd,
            uint targetPid, string targetProc, bool allowClipboard, bool isClick, Native.POINT downPoint, int geometry)
        {
            try
            {
                int firstDelay = trigger == CaptureTrigger.Hotkey ? HotkeyDelayMs
                    : trigger == CaptureTrigger.Click ? ClickDelayMs : DragDelayMs;
                await Task.Delay(firstDelay);
                if (gen != _captureGen || _disposed) return;
                if (!EffectiveEnabled) return;
                if (Native.GetForegroundWindow() != targetHwnd)
                {
                    Log.Info("capture aborted: foreground changed before UIA");
                    return;
                }

                bool chromium = AppRules.IsChromiumLike(targetProc);
                UiaCaptureResult uia = await RunUiaAsync(targetHwnd, targetPid, targetProc, anchor, downPoint, geometry, chromium ? 1250 : 1100);
                if (gen != _captureGen || _disposed) return;
                string text = uia.Text ?? "";
                if (uia.Stale)
                {
                    Log.Info("capture aborted: UIA selection does not match the mouse gesture (" + uia.Path + ")");
                    return;
                }
                if (text.Length > 0) Log.Info("uia captured chars=" + text.Length + " path=" + uia.Path + " ms=" + uia.ElapsedMs);
                else Log.Info("uia miss path=" + (uia.Path ?? "") + " ms=" + uia.ElapsedMs);
                // Chromium lazily enables renderer accessibility on the first UIA query. Do not
                // send a synthetic Ctrl+C on pass 1 for Chromium: give UIA a short retry instead.
                if (text.Length == 0 && allowClipboard && !chromium)
                {
                    if (Native.GetForegroundWindow() == targetHwnd)
                    {
                        text = await RunClipboardFallbackAsync(targetHwnd);
                    }
                }

                // One retry when the app finalised the selection a little late (or Chromium's UIA
                // tree was still waking up). The clipboard fallback is allowed on the retry.
                if (text.Length == 0 && trigger != CaptureTrigger.Hotkey && gen == _captureGen && !_disposed)
                {
                    await Task.Delay(chromium ? ChromiumRetryDelayMs : RetryDelayMs);
                    if (gen != _captureGen || _disposed || !EffectiveEnabled) return;
                    if (Native.GetForegroundWindow() != targetHwnd) return;
                    uia = await RunUiaAsync(targetHwnd, targetPid, targetProc, anchor, downPoint, geometry, 800);
                    if (gen != _captureGen || _disposed) return;
                    if (uia.Stale)
                    {
                        Log.Info("capture aborted: UIA selection does not match the mouse gesture (retry, " + uia.Path + ")");
                        return;
                    }
                    text = uia.Text ?? "";
                    if (text.Length > 0) Log.Info("uia captured chars=" + text.Length + " path=" + uia.Path + " ms=" + uia.ElapsedMs + " (retry)");
                    else Log.Info("uia miss path=" + (uia.Path ?? "") + " ms=" + uia.ElapsedMs + " (retry)");
                    if (text.Length == 0 && allowClipboard && Native.GetForegroundWindow() == targetHwnd)
                    {
                        text = await RunClipboardFallbackAsync(targetHwnd);
                    }
                }

                if (gen != _captureGen || _disposed) return;
                if (text.Length == 0)
                {
                    Log.Info("capture empty trigger=" + trigger + " proc=" + targetProc);
                    return;
                }
                if (!EffectiveEnabled) return;
                if (Native.GetForegroundWindow() != targetHwnd)
                {
                    Log.Info("capture aborted: foreground changed before popup");
                    return;
                }
                ShowSelection(text, anchor, trigger, targetProc);
            }
            catch (Exception ex)
            {
                Log.Exception("capture pipeline", ex);
            }
            finally
            {
                if (gen == _captureGen) _capturing = false;
            }
        }

        private static Task<UiaCaptureResult> RunUiaAsync(IntPtr targetHwnd, uint targetPid, string targetProc,
            Native.POINT anchor, Native.POINT downPoint, int geometry, int timeoutMs)
        {
            TaskCompletionSource<UiaCaptureResult> tcs = new TaskCompletionSource<UiaCaptureResult>();
            Thread th = new Thread(delegate()
            {
                UiaCaptureResult r;
                try { r = UiaCapture.TryCapture(targetHwnd, targetPid, targetProc, anchor, downPoint, geometry); }
                catch (Exception ex)
                {
                    r = new UiaCaptureResult();
                    r.Path = "exception:" + ex.GetType().Name;
                }
                tcs.TrySetResult(r);
            });
            th.IsBackground = true;
            th.Name = "uia-capture";
            th.Start();
            return WaitWithTimeout(tcs.Task, timeoutMs);
        }

        private static async Task<UiaCaptureResult> WaitWithTimeout(Task<UiaCaptureResult> task, int timeoutMs)
        {
            Task completed = await Task.WhenAny(task, Task.Delay(timeoutMs));
            if (completed == task)
            {
                try { return task.Result; } catch { }
            }
            UiaCaptureResult r = new UiaCaptureResult();
            r.Path = "timeout";
            Log.Info("UIA capture timed out after " + timeoutMs + "ms");
            return r;
        }

        /// <summary>
        /// Run the Ctrl+C fallback on its own STA worker. Clipboard snapshots and
        /// the two short copy attempts must never block the WPF thread that
        /// receives the low-level mouse hook: a slow callback can make Windows
        /// silently drop WH_MOUSE_LL, after which no further drags are seen until
        /// the helper restarts. Keeping the UI thread free avoids that failure.
        /// </summary>
        private Task<string> RunClipboardFallbackAsync(IntPtr targetHwnd)
        {
            TaskCompletionSource<string> tcs = new TaskCompletionSource<string>();
            Thread th = new Thread(delegate()
            {
                string r = "";
                try { r = TryClipboardFallback(targetHwnd); }
                catch (Exception ex) { Log.Exception("clipboard fallback worker", ex); }
                tcs.TrySetResult(r ?? "");
            });
            th.IsBackground = true;
            th.SetApartmentState(ApartmentState.STA);
            th.Name = "clipboard-fallback";
            th.Start();
            return WaitFallbackAsync(tcs.Task, 3000);
        }

        private static async Task<string> WaitFallbackAsync(Task<string> task, int timeoutMs)
        {
            Task completed = await Task.WhenAny(task, Task.Delay(timeoutMs));
            if (completed == task)
            {
                try { return task.Result ?? ""; } catch { return ""; }
            }
            Log.Warn("clipboard fallback worker timed out after " + timeoutMs + "ms");
            return "";
        }

        /// <summary>
        /// Careful Ctrl+C fallback on an STA worker: snapshot clipboard ->
        /// SendInput Ctrl+C (up to two attempts) -> wait for a sequence change and
        /// text -> restore the old clipboard once. Logs only lengths/timings/
        /// sequence numbers, never clipboard contents.
        /// </summary>
        private string TryClipboardFallback(IntPtr targetHwnd)
        {
            if (_disposed) return "";
            if (Native.GetForegroundWindow() != targetHwnd) return "";

            // Do not synthesize chords while the user is still holding modifiers.
            for (int i = 0; i < 8 && Native.AnyModifierDown(); i++) Thread.Sleep(15);
            if (Native.AnyModifierDown())
            {
                Log.Info("clipboard fallback skipped: modifier keys still held");
                return "";
            }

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

            uint seqBefore = ClipboardService.Sequence();
            Stopwatch total = Stopwatch.StartNew();
            string text = "";
            bool changed = false;
            bool restored = false;
            bool sendFailed = false;
            int attempts = 0;
            uint seqAfter = seqBefore;
            try
            {
                while (attempts < 2 && text.Length == 0 && total.ElapsedMilliseconds < 1800)
                {
                    if (Native.GetForegroundWindow() != targetHwnd)
                    {
                        Log.Info("clipboard fallback stopped: foreground changed before attempt");
                        break;
                    }
                    attempts++;
                    if (!Native.SendCtrlC())
                    {
                        sendFailed = true;
                        Log.Warn("clipboard fallback: SendInput Ctrl+C failed (attempt " + attempts + ")");
                        break;
                    }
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
                    if (text.Length > 0 || changed) break;
                    Thread.Sleep(70);
                }
                if (changed)
                {
                    Thread.Sleep(6);
                    restored = snap.Restore();
                }
            }
            catch (Exception ex)
            {
                Log.Exception("clipboard fallback", ex);
                try { if (changed) restored = snap.Restore(); } catch { }
            }
            Log.Info("clipboard fallback captured=" + (text.Length > 0) + " chars=" + text.Length
                + " attempts=" + attempts + " changed=" + changed + " sendFailed=" + sendFailed
                + " seqBefore=" + seqBefore + " seqAfter=" + seqAfter
                + " restored=" + restored + " ms=" + total.ElapsedMilliseconds);
            return text;
        }

        private void ShowSelection(string text, Native.POINT anchor, CaptureTrigger trigger, string sourceProc)
        {
            _selectionText = text;
            _anchor = anchor;
            _selectionTrigger = trigger;
            _toolbarTimer.Stop();
            _toolbar.ShowAt(anchor);
            _toolbarTimer.Show(_cfg.ToolbarTimeoutSeconds);
            uint totalMs = unchecked((uint)Environment.TickCount - _captureStartedAt);
            Log.Info("toolbar shown chars=" + text.Length + " trigger=" + trigger + " proc=" + sourceProc
                + " anchor=" + anchor.X + "," + anchor.Y + " totalMs=" + totalMs);
        }

        // ------------------------------------------------------------------
        // toolbar actions
        // ------------------------------------------------------------------
        private void OnTranslateClicked()
        {
            if (_disposed || !EffectiveEnabled) return;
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
            if (_disposed || string.IsNullOrEmpty(_selectionText)) return;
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
            try
            {
                _toolbarTimer.Stop();
                if (_toolbar.IsShown) _toolbar.HideToolbar();
                _toolbar.View.SetFeedback(ToolbarFeedback.None);
            }
            catch (Exception ex) { Log.Exception("hide toolbar", ex); }
        }

        // ------------------------------------------------------------------
        // dev/test helpers (only reachable when the process was started with --dev)
        // ------------------------------------------------------------------
        public void DevSimulateSelection(string text, int x, int y)
        {
            CancelPendingCapture();
            HideToolbar();
            if (_card != null) _card.CloseByUser();
            _lastCaptureSkip = "";
            if (!EffectiveEnabled)
            {
                _selectionText = "";
                Log.Info("dev simulate skipped: helper disabled or paused");
                return;
            }
            if (string.IsNullOrEmpty(text)) { _selectionText = ""; return; }
            _captureStartedAt = unchecked((uint)Environment.TickCount);
            ShowSelection(text, new Native.POINT(x, y), CaptureTrigger.Dev, "dev");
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
                CancelPendingCapture();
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
            try { if (_hotkey != null) _hotkey.Dispose(); } catch { }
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
