using System;

namespace DshScreenKit
{
    // Composition and lifecycle for the selection feature. The host keeps its
    // existing entry points for settings, hotkeys, tray, screenshot and pin events.
    internal sealed partial class SelectionController : IDisposable
    {
        private readonly HostBridge _host;
        private readonly HelperConfig _cfg;
        private readonly SelectionCoordinator _coordinator;
        private readonly ToolbarController _windows;
        private readonly SelectionInput _input;
        private bool _disposed;
        private bool _paused;
        private bool _screenshotActive;

        internal readonly CapturePolicy Policy;
        internal readonly HotkeyBinding Shortcut;
        internal Action<string> AppPaused { get { return _coordinator.AppPaused; } set { _coordinator.AppPaused = value; } }
        public Action OutsideMouseDown { set { _input.OutsideMouseDown = value; } }
        public Action<int, int> MouseDownObserver { set { _input.MouseDownObserver = value; } }
        public Func<IntPtr> TrayMenuHwndProvider { set { _windows.TrayMenuHwndProvider = value; } }
        public Func<bool> TrayMenuOpenProvider;
        public HelperConfig Config { get { return _cfg; } }
        public bool IsPaused { get { return _paused; } }
        public bool ScreenshotActive { get { return _screenshotActive; } }
        public Palette CurrentPalette { get { return _windows.Palette; } }
        public ToolbarWindow Toolbar { get { return _windows.Toolbar; } }
        public CardWindow Card { get { return _windows.Card; } }
        public bool IsHotkeyRegistered { get { return Shortcut != null && Shortcut.IsRegistered; } }
        public string HotkeyError { get { return Shortcut != null ? Shortcut.LastError : ""; } }

        public SelectionController(HostBridge host, HelperConfig cfg, Palette palette, string rulesPath = null)
        {
            _host = host;
            _cfg = cfg;
            Policy = new CapturePolicy(rulesPath);
            _windows = new ToolbarController(host, cfg, palette, Enabled);
            _coordinator = new SelectionCoordinator(cfg, Policy, _windows, Enabled,
                new SelectionWorker(), new ClipboardFallback());
            _windows.Dismissed = _coordinator.Invalidate;
            _input = new SelectionInput(_windows, _coordinator);
            _input.Configure(Enabled() && cfg.AutoCapture);
            Shortcut = new HotkeyBinding("hotkey", c => c.Hotkey, OnHotkey);
        }

        private bool Enabled() { return !_disposed && _cfg.Enabled && !_paused && !_screenshotActive; }

        private void OnHotkey()
        {
            if (!Enabled()) return;
            Native.POINT point;
            Native.GetCursorPos(out point);
            _coordinator.Start(point, CaptureTrigger.Hotkey, point, IntPtr.Zero);
        }

        public void ApplyConfig(HelperConfig previous)
        {
            try
            {
                _windows.ApplyConfig(previous);
                _input.Configure(Enabled() && _cfg.AutoCapture);
                if (!_cfg.Enabled)
                {
                    _coordinator.Cancel();
                    _windows.ClosePopups();
                }
                else if (!_cfg.AutoCapture && _coordinator.Trigger != CaptureTrigger.Hotkey)
                    _coordinator.Cancel();
            }
            catch (Exception ex) { Log.Exception("apply config", ex); }
        }

        public void TogglePauseLocal()
        {
            if (_disposed) return;
            _paused = !_paused;
            _input.Configure(Enabled() && _cfg.AutoCapture);
            if (_paused)
            {
                _coordinator.Cancel();
                _windows.ClosePopups();
            }
            try { _host.SendSuspended(_paused); } catch { }
            Log.Info("local pause=" + _paused);
        }

        internal void RulesChanged()
        {
            _windows.HideToolbar();
            _coordinator.Cancel();
        }

        public void BeginScreenshotSession()
        {
            _screenshotActive = true;
            _input.Suspend(true);
            _coordinator.Cancel();
            _windows.HideToolbar();
        }

        public void EndScreenshotSession()
        {
            _screenshotActive = false;
            _input.Configure(Enabled() && _cfg.AutoCapture);
            _input.Suspend(false);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _input.Dispose();
            _coordinator.Dispose();
            _windows.Dispose();
            Log.Info("controller disposed");
        }
    }
}
