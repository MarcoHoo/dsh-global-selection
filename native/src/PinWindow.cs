// PinWindow.cs - M3 pin window: borderless topmost bitmap window with drag,
// wheel zoom, rotate/flip, opacity, click-through and a right-click menu.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace DshGlobalSelection
{
    internal sealed class PinWindow : Window
    {
        private readonly PinManager _owner;
        private readonly Grid _root;
        private readonly Image _image;
        private readonly TextBlock _scaleText;
        private int _shownPercent;
        private readonly Border _border;
        private readonly SolidColorBrush _borderBrush;
        private BitmapSource _logical;
        private IntPtr _hwnd;
        private int _leftPx, _topPx, _widthPx, _heightPx;
        private double _scale = 1.0;
        private bool _zooming;
        private double _zoomTarget, _anchorFractionX, _anchorFractionY;
        private int _anchorX, _anchorY;
        private long _zoomLastTick, _zoomEndTick;
        private TimeSpan _lastRenderTime;
        private Native.RECT _zoomViewport;
        private double _pinOpacity = 1.0;
        private int _rotationDeg;
        private bool _flipH, _flipV;
        private bool _clickThrough;
        private bool _dragging;
        private int _dragStartCursorX, _dragStartCursorY;
        private int _dragStartLeftPx, _dragStartTopPx;
        private double _dpiScale = 1.0;
        private MenuItem _clickThroughItem;
        private DropShadowEffect _shadow;
        private bool _flashStarted;
        private bool _selected;

        private const double ScaleStep = 1.1;
        private const int ZoomDurationMs = 100;
        private const double ShadowPadDip = 16.0;
        // One global factor keeps every glow state (inactive, selected, rainbow flash) in proportion.
        private const double ShadowOpacityScale = 0.45;
        private const double GlowOpacity = 0.55 * ShadowOpacityScale;
        private const double SelectedGlowOpacity = 0.9 * ShadowOpacityScale;
        private const double FlashPeakOpacity = 1.0 * ShadowOpacityScale;
        private const double GlowBlurRadius = 12.0;
        private static readonly Color GlowColor = Colors.White;
        private static readonly Color BorderGlowColor = Color.FromArgb((byte)Math.Round(120 * ShadowOpacityScale), 255, 255, 255);
        private static readonly Color SelectedGlowColor = Color.FromRgb(0x2B, 0x8C, 0xFF);
        private static readonly Color SelectedBorderColor = Color.FromArgb((byte)Math.Round(235 * ShadowOpacityScale), 0x2B, 0x8C, 0xFF);
        private const double OpacityStep = 0.05;
        private const int MinVisiblePx = 24;
        public const double MinScale = 0.1;
        public const double MaxScale = 4.0;
        public const double MinOpacity = 0.1;
        public const double MaxOpacity = 1.0;

        public int Id { get; private set; }
        public string PinSource { get; private set; }
        public string HistoryFilePath { get; set; }
        public int LeftPx { get { return _leftPx; } }
        public int TopPx { get { return _topPx; } }
        public int WidthPx { get { return _widthPx; } }
        public int HeightPx { get { return _heightPx; } }
        public double ScaleFactor { get { return _scale; } }
        public double PinOpacity { get { return _pinOpacity; } }
        public int RotationDeg { get { return _rotationDeg; } }
        public bool FlipH { get { return _flipH; } }
        public bool FlipV { get { return _flipV; } }
        public bool ClickThrough { get { return _clickThrough; } }
        public bool Selected { get { return _selected; } }
        public BitmapSource LogicalImage { get { return _logical; } }
        public int LogicalWidth { get { return _logical != null ? _logical.PixelWidth : 0; } }
        public int LogicalHeight { get { return _logical != null ? _logical.PixelHeight : 0; } }
        public int ShadowPadPx { get { return (int)Math.Round(ShadowPadDip * _dpiScale); } }

        public PinWindow(PinManager owner, int id, BitmapSource image, int leftPx, int topPx, double scale, string source)
        {
            if (owner == null || image == null) throw new ArgumentNullException("image");
            _owner = owner;
            Id = id;
            PinSource = source ?? "";
            _logical = image;
            _scale = Clamp(scale <= 0 ? 1.0 : scale, MinScale, MaxScale);
            _widthPx = Math.Max(1, (int)Math.Round(image.PixelWidth * _scale));
            _heightPx = Math.Max(1, (int)Math.Round(image.PixelHeight * _scale));
            _leftPx = leftPx; _topPx = topPx;

            Title = "DSH " + UiText.T("pinImage") + " " + id;
            WindowStyle = WindowStyle.None;
            // A layered window (AllowsTransparency) is required for WS_EX_TRANSPARENT
            // click-through on Windows; Window.Opacity then handles pin translucency.
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = true;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Cursor = Cursors.SizeAll;

            _image = new Image();
            _image.Source = _logical;
            _image.Stretch = Stretch.Fill;
            _image.HorizontalAlignment = HorizontalAlignment.Stretch;
            _image.VerticalAlignment = VerticalAlignment.Stretch;
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
            // Snipaste-style light glow plus a thin border makes a pin visibly distinct
            // from the desktop even when its content exactly matches what is behind it.
            _image.Margin = new Thickness(ShadowPadDip);
            _shadow = new DropShadowEffect();
            _shadow.Color = GlowColor;
            _shadow.BlurRadius = GlowBlurRadius;
            _shadow.ShadowDepth = 0;
            _shadow.Direction = 270;
            _shadow.Opacity = GlowOpacity;
            _image.Effect = _shadow;

            _root = new Grid();
            _root.Background = Brushes.Transparent;
            _root.Children.Add(_image);
            _border = new Border();
            _border.Margin = new Thickness(ShadowPadDip);
            _border.BorderThickness = new Thickness(1);
            _borderBrush = new SolidColorBrush(BorderGlowColor);
            _border.BorderBrush = _borderBrush;
            _border.IsHitTestVisible = false;
            _root.Children.Add(_border);

            // A separate overlay stays legible at any zoom and never changes the
            // bitmap used for copy, PNG export or history. Shrink only for tiny pins.
            _scaleText = new TextBlock {
                FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                FlowDirection = UiText.Direction
            };
            var badge = new Border {
                Background = new SolidColorBrush(Color.FromArgb(196, 23, 27, 34)),
                CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2, 6, 2),
                Child = _scaleText
            };
            _root.Children.Add(new Viewbox {
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(ShadowPadDip + 5), StretchDirection = StretchDirection.DownOnly,
                IsHitTestVisible = false, Child = badge
            });
            UpdateScaleText();
            Content = _root;

            _root.MouseLeftButtonDown += OnMouseLeftButtonDown;
            _root.MouseMove += OnMouseMove;
            _root.MouseLeftButtonUp += OnMouseLeftButtonUp;
            _root.MouseWheel += OnMouseWheel;
            _root.MouseDown += OnMouseDown;
            LostMouseCapture += delegate { _dragging = false; };
            Loaded += OnPinLoaded;
            SourceInitialized += OnPinSourceInitialized;
            PreviewKeyDown += OnPinPreviewKeyDown;
            IsVisibleChanged += delegate { if (!IsVisible) FinishZoom(); };
            Closed += delegate { _hwnd = IntPtr.Zero; FinishZoom(); _owner.OnPinClosed(this); };

            BuildContextMenu();
            _dpiScale = DpiScaleForPoint(_leftPx + _widthPx / 2, _topPx + _heightPx / 2);
            SetPhysicalBounds(_leftPx, _topPx, _widthPx, _heightPx);
        }

        private static double Clamp(double v, double min, double max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        private static double DpiScaleForPoint(int x, int y)
        {
            try
            {
                Native.RECT work, mon;
                uint dpi;
                if (Native.TryGetWorkArea(new Native.POINT(x, y), out work, out mon, out dpi) && dpi >= 48) return dpi / 96.0;
            }
            catch { }
            return 1.0;
        }

        private void OnPinSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            ApplyExtendedStyles();
        }

        private void OnPinLoaded(object sender, RoutedEventArgs e)
        {
            if (_hwnd == IntPtr.Zero) _hwnd = new WindowInteropHelper(this).Handle;
            ApplyExtendedStyles();
            SetPhysicalBounds(_leftPx, _topPx, _widthPx, _heightPx);
            BeginPinFlash();
        }

        /// <summary>
        /// Snipaste-like confirmation: for 1.5 seconds the glow and border sweep through
        /// the whole hue wheel, then settle to the steady white halo.
        /// </summary>
        private void BeginPinFlash()
        {
            if (_flashStarted || _shadow == null) return;
            _flashStarted = true;
            try
            {
                Duration d = new Duration(TimeSpan.FromMilliseconds(1500));
                CubicEase ease = new CubicEase();
                ease.EasingMode = EasingMode.EaseOut;
                Color glowEnd = _selected ? SelectedGlowColor : GlowColor;
                Color borderEnd = _selected ? SelectedBorderColor : BorderGlowColor;
                double opacityEnd = _selected ? SelectedGlowOpacity : GlowOpacity;
                _shadow.BeginAnimation(DropShadowEffect.ColorProperty, BuildRainbow(d, glowEnd));
                _borderBrush.BeginAnimation(SolidColorBrush.ColorProperty, BuildRainbow(d, borderEnd));
                DoubleAnimation op = new DoubleAnimation(FlashPeakOpacity, opacityEnd, d);
                op.EasingFunction = ease;
                op.FillBehavior = FillBehavior.Stop;
                _shadow.BeginAnimation(DropShadowEffect.OpacityProperty, op);
                DoubleAnimation blur = new DoubleAnimation(22.0, GlowBlurRadius, d);
                blur.EasingFunction = ease;
                blur.FillBehavior = FillBehavior.HoldEnd;
                _shadow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, blur);
            }
            catch { }
        }

        /// <summary>Selected pins glow blue; inactive pins have a subtle gray-white halo.</summary>
        public void RestoreOpacity(double value)
        {
            _pinOpacity = Clamp(value, MinOpacity, MaxOpacity);
            Opacity = _pinOpacity;
        }

        public void SetSelected(bool selected)
        {
            if (_selected == selected) return;
            _selected = selected;
            try
            {
                _shadow.BeginAnimation(DropShadowEffect.ColorProperty, null);
                _shadow.BeginAnimation(DropShadowEffect.OpacityProperty, null);
                _shadow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, null);
                _borderBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
            }
            catch { }
            _shadow.Color = selected ? SelectedGlowColor : GlowColor;
            _shadow.Opacity = selected ? SelectedGlowOpacity : GlowOpacity;
            _shadow.BlurRadius = GlowBlurRadius;
            _borderBrush.Color = selected ? SelectedBorderColor : BorderGlowColor;
        }

        private static ColorAnimationUsingKeyFrames BuildRainbow(Duration total, Color endColor)
        {
            ColorAnimationUsingKeyFrames a = new ColorAnimationUsingKeyFrames();
            a.Duration = total;
            a.FillBehavior = FillBehavior.HoldEnd;
            const int steps = 18;
            double sweepMs = total.TimeSpan.TotalMilliseconds * 0.75;
            for (int i = 0; i <= steps; i++)
            {
                double t = i / (double)steps;
                Color c = HsvToColor(t * 360.0, 1.0, 1.0);
                // Scale the rainbow border's alpha by the same factor so its peak is dimmer too.
                c = Color.FromArgb((byte)Math.Round(255.0 * ShadowOpacityScale), c.R, c.G, c.B);
                a.KeyFrames.Add(new LinearColorKeyFrame(c, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(sweepMs * t))));
            }
            a.KeyFrames.Add(new LinearColorKeyFrame(endColor, KeyTime.FromTimeSpan(total.TimeSpan)));
            return a;
        }

        private static Color HsvToColor(double h, double s, double v)
        {
            h = ((h % 360.0) + 360.0) % 360.0;
            double c = v * s;
            double x = c * (1.0 - Math.Abs(((h / 60.0) % 2.0) - 1.0));
            double m = v - c;
            double r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; }
            else if (h < 300) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255.0), (byte)Math.Round((g + m) * 255.0), (byte)Math.Round((b + m) * 255.0));
        }

        private void ApplyExtendedStyles()
        {
            if (_hwnd == IntPtr.Zero) return;
            try
            {
                long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
                ex |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_LAYERED;
                ex &= ~Native.WS_EX_APPWINDOW;
                if (_clickThrough) ex |= Native.WS_EX_TRANSPARENT;
                else ex &= ~Native.WS_EX_TRANSPARENT;
                Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
            }
            catch { }
        }

        private void SetPhysicalBounds(int left, int top, int width, int height)
        {
            _leftPx = left; _topPx = top;
            _widthPx = Math.Max(1, width); _heightPx = Math.Max(1, height);
            SetWindowBounds(left, top, _widthPx, _heightPx);
        }

        private void SetWindowBounds(int left, int top, int w, int h)
        {
            double ds = DpiScaleForPoint(left + w / 2, top + h / 2);
            if (ds > 0.1) _dpiScale = ds;
            int pad = ShadowPadPx;
            // Once shown, WPF synchronizes its window properties from WM_MOVE
            // and WM_SIZE. Setting all four individually resizes twice per frame.
            if (_hwnd != IntPtr.Zero && Native.SetWindowPos(_hwnd, IntPtr.Zero,
                left - pad, top - pad, w + 2 * pad, h + 2 * pad, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER))
                return;
            Left = (left - pad) / _dpiScale;
            Top = (top - pad) / _dpiScale;
            Width = (w + 2 * pad) / _dpiScale;
            Height = (h + 2 * pad) / _dpiScale;
        }

        public bool ContainsScreenPoint(int x, int y)
        {
            return IsVisible && x >= _leftPx && x < _leftPx + _widthPx && y >= _topPx && y < _topPx + _heightPx;
        }

        public bool ContainsWindowPoint(int x, int y)
        {
            if (!IsVisible) return false;
            int pad = ShadowPadPx;
            return x >= _leftPx - pad && x < _leftPx + _widthPx + pad && y >= _topPx - pad && y < _topPx + _heightPx + pad;
        }

        public void SetClickThrough(bool on)
        {
            if (_clickThrough == on) return;
            _clickThrough = on;
            if (on)
            {
                _dragging = false;
                try { _root.ReleaseMouseCapture(); } catch { }
            }
            _root.IsHitTestVisible = !on;
            ApplyExtendedStyles();
            if (_hwnd != IntPtr.Zero)
            {
                Native.SetWindowPos(_hwnd, new IntPtr(-1), 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
            }
            Log.Info("pin: click-through id=" + Id + " on=" + on);
        }

        public void ShowAgain()
        {
            Show();
            if (_hwnd != IntPtr.Zero) SetPhysicalBounds(_leftPx, _topPx, _widthPx, _heightPx);
        }

        // ------------------------------------------------------------------
        // mouse / keyboard
        // ------------------------------------------------------------------
        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_clickThrough) return;
            _owner.SelectPin(this);
            if (e.ClickCount == 2)
            {
                e.Handled = true;
                _owner.ClosePin(this);
                return;
            }
            Native.POINT p;
            if (!Native.GetCursorPos(out p)) return;
            FinishZoom();
            _dragging = true;
            _dragStartCursorX = p.X; _dragStartCursorY = p.Y;
            _dragStartLeftPx = _leftPx; _dragStartTopPx = _topPx;
            try { _root.CaptureMouse(); } catch { }
            e.Handled = true;
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Native.POINT p;
            if (!Native.GetCursorPos(out p)) return;
            ContinueDrag(p.X, p.Y);
        }

        private void ContinueDrag(int cursorX, int cursorY)
        {
            FinishZoom();
            int nl = _dragStartLeftPx + (cursorX - _dragStartCursorX);
            int nt = _dragStartTopPx + (cursorY - _dragStartCursorY);
            Native.RECT v = Native.GetVirtualScreenRect();
            int minL = v.Left - _widthPx + MinVisiblePx;
            int maxL = v.Right - MinVisiblePx;
            int minT = v.Top - _heightPx + MinVisiblePx;
            int maxT = v.Bottom - MinVisiblePx;
            if (minL > maxL) minL = maxL = v.Left;
            if (minT > maxT) minT = maxT = v.Top;
            nl = Math.Max(minL, Math.Min(maxL, nl));
            nt = Math.Max(minT, Math.Min(maxT, nt));
            if (nl != _leftPx || nt != _topPx) SetPhysicalBounds(nl, nt, _widthPx, _heightPx);
        }

        private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            try { _root.ReleaseMouseCapture(); } catch { }
            e.Handled = true;
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_clickThrough) return;
            _owner.SelectPin(this);
            if (e.ChangedButton == MouseButton.Middle)
            {
                e.Handled = true;
                ResetSizeAndOpacity();
            }
        }

        private void OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_clickThrough) return;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (ctrl) AdjustOpacity((e.Delta / 120.0) * OpacityStep);
            else
            {
                Native.POINT p;
                if (Native.GetCursorPos(out p)) ZoomBy(Math.Pow(ScaleStep, e.Delta / 120.0), p.X, p.Y);
            }
            e.Handled = true;
        }

        private int CenterX { get { return _leftPx + _widthPx / 2; } }
        private int CenterY { get { return _topPx + _heightPx / 2; } }

        private void ZoomBy(double factor, int anchorX, int anchorY)
        {
            // Accumulate every wheel delta against the target, even when several
            // arrive between frames. Keep one unrounded anchor for the whole gesture.
            double previous = _zooming ? _zoomTarget : _scale;
            double target = Clamp(previous * factor, MinScale, MaxScale);
            if (Math.Abs(target - previous) < 0.000001) return;
            if (!_zooming || anchorX != _anchorX || anchorY != _anchorY)
            {
                _anchorX = Math.Max(_leftPx, Math.Min(anchorX, _leftPx + _widthPx));
                _anchorY = Math.Max(_topPx, Math.Min(anchorY, _topPx + _heightPx));
                _anchorFractionX = (_anchorX - _leftPx) / (double)_widthPx;
                _anchorFractionY = (_anchorY - _topPx) / (double)_heightPx;
            }
            _zoomTarget = target;
            long now = Stopwatch.GetTimestamp();
            _zoomEndTick = now + Stopwatch.Frequency * ZoomDurationMs / 1000;
            if (_zooming) return;
            _zooming = true;
            _zoomLastTick = now;
            _lastRenderTime = TimeSpan.MinValue;
            _zoomViewport = new Native.RECT { Left = _leftPx, Top = _topPx,
                Right = _leftPx + _widthPx, Bottom = _topPx + _heightPx };
            _image.Effect = null;
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.Linear);
            CompositionTarget.Rendering += OnZoomFrame;
        }

        private void OnZoomFrame(object sender, EventArgs e)
        {
            TimeSpan frame = ((RenderingEventArgs)e).RenderingTime;
            if (!_zooming || frame == _lastRenderTime) return;
            _lastRenderTime = frame;
            long now = Stopwatch.GetTimestamp();
            if (now >= _zoomEndTick) { FinishZoom(); return; }
            // Quadratic ease-out over the remaining time. Retargeting never
            // restarts the frame clock or queues a trail of animations.
            double remaining = (_zoomEndTick - now) / (double)(_zoomEndTick - _zoomLastTick);
            _zoomLastTick = now;
            ApplyZoom(_zoomTarget + (_scale - _zoomTarget) * remaining * remaining);
        }

        private void FinishZoom()
        {
            if (!_zooming) return;
            _zooming = false;
            CompositionTarget.Rendering -= OnZoomFrame;
            ApplyZoom(_zoomTarget);
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
            _image.Effect = _shadow;
        }

        private Native.RECT ZoomBounds(double scale)
        {
            int nw = Math.Max(1, (int)Math.Round(_logical.PixelWidth * scale));
            int nh = Math.Max(1, (int)Math.Round(_logical.PixelHeight * scale));
            int nl = (int)Math.Round(_anchorX - _anchorFractionX * nw);
            int nt = (int)Math.Round(_anchorY - _anchorFractionY * nh);
            return new Native.RECT { Left = nl, Top = nt, Right = nl + nw, Bottom = nt + nh };
        }

        private void ApplyZoom(double scale)
        {
            _scale = scale;
            UpdateScaleText();
            Native.RECT r = ZoomBounds(scale);
            if (!_zooming)
            {
                _root.Margin = new Thickness(0);
                SetPhysicalBounds(r.Left, r.Top, r.Width, r.Height);
                return;
            }

            // Resizing a layered HWND can block on the compositor. Animate inside
            // the current surface, growing it only when the image reaches an edge.
            // Keep the visible (hit test / history) bounds independent of the slack.
            if (_widthPx == r.Width && _heightPx == r.Height) return;
            _leftPx = r.Left; _topPx = r.Top; _widthPx = r.Width; _heightPx = r.Height;
            if (r.Left < _zoomViewport.Left || r.Top < _zoomViewport.Top ||
                r.Right > _zoomViewport.Right || r.Bottom > _zoomViewport.Bottom)
            {
                // Reserve about three wheel steps, capped for large desktop captures.
                double extra = Math.Min(0.33, 384.0 / Math.Max(r.Width, r.Height));
                _zoomViewport = ZoomBounds(Math.Min(MaxScale, Math.Max(_zoomTarget, scale * (1 + extra))));
                SetWindowBounds(_zoomViewport.Left, _zoomViewport.Top, _zoomViewport.Width, _zoomViewport.Height);
            }
            _root.Margin = new Thickness((r.Left - _zoomViewport.Left) / _dpiScale,
                (r.Top - _zoomViewport.Top) / _dpiScale, (_zoomViewport.Right - r.Right) / _dpiScale,
                (_zoomViewport.Bottom - r.Bottom) / _dpiScale);
        }

        private void UpdateScaleText()
        {
            int percent = (int)Math.Round(_scale * 100, MidpointRounding.AwayFromZero);
            if (_shownPercent == percent) return;
            _shownPercent = percent;
            _scaleText.Text = string.Format(UiText.Culture, UiText.T("pinScale"), percent);
        }

        private void AdjustOpacity(double delta)
        {
            double n = Math.Round(Clamp(_pinOpacity + delta, MinOpacity, MaxOpacity), 2);
            if (Math.Abs(n - _pinOpacity) < 0.0001) return;
            _pinOpacity = n;
            Opacity = n;
            Log.Info("pin: opacity id=" + Id + " value=" + _pinOpacity);
        }

        private void ResetSizeAndOpacity()
        {
            FinishZoom();
            int cx = CenterX, cy = CenterY;
            _scale = 1.0;
            UpdateScaleText();
            _pinOpacity = 1.0;
            Opacity = 1.0;
            int nw = Math.Max(1, _logical.PixelWidth), nh = Math.Max(1, _logical.PixelHeight);
            SetPhysicalBounds(cx - nw / 2, cy - nh / 2, nw, nh);
            Log.Info("pin: reset id=" + Id + " size=" + nw + "x" + nh);
        }

        private void Rotate(bool clockwise)
        {
            FinishZoom();
            BitmapSource next = Transform(_logical, new RotateTransform(clockwise ? 90 : -90));
            if (next == null) return;
            _logical = next;
            _image.Source = _logical;
            _rotationDeg = (_rotationDeg + (clockwise ? 90 : 270)) % 360;
            int cx = CenterX, cy = CenterY;
            int nw = Math.Max(1, (int)Math.Round(_logical.PixelWidth * _scale));
            int nh = Math.Max(1, (int)Math.Round(_logical.PixelHeight * _scale));
            SetPhysicalBounds(cx - nw / 2, cy - nh / 2, nw, nh);
            Log.Info("pin: rotated id=" + Id + " deg=" + _rotationDeg + " logical=" + _logical.PixelWidth + "x" + _logical.PixelHeight);
        }

        private void Flip(bool horizontal)
        {
            BitmapSource next = Transform(_logical, horizontal ? (Transform)new ScaleTransform(-1, 1) : new ScaleTransform(1, -1));
            if (next == null) return;
            _logical = next;
            _image.Source = _logical;
            if (horizontal) _flipH = !_flipH; else _flipV = !_flipV;
            Log.Info("pin: flipped id=" + Id + " horizontal=" + horizontal);
        }

        private static BitmapSource Transform(BitmapSource source, Transform transform)
        {
            try
            {
                TransformedBitmap tb = new TransformedBitmap(source, transform);
                tb.Freeze();
                return tb;
            }
            catch (Exception ex)
            {
                Log.Exception("pin transform", ex);
                return null;
            }
        }

        private void OnPinPreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (HandleKey(e.Key, ctrl)) e.Handled = true;
        }

        private bool HandleKey(Key key, bool ctrl)
        {
            if (key == Key.Escape) { _owner.ClosePin(this); return true; }
            if (key == Key.W && ctrl) { _owner.ClosePin(this); return true; }
            if (!ctrl && (key == Key.D1 || key == Key.NumPad1)) { Rotate(true); return true; }
            if (!ctrl && (key == Key.D2 || key == Key.NumPad2)) { Rotate(false); return true; }
            if (!ctrl && (key == Key.D3 || key == Key.NumPad3)) { Flip(true); return true; }
            if (!ctrl && (key == Key.D4 || key == Key.NumPad4)) { Flip(false); return true; }
            if (key == Key.OemPlus || key == Key.Add)
            {
                if (ctrl) AdjustOpacity(OpacityStep);
                else ZoomBy(ScaleStep, CenterX, CenterY);
                return true;
            }
            if (key == Key.OemMinus || key == Key.Subtract)
            {
                if (ctrl) AdjustOpacity(-OpacityStep);
                else ZoomBy(1.0 / ScaleStep, CenterX, CenterY);
                return true;
            }
            return false;
        }

        public void RefreshLanguage()
        {
            Title = "DSH " + UiText.T("pinImage") + " " + Id;
            _scaleText.FlowDirection = UiText.Direction;
            _shownPercent = 0;
            UpdateScaleText();
            if (_root.ContextMenu != null) _root.ContextMenu.IsOpen = false;
            BuildContextMenu();
        }

        private void BuildContextMenu()
        {
            ContextMenu cm = new ContextMenu { FlowDirection = UiText.Direction };
            MenuItem copy = new MenuItem(); copy.Header = UiText.T("copy");
            copy.Click += delegate { _owner.CopyPin(this); };
            MenuItem save = new MenuItem(); save.Header = UiText.T("saveAs") + " PNG…";
            save.Click += delegate { _owner.SavePin(this); };
            _clickThroughItem = new MenuItem(); _clickThroughItem.Header = UiText.T("clickThrough");
            _clickThroughItem.IsCheckable = true;
            _clickThroughItem.Click += delegate { SetClickThrough(!_clickThrough); };
            MenuItem close = new MenuItem(); close.Header = UiText.T("close");
            close.Click += delegate { _owner.ClosePin(this); };
            cm.Items.Add(copy);
            cm.Items.Add(save);
            cm.Items.Add(new Separator());
            cm.Items.Add(_clickThroughItem);
            cm.Items.Add(new Separator());
            cm.Items.Add(close);
            cm.Opened += delegate { if (_clickThroughItem != null) _clickThroughItem.IsChecked = _clickThrough; };
            _root.ContextMenu = cm;
        }

        // ------------------------------------------------------------------
        // dev / test helpers
        // ------------------------------------------------------------------
        public void DevDragBegin(int cursorX, int cursorY)
        {
            FinishZoom();
            _dragging = true;
            _dragStartCursorX = cursorX; _dragStartCursorY = cursorY;
            _dragStartLeftPx = _leftPx; _dragStartTopPx = _topPx;
        }

        public void DevDragMove(int cursorX, int cursorY) { if (_dragging) ContinueDrag(cursorX, cursorY); }
        public void DevDragEnd() { _dragging = false; }
        public void DevResetSizeAndOpacity() { ResetSizeAndOpacity(); }

        public bool DevKey(string chord)
        {
            if (string.IsNullOrEmpty(chord)) return false;
            string s = chord.Trim().ToLowerInvariant();
            bool ctrl = false;
            if (s.StartsWith("ctrl+", StringComparison.Ordinal)) { ctrl = true; s = s.Substring(5); }
            Key key = Key.None;
            switch (s)
            {
                case "1": key = Key.D1; break;
                case "2": key = Key.D2; break;
                case "3": key = Key.D3; break;
                case "4": key = Key.D4; break;
                case "esc": case "escape": key = Key.Escape; break;
                case "w": key = Key.W; break;
                case "+": case "plus": case "=": key = Key.OemPlus; break;
                case "-": case "minus": key = Key.OemMinus; break;
            }
            if (key == Key.None) return false;
            return HandleKey(key, ctrl);
        }

        public void DevWheel(int delta, bool ctrl, int anchorX, int anchorY)
        {
            if (ctrl) AdjustOpacity((delta / 120.0) * OpacityStep);
            else ZoomBy(Math.Pow(ScaleStep, delta / 120.0), anchorX, anchorY);
        }

        public Dictionary<string, object> DevState()
        {
            Native.RECT actual = Native.GetWindowRectSafe(_hwnd);
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = Id;
            d["source"] = PinSource;
            d["leftPx"] = _leftPx; d["topPx"] = _topPx;
            d["widthPx"] = _widthPx; d["heightPx"] = _heightPx;
            d["actualLeftPx"] = actual.Left; d["actualTopPx"] = actual.Top;
            d["actualWidthPx"] = actual.Width; d["actualHeightPx"] = actual.Height;
            d["scale"] = _scale; d["opacity"] = _pinOpacity; d["windowOpacity"] = Opacity;
            d["scaleText"] = _scaleText.Text; d["zooming"] = _zooming;
            d["rotationDeg"] = _rotationDeg;
            d["flipH"] = _flipH; d["flipV"] = _flipV;
            d["clickThrough"] = _clickThrough;
            d["visible"] = IsVisible;
            d["hwnd"] = _hwnd.ToInt64();
            d["logicalW"] = _logical.PixelWidth; d["logicalH"] = _logical.PixelHeight;
            d["shadowPadPx"] = ShadowPadPx;
            d["selected"] = _selected;
            d["historyFile"] = HistoryFilePath ?? "";
            d["glowColor"] = _shadow != null ? _shadow.Color.ToString() : "";
            d["glowOpacity"] = _shadow != null ? _shadow.Opacity : 0;
            d["borderColor"] = _borderBrush != null ? _borderBrush.Color.ToString() : "";
            IntPtr hit = IntPtr.Zero;
            try { hit = Native.RootWindowAt(_leftPx + _widthPx / 2, _topPx + _heightPx / 2); } catch { }
            d["hitHwnd"] = hit.ToInt64();
            d["hitIsThis"] = (hit == _hwnd && _hwnd != IntPtr.Zero);
            long ex = 0;
            try { ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64(); } catch { }
            d["exStyle"] = ex;
            d["layered"] = (ex & Native.WS_EX_LAYERED) != 0;
            d["transparent"] = (ex & Native.WS_EX_TRANSPARENT) != 0;
            d["dragging"] = _dragging;
            d["mouseCaptured"] = IsMouseCaptured;
            d["active"] = IsActive;
            return d;
        }
    }
}
