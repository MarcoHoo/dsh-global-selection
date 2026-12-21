// Separate lightweight windows for the countdown, controls and final status.
// No live window, not even a transparent shadow, may overlap the capture area.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using RectPx = System.Drawing.Rectangle;
using SizePx = System.Drawing.Size;

namespace DshGlobalSelection
{
    internal sealed class RecordingHud : IDisposable
    {
        private const string PauseIcon = "M4 3 H7 V13 H4 Z M9 3 H12 V13 H9 Z";
        private const string PlayIcon = "M4 2 L14 8 L4 14 Z";
        private static readonly Brush Blue = new SolidColorBrush(Color.FromRgb(32, 128, 240));
        private static readonly Brush CountdownBlack = new SolidColorBrush(Color.FromArgb(204, 0, 0, 0));
        private readonly RectPx _area, _screen;
        private readonly double _scale;
        private readonly List<Window> _windows = new List<Window>();
        private readonly DispatcherTimer _dismiss = new DispatcherTimer();
        private TextBlock _clock;
        private bool _closing;
        private const int BarHeight = 50;
        private string _barLanguage;
        public RectPx BarBounds { get; private set; }

        public RecordingHud(RectPx area, RectPx screen, uint dpi)
        {
            _area = area;
            _screen = screen;
            _scale = dpi / 96.0;
            UpdateBarBounds();
            _dismiss.Tick += delegate { Clear(); };
        }

        private int Px(double dip) { return (int)Math.Ceiling(dip * _scale); }
        private SizePx Size(double w, double h) { return new SizePx(Px(w), Px(h)); }

        public static string Time(long ticks)
        {
            var time = TimeSpan.FromTicks(ticks);
            return (time.TotalHours >= 1 ? ((int)time.TotalHours).ToString("00") + ":" : "")
                + time.Minutes.ToString("00") + ":" + time.Seconds.ToString("00");
        }

        private static StackPanel Row()
        {
            return new StackPanel { Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        private static TextBlock Label(string label, double size, Brush color = null)
        {
            var text = Ui.Text(label, size, FontWeights.Medium, color ?? Theme.Light.TextPrimary);
            text.TextWrapping = TextWrapping.Wrap;
            text.TextAlignment = TextAlignment.Center;
            text.HorizontalAlignment = HorizontalAlignment.Center;
            return text;
        }

        private static DshButton Button(string key, string icon, bool filled, bool primary, Action action, Palette palette = null)
        {
            var button = new DshButton(palette ?? Theme.Light, primary ? ButtonVariant.Primary : ButtonVariant.Ghost,
                UiText.Rec(key), icon, filled, 16, 30, 5, new Thickness(8, 0, 8, 0), IconTone.MatchText, false);
            button.Margin = new Thickness(3, 0, 0, 0);
            button.Click += delegate { action(); };
            return button;
        }

        private static Border Card(UIElement content, bool dark = false)
        {
            return new Border { Background = dark ? Theme.Dark.CardBg : new SolidColorBrush(Color.FromRgb(246, 248, 251)),
                BorderBrush = dark ? Theme.Dark.CardBorder : Blue, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Effect = RecordingModeSwitch.Shadow(), Margin = new Thickness(5), Child = content };
        }

        private RectPx Center(SizePx size)
        {
            int w = Math.Min(size.Width, _screen.Width), h = Math.Min(size.Height, _screen.Height);
            return new RectPx(
                Math.Max(_screen.Left, Math.Min(_screen.Right - w, _area.Left + (_area.Width - w) / 2)),
                Math.Max(_screen.Top, Math.Min(_screen.Bottom - h, _area.Top + (_area.Height - h) / 2)), w, h);
        }

        // Position at zero opacity first. WPF can change an HWND's size on a DPI
        // transition, so require its actual physical bounds to be safe before showing.
        private bool Place(UIElement content, RectPx bounds, bool live, bool clickThrough, Action cancel)
        {
            if (bounds.IsEmpty || (live && ((!clickThrough && !_screen.Contains(bounds)) || _area.IntersectsWith(bounds)))) return false;
            var window = new Window {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = cancel != null,
                Topmost = true, UseLayoutRounding = true, SnapsToDevicePixels = true,
                Width = bounds.Width / _scale, Height = bounds.Height / _scale,
                Content = content, Opacity = 0, Title = UiText.Rec("record")
            };
            _windows.Add(window);
            window.SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(window).Handle;
                long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
                ex = (ex | Native.WS_EX_TOOLWINDOW) & ~Native.WS_EX_APPWINDOW;
                if (cancel == null) ex |= Native.WS_EX_NOACTIVATE;
                if (clickThrough) ex |= Native.WS_EX_TRANSPARENT;
                Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, new IntPtr(ex));
            };
            if (cancel != null)
            {
                window.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (e.Key == Key.Escape) { e.Handled = true; cancel(); }
                };
                window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
                {
                    if (!_closing) { e.Cancel = true; cancel(); }
                };
            }
            window.Show();
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            bool placed = Native.SetWindowPos(hwnd, new IntPtr(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height, Native.SWP_NOACTIVATE);
            RectPx actual = RecordingArea.RectangleOf(Native.GetWindowRectSafe(hwnd));
            if (!placed || (live && (actual != bounds || actual.IntersectsWith(_area))))
            {
                CloseWindow(window);
                _windows.Remove(window);
                return false;
            }
            window.Opacity = 1;
            if (cancel != null) window.Activate();
            return true;
        }

        public bool Countdown(string hint, Action cancel)
        {
            Clear();
            // A click-through, hollow frame stays within the chosen pixels even
            // for full-screen selections. The desktop on both sides is untouched.
            var frame = new Border { BorderBrush = Blue, BorderThickness = new Thickness(Px(1) / _scale) };
            if (!Place(frame, _area, false, true, null)) return false;

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _clock = Label("3", 34, Brushes.White);
            stack.Children.Add(_clock);
            stack.Children.Add(Label(hint, 13, Brushes.White));
            var button = Button("cancelCount", Ui.IconClose, false, false, cancel, Theme.Dark);
            button.SetVariant(ButtonVariant.Toolbar);
            button.Height = 26;
            button.HorizontalAlignment = HorizontalAlignment.Center;
            button.Margin = new Thickness(0, 4, 0, 0);
            stack.Children.Add(button);

            // Fit the actual shortcut/tray text, including the extra full-screen line.
            var card = new Border {
                Background = CountdownBlack, CornerRadius = new CornerRadius(8), Child = stack,
                MinWidth = 200, Padding = new Thickness(16, 6, 16, 8)
            };
            card.Measure(new Size(Math.Min(300, _screen.Width / _scale), double.PositiveInfinity));
            var size = Size(card.DesiredSize.Width, card.DesiredSize.Height);
            var bounds = Center(size);
            if (_area.Width < size.Width + 2 * Px(4) || _area.Height < size.Height + 2 * Px(4))
            {
                var outside = RecordingArea.Controls(_area, _screen, size, Px(6));
                if (!outside.IsEmpty) bounds = outside;
            }
            if (Place(card, bounds, false, false, cancel)) return true;
            Clear();
            return false;
        }

        public void UpdateClock(string time)
        {
            if (_clock != null && _clock.Text != time) _clock.Text = time;
        }

        private static Border ControlBar(bool paused, long elapsed, Action toggle, Action stop, out TextBlock clock)
        {
            var row = Row();
            row.Children.Add(new System.Windows.Shapes.Ellipse { Width = 9, Height = 9,
                Fill = paused ? Brushes.DarkOrange : Brushes.Crimson, Margin = new Thickness(4, 0, 0, 0) });
            clock = Label(Time(elapsed), 15);
            clock.FontFamily = Ui.MonoFont;
            clock.Width = 80;
            row.Children.Add(clock);
            row.Children.Add(new Border { Width = 1, Height = 19, Background = Theme.Light.ToolbarDivider });
            // Hidden reserves the wider label without moving Stop on pause/resume.
            var toggleCell = new Grid();
            var pause = Button("pause", PauseIcon, true, false, toggle);
            var resume = Button("resume", PlayIcon, true, false, toggle);
            (paused ? pause : resume).Visibility = Visibility.Hidden;
            toggleCell.Children.Add(pause);
            toggleCell.Children.Add(resume);
            row.Children.Add(toggleCell);
            var finish = Button("stop", Ui.IconStop, true, true, stop);
            finish.SetTone(ButtonTone.Error);
            row.Children.Add(finish);
            return Card(row);
        }

        private void UpdateBarBounds()
        {
            // Preflight needs the final window size before choosing a stop method.
            TextBlock clock;
            var bar = ControlBar(false, 0, delegate { }, delegate { }, out clock);
            bar.Measure(new Size(double.PositiveInfinity, BarHeight));
            const double sidePadding = 8;
            var size = Size(Math.Ceiling(bar.DesiredSize.Width) + 2 * sidePadding, BarHeight);
            BarBounds = RecordingArea.Controls(_area, _screen, size, Px(4));
            _barLanguage = UiText.Language;
        }

        public bool Controls(bool paused, long elapsed, Action toggle, Action stop)
        {
            Clear();
            if (_barLanguage != UiText.Language) UpdateBarBounds();
            if (BarBounds.IsEmpty) return false;
            var bar = ControlBar(paused, elapsed, toggle, stop, out _clock);
            if (!Place(bar, BarBounds, true, false, null)) return false;
            int n = Px(1);
            foreach (RectPx side in new[] {
                new RectPx(_area.Left, _area.Top - n, _area.Width, n),
                new RectPx(_area.Left, _area.Bottom, _area.Width, n),
                new RectPx(_area.Left - n, _area.Top, n, _area.Height),
                new RectPx(_area.Right, _area.Top, n, _area.Height) })
                Place(new Border { Background = paused ? Brushes.DarkOrange : Blue }, side, true, true, null);
            return true;
        }

        public void DeviceLost(string message, Action retry, Action mute, Action stop)
        {
            Clear();
            var stack = new StackPanel { Margin = new Thickness(14), VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(Label(message, 14));
            var row = Row();
            row.Margin = new Thickness(0, 12, 0, 0);
            row.Children.Add(Button("retry", Ui.IconRetry, false, false, retry));
            row.Children.Add(Button("muteResume", PlayIcon, true, false, mute));
            row.Children.Add(Button("stop", Ui.IconStop, true, true, stop));
            stack.Children.Add(row);
            Place(Card(stack), Center(Size(450, 150)), false, false, null);
        }

        public void Saving()
        {
            Clear();
            Place(Card(Label(UiText.Rec("saving"), 15, Theme.Dark.TextPrimary), true),
                Center(Size(190, 58)), false, false, null);
        }

        public void Result(RecordingResult result)
        {
            Clear();
            bool saved = !string.IsNullOrEmpty(result.Path);
            string path = result.Path ?? result.IncompletePath;
            var stack = new StackPanel { Margin = new Thickness(14), VerticalAlignment = VerticalAlignment.Center };
            var title = Label(saved ? UiText.Rec("saved") + "  ·  " + Time(result.Duration) : UiText.Rec("failed"), 15);
            title.Foreground = saved ? Theme.Dark.TextPrimary : Theme.Dark.DangerText;
            stack.Children.Add(title);
            if (result.Error != null && (saved || result.Error != "failed"))
                stack.Children.Add(Label(UiText.Rec(result.Error), 13, Theme.Dark.DangerText));
            if (!string.IsNullOrEmpty(path))
            {
                var detail = Label(saved ? Path.GetFileName(path) : UiText.Rec("partial") + "  " + path, 13, Theme.Dark.SourceText);
                detail.ToolTip = path;
                detail.Margin = new Thickness(0, 6, 0, 10);
                detail.MaxHeight = 62;
                detail.TextTrimming = TextTrimming.CharacterEllipsis;
                stack.Children.Add(detail);
            }
            var row = Row();
            if (saved) row.Children.Add(Button("play", PlayIcon, true, true, delegate { Open(path, title); }, Theme.Dark));
            if (!string.IsNullOrEmpty(path)) row.Children.Add(Button("open", "M1 4 H6 L8 6 H15 V13 H1 Z", false, false,
                delegate { Open(Path.GetDirectoryName(path), title); }, Theme.Dark));
            row.Children.Add(Button("close", Ui.IconClose, false, false, Clear, Theme.Dark));
            // The shared button margin is a gap between actions only.
            ((FrameworkElement)row.Children[0]).Margin = new Thickness(0);
            stack.Children.Add(new Viewbox { Child = row, StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Center });
            var bounds = Center(Size(400, result.Error == null && saved ? 142 : 216));
            Native.RECT work, monitor;
            uint dpi;
            if (Native.TryGetWorkArea(new Native.POINT(_area.Left, _area.Top), out work, out monitor, out dpi))
            {
                bounds.X = Math.Max(work.Left, work.Right - bounds.Width - Px(12));
                bounds.Y = Math.Max(work.Top, work.Bottom - bounds.Height - Px(12));
            }
            if (!Place(Card(stack, true), bounds, false, false, null)) throw new InvalidOperationException("Recording notification");
            if (saved && result.Error == null)
            {
                _dismiss.Interval = TimeSpan.FromSeconds(12);
                _dismiss.Start();
            }
        }

        private void Open(string target, TextBlock label)
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })) { }
                Clear();
            }
            catch (Exception ex) { Log.Exception("open recording", ex); label.Text = UiText.Rec("openError"); _dismiss.Stop(); }
        }

        private void CloseWindow(Window w)
        {
            _closing = true;
            try { w.Close(); } catch (Exception ex) { Log.Exception("close recording window", ex); }
            finally { _closing = false; }
        }

        public void Clear()
        {
            _dismiss.Stop();
            foreach (Window w in _windows) CloseWindow(w);
            _windows.Clear();
            _clock = null;
        }

        public void Dispose() { Clear(); }
    }
}
