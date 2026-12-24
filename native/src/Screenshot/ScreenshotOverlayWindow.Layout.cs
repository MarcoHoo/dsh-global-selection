using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow
    {
        private readonly Image _fullImage = new Image();
        private readonly SelectionMask _mask = new SelectionMask();
        private bool _selectionDirty, _watchingFrames;
        private int _lastDragTick;
        private int _labelWidth, _labelHeight;
        private readonly Canvas _layer = new Canvas();
        private readonly Border _outline = new Border();
        private readonly Ellipse[] _handleEls = new Ellipse[8];
        private ScreenshotAnnotationLayer _annotationLayer;
        private Border _hint;
        private TextBlock _hintText;
        private Border _infoChip;
        private TextBlock _infoText;
        private Border _toast;
        private TextBlock _toastText;

        private string _statusMessage = "";
        private bool _statusIsError;

        // ------------------------------------------------------------------
        // visual tree
        // ------------------------------------------------------------------
        private void BuildVisualTree()
        {
            _root.Background = Brushes.Black;
            _root.ClipToBounds = true;
            _root.UseLayoutRounding = true;
            Content = _root;

            _fullImage.Source = _snapshot;
            _fullImage.Stretch = Stretch.Fill;
            _fullImage.HorizontalAlignment = HorizontalAlignment.Stretch;
            _fullImage.VerticalAlignment = VerticalAlignment.Stretch;
            _fullImage.SnapsToDevicePixels = true;
            _fullImage.IsHitTestVisible = false;
            RenderOptions.SetBitmapScalingMode(_fullImage, BitmapScalingMode.HighQuality);
            Panel.SetZIndex(_fullImage, 0);
            _root.Children.Add(_fullImage);

            _annotationLayer = new ScreenshotAnnotationLayer();
            if (_videoMode) _annotationLayer.Visibility = Visibility.Collapsed;
            _annotationLayer.Annotations = _annotations;
            _annotationLayer.PixelWidth = _snapshot.PixelWidth;
            _annotationLayer.PixelHeight = _snapshot.PixelHeight;
            _annotationLayer.Snapshot = _snapshot;
            Panel.SetZIndex(_annotationLayer, 1);
            _root.Children.Add(_annotationLayer);

            // The mask dims the composite once, including strokes outside the selection.
            Panel.SetZIndex(_mask, 2);
            _root.Children.Add(_mask);

            _layer.IsHitTestVisible = true;
            Panel.SetZIndex(_layer, 4);
            _root.Children.Add(_layer);

            _outline.BorderBrush = BlueBrush;
            _outline.BorderThickness = new Thickness(1.5);
            _outline.Background = Brushes.Transparent;
            _outline.IsHitTestVisible = false;
            _outline.Visibility = Visibility.Collapsed;
            _outline.SnapsToDevicePixels = true;
            _layer.Children.Add(_outline);

            for (int i = 0; i < 8; i++)
            {
                Ellipse e = new Ellipse();
                e.Width = 10; e.Height = 10;
                e.Fill = Sb(0xFFF8FBFE);
                e.Stroke = BlueBrush;
                e.StrokeThickness = 2;
                e.IsHitTestVisible = false;
                e.Visibility = Visibility.Collapsed;
                _handleEls[i] = e;
                _layer.Children.Add(e);
            }

            // Snipaste-style handles for the last drawn (non-text) annotation: small hollow squares
            // with a blue border and slightly rounded corners.
            for (int i = 0; i < 8; i++)
            {
                Border b = new Border();
                b.Width = 10; b.Height = 10;
                b.Background = Brushes.Transparent;
                b.BorderBrush = BlueBrush;
                b.BorderThickness = new Thickness(1.4);
                b.CornerRadius = new CornerRadius(1.5);
                b.IsHitTestVisible = false;
                b.Visibility = Visibility.Collapsed;
                _annotationHandleEls[i] = b;
                _layer.Children.Add(b);
            }

            _infoChip = new Border();
            _infoChip.Background = ChipBg;
            _infoChip.BorderBrush = ChipBorder;
            _infoChip.BorderThickness = new Thickness(1);
            _infoChip.CornerRadius = new CornerRadius(2);
            _infoChip.Padding = new Thickness(7, 3, 7, 4);
            _infoChip.IsHitTestVisible = false;
            _infoChip.Visibility = Visibility.Collapsed;
            _infoText = Ui.Text("", 13.5, FontWeights.Medium, WhiteBrush);
            _infoChip.Child = _infoText;
            _layer.Children.Add(_infoChip);

            _hint = new Border();
            _hint.Background = ChipBg;
            _hint.BorderBrush = ChipBorder;
            _hint.BorderThickness = new Thickness(1);
            _hint.CornerRadius = new CornerRadius(8);
            _hint.Padding = new Thickness(12, 6, 12, 6);
            _hint.IsHitTestVisible = false;
            _hintText = Ui.Text(CaptureHint(), 12.5, FontWeights.Medium, WhiteBrush);
            _hintText.FlowDirection = UiText.Direction;
            _hint.Child = _hintText;
            _layer.Children.Add(_hint);

            _toast = new Border();
            _toast.Background = ChipBg;
            _toast.BorderBrush = ChipBorder;
            _toast.BorderThickness = new Thickness(1);
            _toast.CornerRadius = new CornerRadius(8);
            _toast.Padding = new Thickness(12, 6, 12, 6);
            _toast.IsHitTestVisible = false;
            _toast.Visibility = Visibility.Collapsed;
            _toastText = Ui.Text("", 12.5, FontWeights.Medium, ToastOk);
            _toast.Child = _toastText;
            _layer.Children.Add(_toast);

            _toolbarStack = new StackPanel();
            _toolbarStack.Orientation = Orientation.Vertical;
            _toolbarStack.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(_toolbarStack, 30); // above dynamic text editing chrome
            _layer.Children.Add(_toolbarStack);

            _root.MouseLeftButtonDown += OnRootMouseLeftDown;
            _root.MouseMove += OnRootMouseMove;
            _root.MouseLeftButtonUp += OnRootMouseLeftUp;
            _root.MouseRightButtonDown += OnRootMouseRightDown;
            _root.MouseDown += OnRootMouseDown;
            _root.LostMouseCapture += OnLostMouseCapture;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
                ex |= Native.WS_EX_TOOLWINDOW;
                if (Topmost) ex |= Native.WS_EX_TOPMOST;
                ex &= ~Native.WS_EX_APPWINDOW;
                Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
            }
            catch { }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            try { EnforcePhysicalBounds(); } catch { }
            try { OnRootSizeChanged(); } catch { }
            if (ShowActivated) { try { ActivateAndFocus(); } catch { } }
        }

        private void EnforcePhysicalBounds()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            Native.SetWindowPos(hwnd, Topmost ? new IntPtr(-1) : new IntPtr(1), _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height, Native.SWP_NOACTIVATE);
        }

        public void ShowForScreenshot()
        {
            Show();
            try { ActivateAndFocus(); } catch { }
        }

        public void ActivateAndFocus()
        {
            try { Activate(); } catch { }
            try { Focus(); } catch { }
            try { Keyboard.Focus(this); } catch { }
        }

        private double RootW { get { return _root.ActualWidth > 1 ? _root.ActualWidth : Math.Max(1.0, Width); } }
        private double RootH { get { return _root.ActualHeight > 1 ? _root.ActualHeight : Math.Max(1.0, Height); } }

        private Rect RectDip(int x, int y, int w, int h)
        {
            return SelectionGeometry.ToDip(new Int32Rect(x, y, w, h),
                _snapshot.PixelWidth, _snapshot.PixelHeight, RootW, RootH);
        }
        private Rect RectDip(Int32Rect r) { return RectDip(r.X, r.Y, r.Width, r.Height); }

        private void OnRootSizeChanged()
        {
            if (_root == null || _root.ActualWidth <= 1 || _root.ActualHeight <= 1) return;
            EnsureTextDefaults();
            PositionHint();
            PositionToast();
            UpdateSelectionVisual();
            UpdateAnnotationSelectionVisual();
            if (ToolbarVisible) PositionToolbar();
        }

        // ------------------------------------------------------------------
        // selection visuals, handles and measurement label
        // ------------------------------------------------------------------
        private static string CaptureHint()
        {
            return UiText.T("captureHint") + "  ·  Esc " + UiText.T("pinHistoryShortenCancel");
        }

        public void RefreshLanguage()
        {
            if (_primaryRow != null) { _toolbarStack.Children.Remove(_primaryRow); _primaryRow = null; }
            _labelWidth = 0;
            UpdateSelectionVisual();
            Title = "DSH " + UiText.T("groupScreenshot");
            _hintText.Text = CaptureHint();
            _hintText.FlowDirection = UiText.Direction;
            ResetStatus();
            PositionHint();
            RebuildToolbar();
        }

        private void PositionHint()
        {
            if (_hint == null) return;
            _hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(_hint, Math.Max(8, (RootW - _hint.DesiredSize.Width) / 2));
            Canvas.SetTop(_hint, 26);
        }

        private void PositionToast()
        {
            if (_toast == null || _toast.Visibility != Visibility.Visible) return;
            Rect screen = SelectionMonitor();
            _toast.MaxWidth = Math.Max(1, screen.Width - 16);
            _toastText.TextWrapping = TextWrapping.Wrap;
            _toast.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(_toast, screen.Left + Math.Max(8, (screen.Width - _toast.DesiredSize.Width) / 2));
            Canvas.SetTop(_toast, screen.Top + 26);
        }
    }
}
