// ToolbarWindow.cs - non-activating topmost host window for ToolbarView.
using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DshGlobalSelection
{
    internal sealed class ToolbarWindow : Window
    {
        private readonly ToolbarView _view;
        private Native.POINT _anchor;
        private bool _anchorSet;
        private bool _placed;
        private bool _flipX;
        private bool _flipY;
        private Palette _palette;
        private IntPtr _hwnd;
        private HwndSource _source;

        public ToolbarView View { get { return _view; } }
        public IntPtr Hwnd { get { return _hwnd; } }
        public bool IsShown { get { return IsVisible; } }
        public Palette Palette { get { return _palette; } }
        public long ExStyle
        {
            get
            {
                try { return _hwnd != IntPtr.Zero ? Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64() : 0; }
                catch { return 0; }
            }
        }

        public ToolbarWindow(Palette palette)
        {
            _palette = palette;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = Ui.Font;

            _view = new ToolbarView(palette);
            Content = _view;

            SourceInitialized += OnSourceInitialized;
            SizeChanged += delegate
            {
                if (_anchorSet && IsVisible) Reposition();
            };
            DpiChanged += delegate
            {
                if (_anchorSet && IsVisible)
                {
                    Dispatcher.BeginInvoke(new Action(Reposition), DispatcherPriority.Loaded);
                }
            };
            Deactivated += delegate { /* never activated by design */ };
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            try
            {
                long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
                ex |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                ex &= ~Native.WS_EX_APPWINDOW;
                Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
                _source = HwndSource.FromHwnd(_hwnd);
                if (_source != null) _source.AddHook(WndProc);
            }
            catch (Exception ex) { Log.Exception("toolbar exstyle", ex); }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            try
            {
                if (msg == Native.WM_MOUSEACTIVATE)
                {
                    handled = true;
                    return new IntPtr(Native.MA_NOACTIVATE);
                }
            }
            catch { }
            return IntPtr.Zero;
        }

        public void ApplyPalette(Palette p)
        {
            _palette = p;
            _view.ApplyPalette(p);
            if (IsVisible)
            {
                Dispatcher.BeginInvoke(new Action(Reposition), DispatcherPriority.Loaded);
            }
        }

        /// <summary>Show the pill anchored to a physical mouse-up point.</summary>
        public void ShowAt(Native.POINT anchorPx)
        {
            _anchor = anchorPx;
            _anchorSet = true;
            _placed = false;
            _view.SetFeedback(ToolbarFeedback.None);

            Native.RECT work, mon;
            uint dpi = 144;
            Native.TryGetWorkArea(anchorPx, out work, out mon, out dpi);
            double s = dpi / 96.0;
            // Approximate starting position; Reposition() below sets the exact physical rect.
            try
            {
                Left = anchorPx.X / s + 12 - ToolbarView.ShadowMargin;
                Top = anchorPx.Y / s + 16 - ToolbarView.ShadowMargin;
            }
            catch { }

            if (!IsVisible) Show();
            UpdateLayout();
            Reposition();
            Reposition();
        }

        public void HideToolbar()
        {
            if (IsVisible) Hide();
        }

        /// <summary>Recompute the physical pill rectangle from the current window size.</summary>
        public void Reposition()
        {
            if (_hwnd == IntPtr.Zero || !_anchorSet) return;
            try
            {
                Native.RECT wr;
                if (!Native.GetWindowRect(_hwnd, out wr)) return;
                int w = wr.Width, h = wr.Height;
                if (w <= 0 || h <= 0) return;

                int dpi = Native.DpiForWindowSafe(_hwnd);
                if (dpi < 48) dpi = 96;
                double s = dpi / 96.0;

                Native.RECT work, mon;
                uint mdpi;
                if (!Native.TryGetWorkArea(_anchor, out work, out mon, out mdpi))
                {
                    work.Left = 0; work.Top = 0; work.Right = 3840; work.Bottom = 2100;
                }
                int shadow = (int)Math.Round(ToolbarView.ShadowMargin * s);
                int pillW = w - 2 * shadow;
                int pillH = h - 2 * shadow;
                if (pillW <= 0 || pillH <= 0) return;
                int gapX = (int)Math.Round(12 * s);
                int gapY = (int)Math.Round(16 * s);
                int edge = (int)Math.Round(6 * s);

                if (!_placed)
                {
                    // Decide the flip direction from the design-size pill (158 x 42 DIP), not from
                    // the measured window: SizeChanged can fire before the final WPF layout pass.
                    int designW = (int)Math.Round(158 * s);
                    int designH = (int)Math.Round(42 * s);
                    _flipX = _anchor.X + gapX + designW > work.Right - edge;
                    _flipY = _anchor.Y + gapY + designH > work.Bottom - edge;
                    _placed = true;
                }

                int pillLeft = _flipX ? _anchor.X - pillW - gapX : _anchor.X + gapX;
                int pillTop = _flipY ? _anchor.Y - pillH - (int)Math.Round(14 * s) : _anchor.Y + gapY;

                if (pillLeft < work.Left + edge) pillLeft = work.Left + edge;
                if (pillLeft + pillW > work.Right - edge) pillLeft = work.Right - edge - pillW;
                if (pillTop < work.Top + edge) pillTop = work.Top + edge;
                if (pillTop + pillH > work.Bottom - edge) pillTop = work.Bottom - edge - pillH;

                int x = pillLeft - shadow;
                int y = pillTop - shadow;
                Native.SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0,
                    Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            }
            catch (Exception ex) { Log.Exception("toolbar reposition", ex); }
        }

        public Native.RECT PillRectPhysical()
        {
            Native.RECT r = Native.GetWindowRectSafe(_hwnd);
            if (_hwnd == IntPtr.Zero) return r;
            double s = Native.DpiForWindowSafe(_hwnd) / 96.0;
            int shadow = (int)Math.Round(ToolbarView.ShadowMargin * s);
            r.Left += shadow; r.Top += shadow; r.Right -= shadow; r.Bottom -= shadow;
            return r;
        }
    }
}
