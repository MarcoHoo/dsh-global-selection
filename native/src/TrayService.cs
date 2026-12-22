// TrayService.cs - WinForms NotifyIcon for discoverability/status. The
// production right-click menu is a native ContextMenuStrip: a WPF popup
// cannot reliably receive clicks from the Windows notification-overflow
// flyout, which collapses and takes foreground while the menu is opening.
using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DshScreenKit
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
        private RecordingController _recording;
        private HotkeyManager _hotkeys;
        private Action _retryHotkeys;
        internal Action<string, string> HotkeyNotice;
        private HashSet<string> _reportedIssues = new HashSet<string>();
        private readonly System.Windows.Threading.Dispatcher _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        private List<RecordingRecovery> _unfinished = new List<RecordingRecovery>();
        private int _scanId;
        private string _scanFolder;
        private bool _recovering;
        private Icon _recordIcon, _pausedIcon;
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
            HotkeyNotice = ShowBalloon;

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

        public void AttachRecording(RecordingController recording)
        {
            _recording = recording;
            recording.TrayAvailable = delegate { return !_disposed && _notify.Visible && _notify.Icon != null; };
            recording.Changed += Refresh;
            recording.Incomplete += Rescan;
        }

        public void AttachHotkeys(HotkeyManager hotkeys, Action retry)
        {
            _hotkeys = hotkeys;
            _retryHotkeys = retry;
        }

        private static string Feature(string field)
        {
            switch (field)
            {
                case "hotkey": return UiText.T("groupSelectionTranslation");
                case "screenshotHotkey": return UiText.T("groupScreenshot");
                case "recordingHotkey": return UiText.Rec("record");
                case "pinHotkey": return UiText.T("pinImage");
                default: return UiText.T("clickThrough");
            }
        }

        private static string Issue(HotkeyBinding key)
        {
            string reason = key.Status == "occupied" ? UiText.T("hotkeyOccupied")
                : key.Status == "duplicate" ? UiText.T("hotkeyDuplicate").Replace("{0}", Feature(key.ConflictWith))
                : key.Status == "invalid" ? UiText.T("hotkeyFormat")
                : UiText.T("hotkeyFailed") + (key.ErrorCode == 0 ? "" : " (" + key.ErrorCode + ")");
            return Feature(key.Field) + "  " + key.Configured + " · " + reason +
                (key.IsRegistered ? "  (" + UiText.T("hotkeyOn") + " " + key.CurrentSpec + ")" : "");
        }

        // A repeated ready/config handshake and unrelated settings edits must
        // not retrigger the same balloon. A tray retry requests explicit feedback.
        public void ReportHotkeys(bool fromTray, bool quiet)
        {
            var issues = _hotkeys.Entries.Where(k => k.HasIssue).ToArray();
            var current = new HashSet<string>(issues.Select(k => k.Field + "/" + k.Status + "/" + k.Configured + "/" + k.ConflictWith));
            bool added = current.Except(_reportedIssues).Any();
            _reportedIssues = current;
            if (quiet || (!added && !fromTray)) return;
            if (issues.Length == 0)
            {
                HotkeyNotice(UiText.T("appTitle"), UiText.T("hotkeyOn"));
                return;
            }
            string title = UiText.T("appTitle") + " · " + UiText.T("hotkeyIssues") + " (" + issues.Length + ")";
            string body = string.Join("\n", issues.Select(Issue));
            if (body.Length > 190) body = string.Join(" · ", issues.Select(k => Feature(k.Field) + " " + k.Configured));
            HotkeyNotice(title, body + "\n" + UiText.T("hotkeyEdit"));
        }

        private void AddHotkeyIssues(ContextMenuStrip menu)
        {
            if (_hotkeys == null) return;
            var issues = _hotkeys.Entries.Where(k => k.HasIssue).ToArray();
            if (issues.Length == 0) return;
            var header = new ToolStripMenuItem("⚠ " + UiText.T("hotkeyIssues") + " (" + issues.Length + ")") { Enabled = false };
            menu.Items.Add(header);
            foreach (var issue in issues)
                menu.Items.Add(new ToolStripMenuItem(Issue(issue).Replace("&", "&&")) { Enabled = false });
            menu.Items.Add(UiText.T("hotkeyRetry"), null, delegate { _retryHotkeys(); });
            menu.Items.Add(new ToolStripSeparator());
        }

        private string Active(string field)
        {
            if (_hotkeys == null) return "";
            var entry = _hotkeys.Entries.FirstOrDefault(k => k.Field == field);
            return entry == null ? "" : entry.CurrentSpec;
        }

        public void CheckRecordings(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) folder = RecordingOptions.DefaultFolder();
            if (folder != _scanFolder) Rescan(folder);
        }

        private void Rescan(string folder) { Scan(folder, true); }

        private void Scan(string folder, bool notify)
        {
            int id = ++_scanId;
            _scanFolder = folder;
            _unfinished.Clear();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var files = RecordingRecovery.Find(folder);
                    _dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_disposed || _scanId != id) return;
                        _unfinished = files;
                        if (notify && files.Count > 0) ShowBalloon(UiText.Rec("unfinished"), UiText.Rec("recoveryHint"));
                    }));
                }
                catch (Exception ex) { Log.Warn("recording recovery scan: " + ex.GetType().Name); }
            });
        }

        private void AddRecoveryItems(ContextMenuStrip menu)
        {
            if (_unfinished.Count == 0) return;
            var root = new ToolStripMenuItem(UiText.Rec("unfinished")) { Enabled = !_recovering };
            foreach (var file in _unfinished)
            {
                var item = new ToolStripMenuItem(file.Modified.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") +
                    "   " + Path.GetExtension(file.Path).Substring(1).ToUpperInvariant()) { ToolTipText = file.Path };
                item.DropDownItems.Add(UiText.Rec("recover"), null, delegate { Resolve(file, false); });
                item.DropDownItems.Add(UiText.Rec("open"), null, delegate
                {
                    try { using (Process.Start(new ProcessStartInfo(Path.GetDirectoryName(file.Path)) { UseShellExecute = true })) { } }
                    catch { ShowBalloon(UiText.Rec("unfinished"), UiText.Rec("openError")); }
                });
                item.DropDownItems.Add(UiText.Rec("cleanup"), null, delegate { Resolve(file, true); });
                root.DropDownItems.Add(item);
            }
            menu.Items.Add(root);
        }

        private void Resolve(RecordingRecovery file, bool delete)
        {
            if (_recovering) return;
            if (delete && MessageBox.Show(UiText.Rec("confirmCleanup") + "\n\n" + file.Path, UiText.Rec("unfinished"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            int id = _scanId;
            _recovering = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string path = null, error = null;
                bool kept = false;
                try
                {
                    if (delete) file.Delete();
                    else
                    {
                        path = file.Recover();
                        kept = File.Exists(file.Path);
                        if (path == null) error = "unrecoverable";
                    }
                }
                catch (Exception ex) { error = "failed"; Log.Warn("recording recovery: " + ex.GetType().Name); }
                _dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_disposed) return;
                    _recovering = false;
                    if (id == _scanId) Scan(_scanFolder, false);
                    if (error != null) ShowBalloon(UiText.Rec("unfinished"), UiText.Rec(error));
                    else if (path != null) ShowBalloon(UiText.Rec("saved"), path + (kept ? "\n" + UiText.Rec("kept") : ""));
                }));
            });
        }

        private Icon MarkedIcon(Color color)
        {
            using (var image = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(image))
            using (var fill = new SolidBrush(color))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.DrawIcon(_icon, new Rectangle(0, 0, 30, 30));
                g.FillEllipse(Brushes.White, 13, 13, 19, 19);
                g.FillEllipse(fill, 15, 15, 15, 15);
                IntPtr h = image.GetHicon();
                try { using (var icon = Icon.FromHandle(h)) return (Icon)icon.Clone(); }
                finally { Native.DestroyIcon(h); }
            }
        }

        private void AddRecordingItems(ContextMenuStrip menu)
        {
            menu.Items.Add(new ToolStripMenuItem(_recording.Status) { Enabled = false });
            var state = _recording.State;
            if (state == RecordingState.Saving || state == RecordingState.Finished) return;
            menu.Items.Add(new ToolStripSeparator());
            if (state == RecordingState.Running || state == RecordingState.Paused)
            {
                var toggle = new ToolStripMenuItem(UiText.Rec(_recording.Paused ? "resume" : "pause"));
                toggle.Click += delegate { _recording.TogglePause(); };
                menu.Items.Add(toggle);
            }
            var stop = new ToolStripMenuItem(UiText.Rec(_recording.Started ? "stop" : "cancel").Replace("&", "&&"));
            stop.Click += delegate { _recording.Stop(); };
            menu.Items.Add(stop);
            _recording.MenuOpening(Cursor.Position, menu.GetPreferredSize(Size.Empty));
        }

        /// <summary>
        /// Native WinForms tray menu. Entries are rebuilt on each Opening so
        /// pause state and the feature switch are always current.
        /// </summary>
        private ContextMenuStrip BuildNativeMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei UI", 9F);
            menu.Closed += delegate { if (_recording != null && _recording.Active) _recording.MenuClosed(); };
            menu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                try
                {
                    menu.Items.Clear();
                    menu.RightToLeft = UiText.Direction == System.Windows.FlowDirection.RightToLeft ? RightToLeft.Yes : RightToLeft.No;
                    if (_recording != null && _recording.Active)
                    {
                        AddRecordingItems(menu);
                        e.Cancel = false;
                        return;
                    }
                    HelperConfig cfg = _getConfig();
                    bool paused = _isPaused();
                    string status = !cfg.Enabled ? UiText.Status("heroOff") : (paused ? UiText.Status("paused") : UiText.Status("running"));
                    // The title is plain text. WinForms treats a single & as a mnemonic.
                    ToolStripMenuItem header = new ToolStripMenuItem(status.Replace("&", "&&"));
                    header.Enabled = false;
                    menu.Items.Add(header);
                    menu.Items.Add(new ToolStripSeparator());
                    AddHotkeyIssues(menu);

                    ToolStripMenuItem shot = new ToolStripMenuItem(cfg.ScreenshotEnabled ? UiText.T("groupScreenshot") : UiText.T("groupScreenshot") + " · " + UiText.T("heroOff"));
                    shot.Enabled = cfg.ScreenshotEnabled;
                    shot.ShortcutKeyDisplayString = Active("screenshotHotkey");
                    shot.Click += delegate
                    {
                        try { if (_startScreenshot != null) _startScreenshot(); } catch (Exception ex) { Log.Exception("tray screenshot", ex); }
                    };
                    menu.Items.Add(shot);
                    AddRecoveryItems(menu);

                    ToolStripMenuItem pinClip = new ToolStripMenuItem(cfg.ScreenshotEnabled ? UiText.T("pinClipboard") : UiText.T("pinClipboard") + " · " + UiText.T("heroOff"));
                    pinClip.Enabled = cfg.ScreenshotEnabled;
                    pinClip.ShortcutKeyDisplayString = Active("pinHotkey");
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

                    // WinForms pre-cancels Opening when the menu starts empty.
                    // The first right-click has populated it, so show it now.
                    e.Cancel = false;
                }
                catch (Exception ex)
                {
                    e.Cancel = true;
                    if (_recording != null && _recording.Active) _recording.MenuClosed();
                    Log.Exception("tray menu opening", ex);
                }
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
                Icon icon = _icon;
                if (_recording != null && _recording.Active)
                {
                    string current = _recording.State == RecordingState.Running ? UiText.Rec("recording") : _recording.Status;
                    text = current + " · " + text;
                    if (_recording.Paused) icon = _pausedIcon ?? (_pausedIcon = MarkedIcon(Color.DarkOrange));
                    else icon = _recordIcon ?? (_recordIcon = MarkedIcon(Color.Crimson));
                }
                else if (paused) text += " · " + UiText.T("paused");
                else if (cfg != null && !cfg.Enabled) text += " · " + UiText.T("heroOff");
                if (_hotkeys != null && _hotkeys.Entries.Any(k => k.HasIssue)) text += " · ⚠ " + UiText.T("hotkeyIssues");
                if (!ReferenceEquals(_notify.Icon, icon)) _notify.Icon = icon;
                _notify.Text = text.Length > 63 ? text.Substring(0, 62) + "…" : text;
            }
            catch (Exception ex) { Log.Exception("tray refresh", ex); }
        }

        private void OnMouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (_disposed) return;
            if (e.Button == MouseButtons.Left)
            {
                if (_recording != null && _recording.Active) return;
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
                TrayMenuWindow m = new TrayMenuWindow(_getPalette(), cfg.Enabled, _isPaused(), Active("hotkey"),
                    delegate { _togglePause(); }, delegate { _openDsh(); },
                    cfg.ScreenshotEnabled, Active("screenshotHotkey"), delegate { if (_startScreenshot != null) _startScreenshot(); });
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
            if (_recording != null) _recording.Changed -= Refresh;
            if (_recording != null) _recording.Incomplete -= Rescan;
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
                if (_recordIcon != null) _recordIcon.Dispose();
                if (_pausedIcon != null) _pausedIcon.Dispose();
            }
            catch { }
        }
    }
}
