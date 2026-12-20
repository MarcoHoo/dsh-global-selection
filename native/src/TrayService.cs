// TrayService.cs - WinForms NotifyIcon for discoverability/status. The
// production right-click menu is a native ContextMenuStrip: a WPF popup
// cannot reliably receive clicks from the Windows notification-overflow
// flyout, which collapses and takes foreground while the menu is opening.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace DshGlobalSelection
{
    internal sealed class TrayService : IDisposable
    {
        private readonly NotifyIcon _notify;
        private readonly Func<Palette> _getPalette;
        private readonly Func<HelperConfig> _getConfig;
        private readonly Func<bool> _isPaused;
        private readonly Action _togglePause;
        private readonly Func<bool> _openDsh;
        private readonly Action _startScreenshot;
        private readonly Action _pinFromClipboard;
        private readonly Func<int> _getPinCount;
        private readonly Func<bool> _pinsHidden;
        private readonly Action _togglePinsHidden;
        private readonly Action _cancelAllPinClickThrough;
        private readonly Icon _icon;
        private readonly bool _ownsIcon;
        private readonly ContextMenuStrip _nativeMenu;
        private TrayMenuWindow _menu;
        private bool _disposed;

        public TrayService(Func<Palette> getPalette, Func<HelperConfig> getConfig, Func<bool> isPaused,
            Action togglePause, Func<bool> openDsh, string iconPath, Action startScreenshot,
            Action pinFromClipboard, Func<int> getPinCount, Func<bool> pinsHidden,
            Action togglePinsHidden, Action cancelAllPinClickThrough)
        {
            _getPalette = getPalette;
            _getConfig = getConfig;
            _isPaused = isPaused;
            _togglePause = togglePause;
            _openDsh = openDsh;
            _startScreenshot = startScreenshot;
            _pinFromClipboard = pinFromClipboard;
            _getPinCount = getPinCount;
            _pinsHidden = pinsHidden;
            _togglePinsHidden = togglePinsHidden;
            _cancelAllPinClickThrough = cancelAllPinClickThrough;

            _notify = new NotifyIcon();
            _nativeMenu = BuildNativeMenu();
            string iconSource;
            _icon = LoadIcon(iconPath, out _ownsIcon, out iconSource);
            try
            {
                _notify.Icon = _icon;
                Refresh();
                _notify.MouseDoubleClick += OnMouseDoubleClick;
                _notify.ContextMenuStrip = _nativeMenu;
                _notify.Visible = true;
                Log.Info("tray icon shown (iconSource=" + iconSource + ")");
            }
            catch (Exception ex)
            {
                Log.Exception("tray init", ex);
            }
            Refresh();
        }

        /// <summary>
        /// Native WinForms tray menu. Entries are rebuilt on each Opening so
        /// pause state and the feature switch are always current.
        /// </summary>
        private ContextMenuStrip BuildNativeMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei UI", 9F);
            menu.Opening += delegate
            {
                try
                {
                    menu.Items.Clear();
                    menu.RightToLeft = UiText.Direction == System.Windows.FlowDirection.RightToLeft ? RightToLeft.Yes : RightToLeft.No;
                    HelperConfig cfg = _getConfig();
                    bool paused = _isPaused();
                    string status = !cfg.Enabled ? UiText.Status("heroOff") : (paused ? UiText.Status("paused") : UiText.Status("running"));
                    ToolStripMenuItem header = new ToolStripMenuItem(status);
                    header.Enabled = false;
                    menu.Items.Add(header);
                    menu.Items.Add(new ToolStripSeparator());

                    ToolStripMenuItem shot = new ToolStripMenuItem(cfg.ScreenshotEnabled ? UiText.T("groupScreenshot") : UiText.T("groupScreenshot") + " · " + UiText.T("heroOff"));
                    shot.Enabled = cfg.ScreenshotEnabled;
                    if (cfg.ScreenshotEnabled && !string.IsNullOrEmpty(cfg.ScreenshotHotkey)) shot.ShortcutKeyDisplayString = cfg.ScreenshotHotkey;
                    shot.Click += delegate
                    {
                        try { if (_startScreenshot != null) _startScreenshot(); } catch (Exception ex) { Log.Exception("tray screenshot", ex); }
                    };
                    menu.Items.Add(shot);

                    ToolStripMenuItem pinClip = new ToolStripMenuItem(cfg.ScreenshotEnabled ? UiText.T("pinClipboard") : UiText.T("pinClipboard") + " · " + UiText.T("heroOff"));
                    pinClip.Enabled = cfg.ScreenshotEnabled;
                    if (cfg.ScreenshotEnabled && !string.IsNullOrEmpty(cfg.PinHotkey)) pinClip.ShortcutKeyDisplayString = cfg.PinHotkey;
                    pinClip.Click += delegate
                    {
                        try { if (_pinFromClipboard != null) _pinFromClipboard(); } catch (Exception ex) { Log.Exception("tray pin clipboard", ex); }
                    };
                    menu.Items.Add(pinClip);

                    int pinCount = _getPinCount != null ? _getPinCount() : 0;
                    if (pinCount > 0)
                    {
                        bool hidden = _pinsHidden != null && _pinsHidden();
                        ToolStripMenuItem hidePins = new ToolStripMenuItem(hidden ? UiText.T("showPins") : UiText.T("hidePins"));
                        hidePins.Click += delegate
                        {
                            try { if (_togglePinsHidden != null) _togglePinsHidden(); } catch (Exception ex) { Log.Exception("tray hide pins", ex); }
                        };
                        menu.Items.Add(hidePins);

                        ToolStripMenuItem cancelThrough = new ToolStripMenuItem(UiText.T("resetClicks"));
                        cancelThrough.Click += delegate
                        {
                            try { if (_cancelAllPinClickThrough != null) _cancelAllPinClickThrough(); } catch (Exception ex) { Log.Exception("tray cancel pin click-through", ex); }
                        };
                        menu.Items.Add(cancelThrough);
                    }

                    ToolStripMenuItem pause = new ToolStripMenuItem(paused ? UiText.T("resumeSelection") : UiText.T("pauseSelection"));
                    pause.Click += delegate
                    {
                        try { _togglePause(); } catch (Exception ex) { Log.Exception("tray pause", ex); }
                    };
                    menu.Items.Add(pause);

                    ToolStripMenuItem open = new ToolStripMenuItem(UiText.T("open") + " DeepSeek Harness");
                    open.Click += delegate
                    {
                        try
                        {
                            if (!_openDsh()) ShowBalloon(UiText.T("appTitle"), UiText.T("notFound"));
                        }
                        catch (Exception ex) { Log.Exception("tray open DSH", ex); }
                    };
                    menu.Items.Add(open);
                }
                catch (Exception ex) { Log.Exception("tray menu opening", ex); }
            };
            return menu;
        }

        private static Icon LoadIcon(string iconPath, out bool owns, out string source)
        {
            owns = false;
            source = "SystemIcons.Application";
            try
            {
                if (!string.IsNullOrEmpty(iconPath) && System.IO.File.Exists(iconPath))
                {
                    Icon ic = new Icon(iconPath);
                    owns = true;
                    source = "--icon file";
                    return ic;
                }
            }
            catch (Exception ex) { Log.Exception("load --icon", ex); }
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                Icon ic = Icon.ExtractAssociatedIcon(exe);
                if (ic != null) { owns = true; source = "embedded exe icon"; return ic; }
            }
            catch (Exception ex) { Log.Exception("extract app icon", ex); }
            return SystemIcons.Application;
        }

        public IntPtr MenuHwnd
        {
            get
            {
                try
                {
                    TrayMenuWindow m = _menu;
                    if (m != null && m.IsVisible) return m.Hwnd;
                }
                catch { }
                return IntPtr.Zero;
            }
        }

        public void Refresh()
        {
            if (_disposed) return;
            try
            {
                HelperConfig cfg = _getConfig();
                bool paused = _isPaused();
                string text = UiText.T("appTitle");
                if (paused) text += " · " + UiText.T("paused");
                else if (cfg != null && !cfg.Enabled) text += " · " + UiText.T("heroOff");
                _notify.Text = text.Length > 63 ? text.Substring(0, 62) + "…" : text;
            }
            catch (Exception ex) { Log.Exception("tray refresh", ex); }
        }

        private void OnMouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (_disposed) return;
            if (e.Button == MouseButtons.Left)
            {
                if (!_openDsh()) ShowBalloon(UiText.T("appTitle"), UiText.T("notFound"));
            }
        }

        public void ShowMenuForDev() { ShowMenu(); }

        /// <summary>Test/status hook: the open menu window (or null).</summary>
        public System.Windows.Window MenuWindowForSnapshot
        {
            get
            {
                try { TrayMenuWindow m = _menu; if (m != null && m.IsVisible) return m; } catch { }
                return null;
            }
        }

        private void ShowMenu()
        {
            try
            {
                if (_menu != null)
                {
                    try { _menu.Close(); } catch { }
                    _menu = null;
                }
                HelperConfig cfg = _getConfig();
                TrayMenuWindow m = new TrayMenuWindow(_getPalette(), cfg.Enabled, _isPaused(), cfg.Hotkey,
                    delegate { _togglePause(); }, delegate { _openDsh(); },
                    cfg.ScreenshotEnabled, cfg.ScreenshotHotkey, delegate { if (_startScreenshot != null) _startScreenshot(); });
                m.Closed += delegate
                {
                    if (ReferenceEquals(_menu, m)) _menu = null;
                };
                _menu = m;
                m.ShowAtCursor();
            }
            catch (Exception ex)
            {
                Log.Exception("tray menu", ex);
                _menu = null;
            }
        }

        public void ShowBalloon(string title, string text)
        {
            if (_disposed) return;
            try
            {
                _notify.BalloonTipTitle = title;
                _notify.BalloonTipText = text;
                _notify.ShowBalloonTip(2800);
            }
            catch { }
        }

        /// <summary>Close the tray menu if it is open (called on any outside mouse-down).</summary>
        public void CloseMenu()
        {
            try
            {
                TrayMenuWindow m = _menu;
                _menu = null;
                if (m != null) m.Close();
            }
            catch { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                if (_menu != null) { _menu.Close(); _menu = null; }
            }
            catch { }
            try
            {
                _notify.Visible = false;
                _notify.ContextMenuStrip = null;
                _notify.MouseDoubleClick -= OnMouseDoubleClick;
                _notify.Dispose();
            }
            catch { }
            try { _nativeMenu.Dispose(); } catch { }
            try
            {
                if (_ownsIcon && _icon != null) _icon.Dispose();
            }
            catch { }
        }
    }
}
