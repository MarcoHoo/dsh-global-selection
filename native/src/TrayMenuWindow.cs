// TrayMenuWindow.cs - small themed WPF menu for the tray icon (replaces the WinForms
// ContextMenuStrip so the menu matches the popup styling and PerMonitorV2 DPI).
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DshGlobalSelection
{
    internal sealed class TrayMenuWindow : Window
    {
        private const double ShadowMargin = 16;
        private const double MenuWidth = 240;

        private readonly Palette _palette;
        private readonly Action _togglePause;
        private readonly Action _openDsh;
        private readonly Action _startScreenshot;
        private IntPtr _hwnd;
        private bool _closing;
        private int _shownTicks;

        public IntPtr Hwnd { get { return _hwnd; } }

        public TrayMenuWindow(Palette palette, bool enabled, bool paused, string hotkey, Action togglePause, Action openDsh,
            bool screenshotEnabled, string screenshotHotkey, Action startScreenshot)
        {
            _palette = palette;
            _togglePause = togglePause;
            _openDsh = openDsh;
            _startScreenshot = startScreenshot;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = Ui.Font;

            Border shell = new Border();
            shell.Margin = new Thickness(ShadowMargin);
            shell.MinWidth = MenuWidth;
            shell.FlowDirection = UiText.Direction;
            shell.CornerRadius = new CornerRadius(13);
            shell.BorderThickness = new Thickness(1);
            shell.Padding = new Thickness(6);
            shell.Background = palette.MenuBg;
            shell.BorderBrush = palette.MenuBorder;
            shell.Effect = Ui.Shadow(palette);
            shell.SnapsToDevicePixels = true;

            StackPanel stack = new StackPanel();
            stack.Orientation = Orientation.Vertical;

            // ---- status row ----
            Grid statusRow = new Grid();
            statusRow.Margin = new Thickness(10, 6, 10, 8);
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel statusLeft = new StackPanel();
            statusLeft.Orientation = Orientation.Horizontal;
            statusLeft.VerticalAlignment = VerticalAlignment.Center;
            Border dot = new Border();
            dot.Width = 6; dot.Height = 6; dot.CornerRadius = new CornerRadius(3);
            dot.VerticalAlignment = VerticalAlignment.Center;
            dot.Background = (!enabled || paused) ? palette.MenuMuted : palette.MenuAccent;
            statusLeft.Children.Add(dot);
            string statusText = !enabled ? UiText.Status("heroOff") : (paused ? UiText.Status("paused") : UiText.Status("running"));
            TextBlock statusLabel = Ui.Text(statusText, 12, FontWeights.Medium, palette.MenuMuted);
            statusLabel.Margin = new Thickness(7, 0, 0, 0);
            statusLeft.Children.Add(statusLabel);
            Grid.SetColumn(statusLeft, 0);
            statusRow.Children.Add(statusLeft);

            if (!string.IsNullOrEmpty(hotkey))
            {
                TextBlock hk = Ui.Text(hotkey, 11, FontWeights.Normal, palette.MenuMuted);
                hk.FlowDirection = FlowDirection.LeftToRight;
                hk.Margin = new Thickness(10, 0, 0, 0);
                hk.Opacity = 0.85;
                hk.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(hk, 1);
                statusRow.Children.Add(hk);
            }
            stack.Children.Add(statusRow);

            // ---- separator ----
            Border sep = new Border();
            sep.Height = 1;
            sep.Background = palette.MenuSeparator;
            sep.Margin = new Thickness(6, 2, 6, 4);
            stack.Children.Add(sep);

            // ---- screenshot row ----
            Border shotRow = BuildRow(
                "M2.5 5.4 V2.9 H5.0 M11.0 2.9 H13.5 V5.4 M13.5 10.6 V13.1 H11.0 M5.0 13.1 H2.5 V10.6",
                false, screenshotEnabled ? UiText.T("groupScreenshot") : UiText.T("groupScreenshot") + " · " + UiText.T("heroOff"), false, palette,
                screenshotEnabled ? (Action)delegate { CloseMenuThen(_startScreenshot); } : delegate { Close(); });
            if (!screenshotEnabled) shotRow.Opacity = 0.45;
            if (!string.IsNullOrEmpty(screenshotHotkey)) shotRow.ToolTip = screenshotHotkey;
            stack.Children.Add(shotRow);

            // ---- pause / resume row ----
            bool willPause = !paused;
            Border pauseRow = BuildRow(
                willPause ? "M4.7 3.2 H6.75 V12.8 H4.7 Z M9.25 3.2 H11.3 V12.8 H9.25 Z" : "M5.3 3.3 L12.6 8 L5.3 12.7 Z",
                true, willPause ? UiText.T("pauseSelection") : UiText.T("resumeSelection"), paused, palette, delegate
                {
                    CloseMenuThen(_togglePause);
                });
            stack.Children.Add(pauseRow);

            // ---- open DSH row ----
            Border openRow = BuildRow(
                "M9.1 2.4 H13.6 V6.9 M13.6 2.4 L7.5 8.5 M12.5 9.3 V12.6 C12.5 13.18 12.03 13.65 11.45 13.65 H3.55 C2.97 13.65 2.5 13.18 2.5 12.6 V4.7 C2.5 4.12 2.97 3.65 3.55 3.65 H6.8",
                false, UiText.T("open") + " DeepSeek Harness", false, palette, delegate
                {
                    CloseMenuThen(_openDsh);
                });
            openRow.Margin = new Thickness(0, 2, 0, 0);
            stack.Children.Add(openRow);

            shell.Child = stack;
            Content = shell;

            SourceInitialized += delegate
            {
                try
                {
                    _hwnd = new WindowInteropHelper(this).Handle;
                    long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
                    ex |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                    ex &= ~Native.WS_EX_APPWINDOW;
                    Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
                }
                catch { }
            };
            Deactivated += delegate
            {
                // Real-input finding: when the menu is opened from the Windows notification
                // overflow flyout, that flyout collapses shortly after our menu activates and
                // the resulting Deactivated event used to close the menu before the user could
                // click it. Ignore Deactivated for the first 1.8 s; after that it is a real
                // focus loss (keyboard app switch etc.). Clicking anywhere outside is handled
                // independently by the global mouse hook -> TrayService.CloseMenu(), so the
                // menu still dismisses immediately on an outside click even when inactive.
                if (_closing) return;
                if (unchecked((uint)(Environment.TickCount - _shownTicks)) > 1800) Close();
            };
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    Close();
                }
            };
            Closed += delegate { _closing = true; };
        }

        private Border BuildRow(string iconData, bool iconFilled, string label, bool showCheck, Palette p, Action onClick)
        {
            Border row = new Border();
            row.CornerRadius = new CornerRadius(8);
            row.Height = 36;
            row.Padding = new Thickness(10, 0, 9, 0);
            row.Background = Brushes.Transparent;
            row.Cursor = Cursors.Hand;
            row.SnapsToDevicePixels = true;

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel left = new StackPanel();
            left.Orientation = Orientation.Horizontal;
            left.VerticalAlignment = VerticalAlignment.Center;
            Path ip;
            Viewbox icon = Ui.Icon(iconData, 14, iconFilled, p.MenuAccent, 1.75, out ip);
            left.Children.Add(icon);
            TextBlock t = Ui.Text(label, 13, FontWeights.Normal, p.MenuText);
            t.Margin = new Thickness(9, 0, 0, 0);
            left.Children.Add(t);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);
            if (showCheck)
            {
                Path cp;
                Viewbox check = Ui.Icon(Ui.IconCheck, 14, false, p.MenuAccent, 2.0, out cp);
                Grid.SetColumn(check, 1);
                g.Children.Add(check);
            }
            row.Child = g;

            row.MouseEnter += delegate { row.Background = p.MenuHover; };
            row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
            row.MouseLeftButtonUp += delegate
            {
                if (_closing) return;
                CloseMenuThen(onClick);
            };
            return row;
        }

        private void CloseMenuThen(Action callback)
        {
            if (_closing) return;
            _closing = true;
            try { Close(); } catch { }
            if (callback != null)
            {
                Dispatcher.BeginInvoke(callback, DispatcherPriority.Normal);
            }
        }

        public void ShowAtCursor()
        {
            Native.POINT cur;
            Native.GetCursorPos(out cur);
            _shownTicks = Environment.TickCount;

            Native.RECT work, mon;
            uint dpi;
            Native.TryGetWorkArea(cur, out work, out mon, out dpi);
            double s = dpi / 96.0;
            Left = Math.Max(0, cur.X / s - MenuWidth - 20);
            Top = Math.Max(0, cur.Y / s - 160);

            Show();
            UpdateLayout();
            Reposition(cur);
            try { Activate(); } catch { }
            try
            {
                if (!IsActive && _hwnd != IntPtr.Zero) Native.SetForegroundWindow(_hwnd);
            }
            catch { }
            Reposition(cur);
        }

        private void Reposition(Native.POINT cursor)
        {
            if (_hwnd == IntPtr.Zero) return;
            try
            {
                Native.RECT wr;
                if (!Native.GetWindowRect(_hwnd, out wr)) return;
                int w = wr.Width, h = wr.Height;
                int dpi = Native.DpiForWindowSafe(_hwnd);
                if (dpi < 48) dpi = 96;
                double s = dpi / 96.0;
                Native.RECT work, mon;
                uint mdpi;
                if (!Native.TryGetWorkArea(cursor, out work, out mon, out mdpi))
                {
                    work.Left = 0; work.Top = 0; work.Right = 3840; work.Bottom = 2100;
                }
                int edge = (int)Math.Round(8 * s);
                int x = cursor.X - w + (int)Math.Round(18 * s);
                if (x + w > work.Right - edge) x = work.Right - edge - w;
                if (x < work.Left + edge) x = work.Left + edge;
                int y = cursor.Y - h - (int)Math.Round(8 * s);
                if (y < work.Top + edge) y = cursor.Y + (int)Math.Round(14 * s);
                if (y + h > work.Bottom - edge) y = work.Bottom - edge - h;
                if (y < work.Top + edge) y = work.Top + edge;
                Native.SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0,
                    Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            }
            catch { }
        }
    }
}
