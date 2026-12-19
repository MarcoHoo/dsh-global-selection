// ScreenshotOverlayWindow.cs - M1 full-virtual-screen frozen-frame overlay:
// drag a rectangle, see live pixel dimensions, then copy/save/cancel.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace DshGlobalSelection
{
    internal sealed class ScreenshotOverlayWindow : Window
    {
        public event Action CopyRequested;
        public event Action SaveRequested;
        public event Action QuickSaveRequested;
        public event Action CancelRequested;

        private readonly BitmapSource _snapshot;
        private readonly Native.RECT _bounds;
        private readonly Palette _p;
        private readonly bool _autoCopy;
        private readonly string _defaultStatus;
        private readonly Grid _root = new Grid();
        private readonly Image _fullImage = new Image();
        private readonly Image _brightImage = new Image();
        private readonly Rectangle _dim = new Rectangle();
        private readonly Canvas _layer = new Canvas();
        private readonly Border _outline = new Border();
        private Border _hint;
        private TextBlock _hintText;
        private Border _infoChip;
        private TextBlock _infoText;
        private Border _toolbar;
        private DshButton _copyBtn;
        private DshButton _saveBtn;
        private DshButton _quickBtn;
        private DshButton _cancelBtn;
        private TextBlock _statusText;
        private RectangleGeometry _brightClip;

        private bool _dragging;
        private bool _hasSelection;
        private bool _closing;
        private int _anchorX, _anchorY, _cursorX, _cursorY;
        private Int32Rect _selection;
        private string _statusMessage = "";
        private bool _statusIsError;

        public ScreenshotOverlayWindow(BitmapSource snapshot, Native.RECT bounds, Palette palette, bool autoCopy)
        {
            _snapshot = snapshot;
            _bounds = bounds;
            _p = palette;
            _autoCopy = autoCopy;
            _defaultStatus = autoCopy
                ? "完成后自动复制 · Ctrl+S 另存为 · Ctrl+Shift+S 快速保存"
                : "Ctrl+S 另存为 · Ctrl+Shift+S 快速保存";

            Title = "DSH 截图";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = Ui.Font;
            Cursor = Cursors.Cross;

            double scale = 1.0;
            try
            {
                Native.RECT work, mon;
                uint dpi;
                if (Native.TryGetWorkArea(new Native.POINT(bounds.Left + 1, bounds.Top + 1), out work, out mon, out dpi) && dpi >= 48)
                {
                    scale = dpi / 96.0;
                }
            }
            catch { }
            Left = bounds.Left / scale;
            Top = bounds.Top / scale;
            Width = bounds.Width / scale;
            Height = bounds.Height / scale;

            BuildVisualTree();
            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            SizeChanged += delegate { OnRootSizeChanged(); };
            PreviewKeyDown += OnPreviewKeyDown;
            Closed += delegate { _closing = true; };
        }

        public IntPtr Hwnd
        {
            get { try { return new WindowInteropHelper(this).Handle; } catch { return IntPtr.Zero; } }
        }

        public bool HasSelection { get { return _hasSelection; } }
        public bool IsDragging { get { return _dragging; } }
        public Int32Rect SelectionPx { get { return _selection; } }
        public string Phase { get { return _dragging ? "dragging" : (_hasSelection ? "selected" : "idle"); } }
        public string StatusText { get { return _statusText != null ? (_statusText.Text ?? "") : ""; } }
        public bool StatusIsError { get { return _statusIsError; } }
        public bool ToolbarVisible { get { return _toolbar != null && _toolbar.Visibility == Visibility.Visible; } }
        public string HintText { get { return _hint != null && _hint.Visibility == Visibility.Visible && _hintText != null ? _hintText.Text : ""; } }
        public string InfoText { get { return _infoChip != null && _infoChip.Visibility == Visibility.Visible && _infoText != null ? _infoText.Text : ""; } }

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

            _dim.Fill = Brushes.Black;
            _dim.Opacity = 0.46;
            _dim.Stretch = Stretch.Fill;
            _dim.IsHitTestVisible = false;
            Panel.SetZIndex(_dim, 1);
            _root.Children.Add(_dim);

            _brightImage.Source = _snapshot;
            _brightImage.Stretch = Stretch.Fill;
            _brightImage.HorizontalAlignment = HorizontalAlignment.Stretch;
            _brightImage.VerticalAlignment = VerticalAlignment.Stretch;
            _brightImage.SnapsToDevicePixels = true;
            _brightImage.IsHitTestVisible = false;
            _brightImage.Visibility = Visibility.Collapsed;
            RenderOptions.SetBitmapScalingMode(_brightImage, BitmapScalingMode.HighQuality);
            _brightClip = new RectangleGeometry();
            _brightImage.Clip = _brightClip;
            Panel.SetZIndex(_brightImage, 2);
            _root.Children.Add(_brightImage);

            _layer.IsHitTestVisible = true;
            Panel.SetZIndex(_layer, 3);
            _root.Children.Add(_layer);

            // selection outline
            _outline.BorderBrush = _p.AccentStrong;
            _outline.BorderThickness = new Thickness(1.5);
            _outline.CornerRadius = new CornerRadius(1);
            _outline.Background = Brushes.Transparent;
            _outline.IsHitTestVisible = false;
            _outline.Visibility = Visibility.Collapsed;
            _outline.SnapsToDevicePixels = true;
            _layer.Children.Add(_outline);

            // initial hint
            _hint = new Border();
            _hint.Background = _p.ToolbarBg;
            _hint.BorderBrush = _p.ToolbarBorder;
            _hint.BorderThickness = new Thickness(1);
            _hint.CornerRadius = new CornerRadius(10);
            _hint.Padding = new Thickness(13, 7, 13, 7);
            _hint.Effect = Ui.Shadow(_p);
            _hint.IsHitTestVisible = false;
            _hintText = Ui.Text("拖动鼠标框选截图区域  ·  右键 / Esc 取消", 12.5, FontWeights.Medium, _p.ToolbarText);
            _hint.Child = _hintText;
            _layer.Children.Add(_hint);

            // live pointer / size chip
            _infoChip = new Border();
            _infoChip.Background = _p.ToolbarBg;
            _infoChip.BorderBrush = _p.ToolbarBorder;
            _infoChip.BorderThickness = new Thickness(1);
            _infoChip.CornerRadius = new CornerRadius(6);
            _infoChip.Padding = new Thickness(7, 3, 7, 4);
            _infoChip.Opacity = 0.96;
            _infoChip.IsHitTestVisible = false;
            _infoChip.Visibility = Visibility.Collapsed;
            _infoText = Ui.Text("", 11.5, FontWeights.Medium, _p.ToolbarText);
            _infoText.FontFamily = Ui.MonoFont;
            _infoChip.Child = _infoText;
            _layer.Children.Add(_infoChip);

            // action toolbar
            _toolbar = new Border();
            _toolbar.Background = _p.CardBg;
            _toolbar.BorderBrush = _p.CardBorder;
            _toolbar.BorderThickness = new Thickness(1);
            _toolbar.CornerRadius = new CornerRadius(12);
            _toolbar.Padding = new Thickness(8, 7, 8, 7);
            _toolbar.Effect = Ui.Shadow(_p);
            _toolbar.Visibility = Visibility.Collapsed;
            StackPanel stack = new StackPanel();
            stack.Orientation = Orientation.Vertical;
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.HorizontalAlignment = HorizontalAlignment.Center;

            _copyBtn = new DshButton(_p, ButtonVariant.Primary, "复制并完成", Ui.IconCheck, true, 13, 30, 8, new Thickness(10, 0, 10, 0), IconTone.MatchText, false);
            _copyBtn.ToolTip = "Enter / Ctrl+C · 复制并完成";
            _copyBtn.Click += delegate { RaiseCopy(); };
            row.Children.Add(_copyBtn);

            _saveBtn = new DshButton(_p, ButtonVariant.Secondary, "保存", Ui.IconSave, false, 13, 30, 8, new Thickness(9, 0, 9, 0), IconTone.MatchText, false);
            _saveBtn.ToolTip = "Ctrl+S · 选择保存位置";
            _saveBtn.Margin = new Thickness(6, 0, 0, 0);
            _saveBtn.Click += delegate { RaiseSave(); };
            row.Children.Add(_saveBtn);

            _quickBtn = new DshButton(_p, ButtonVariant.Secondary, "快速保存", Ui.IconSave, false, 13, 30, 8, new Thickness(9, 0, 9, 0), IconTone.MatchText, false);
            _quickBtn.ToolTip = "Ctrl+Shift+S · 保存到默认目录（图片\\dsh-global-selection）";
            _quickBtn.Margin = new Thickness(6, 0, 0, 0);
            _quickBtn.Click += delegate { RaiseQuickSave(); };
            row.Children.Add(_quickBtn);

            _cancelBtn = new DshButton(_p, ButtonVariant.Ghost, "取消", Ui.IconClose, false, 12, 30, 8, new Thickness(8, 0, 8, 0), IconTone.MatchText, false);
            _cancelBtn.ToolTip = "Esc / 右键 · 取消截图";
            _cancelBtn.Margin = new Thickness(4, 0, 0, 0);
            _cancelBtn.Click += delegate { RaiseCancel(); };
            row.Children.Add(_cancelBtn);

            _statusText = Ui.Text(_defaultStatus, 10.5, FontWeights.Normal, _p.TextMuted);
            _statusText.HorizontalAlignment = HorizontalAlignment.Center;
            _statusText.TextAlignment = TextAlignment.Center;
            _statusText.Margin = new Thickness(0, 5, 0, 0);
            stack.Children.Add(row);
            stack.Children.Add(_statusText);
            _toolbar.Child = stack;
            _layer.Children.Add(_toolbar);

            _root.MouseLeftButtonDown += OnRootMouseLeftDown;
            _root.MouseMove += OnRootMouseMove;
            _root.MouseLeftButtonUp += OnRootMouseLeftUp;
            _root.MouseRightButtonDown += OnRootMouseRightDown;
            _root.LostMouseCapture += delegate
            {
                if (_closing || !_dragging) return;
                // Capture lost mid-drag (alt-tab, a modal window, etc.): reset the drag
                // cleanly instead of leaving the chip at 0 × 0 or committing a partial rect.
                _dragging = false;
                _hasSelection = false;
                _selection = new Int32Rect(0, 0, 0, 0);
                if (_infoChip != null) _infoChip.Visibility = Visibility.Collapsed;
                if (_toolbar != null) _toolbar.Visibility = Visibility.Collapsed;
                Cursor = Cursors.Cross;
                UpdateSelectionVisual();
                if (_hint != null) { _hint.Visibility = Visibility.Visible; PositionHint(); }
            };
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
                ex |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                ex &= ~Native.WS_EX_APPWINDOW;
                Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
            }
            catch { }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            try { EnforcePhysicalBounds(); } catch { }
            try { OnRootSizeChanged(); } catch { }
            try { ActivateAndFocus(); } catch { }
        }

        private void EnforcePhysicalBounds()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            Native.SetWindowPos(hwnd, new IntPtr(-1), _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height, Native.SWP_NOACTIVATE);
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

        private void OnRootSizeChanged()
        {
            if (_root == null || _root.ActualWidth <= 1 || _root.ActualHeight <= 1) return;
            PositionHint();
            UpdateSelectionVisual();
            if (_toolbar != null && _toolbar.Visibility == Visibility.Visible) PositionToolbar();
            if (_infoChip != null && _infoChip.Visibility == Visibility.Visible) UpdateInfoChip();
        }

        private double RootW { get { return _root.ActualWidth > 1 ? _root.ActualWidth : Math.Max(1.0, Width); } }
        private double RootH { get { return _root.ActualHeight > 1 ? _root.ActualHeight : Math.Max(1.0, Height); } }

        private Rect RectDip(int x, int y, int w, int h)
        {
            double rw = RootW, rh = RootH;
            return new Rect(x * rw / _snapshot.PixelWidth, y * rh / _snapshot.PixelHeight,
                w * rw / _snapshot.PixelWidth, h * rh / _snapshot.PixelHeight);
        }

        private void PositionHint()
        {
            if (_hint == null) return;
            _hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = _hint.DesiredSize.Width, h = _hint.DesiredSize.Height;
            Canvas.SetLeft(_hint, Math.Max(8, (RootW - w) / 2));
            Canvas.SetTop(_hint, 26);
        }

        private void UpdateSelectionVisual()
        {
            if (_snapshot == null) return;
            int left = Math.Min(_anchorX, _cursorX), top = Math.Min(_anchorY, _cursorY);
            int right = Math.Max(_anchorX, _cursorX), bottom = Math.Max(_anchorY, _cursorY);
            int w = Math.Max(0, right - left), h = Math.Max(0, bottom - top);
            if ((!_dragging && !_hasSelection) || w <= 0 || h <= 0)
            {
                _brightImage.Visibility = Visibility.Collapsed;
                _outline.Visibility = Visibility.Collapsed;
                return;
            }
            Rect r = RectDip(left, top, w, h);
            if (r.Width < 0.5 || r.Height < 0.5) { _brightImage.Visibility = Visibility.Collapsed; _outline.Visibility = Visibility.Collapsed; return; }
            _brightClip.Rect = r;
            _brightImage.Visibility = Visibility.Visible;
            Canvas.SetLeft(_outline, r.X);
            Canvas.SetTop(_outline, r.Y);
            _outline.Width = Math.Max(0, r.Width);
            _outline.Height = Math.Max(0, r.Height);
            _outline.Visibility = Visibility.Visible;
        }

        private void UpdateInfoChip()
        {
            if (_infoChip == null || _infoText == null) return;
            if (_dragging)
            {
                int w = Math.Abs(_cursorX - _anchorX), h = Math.Abs(_cursorY - _anchorY);
                _infoText.Text = w + " × " + h;
            }
            else
            {
                _infoText.Text = "X " + (_bounds.Left + _cursorX) + "   Y " + (_bounds.Top + _cursorY);
            }
            _infoChip.Visibility = Visibility.Visible;
            _infoChip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double cw = Math.Max(_infoChip.DesiredSize.Width, _infoChip.ActualWidth);
            double ch = Math.Max(_infoChip.DesiredSize.Height, _infoChip.ActualHeight);
            Point pd = new Point(_cursorX * RootW / _snapshot.PixelWidth, _cursorY * RootH / _snapshot.PixelHeight);
            double x = pd.X + 18, y = pd.Y + 22;
            if (x + cw > RootW - 8) x = pd.X - cw - 12;
            if (y + ch > RootH - 8) y = pd.Y - ch - 14;
            x = Math.Max(8, Math.Min(x, Math.Max(8, RootW - cw - 8)));
            y = Math.Max(8, Math.Min(y, Math.Max(8, RootH - ch - 8)));
            Canvas.SetLeft(_infoChip, x);
            Canvas.SetTop(_infoChip, y);
        }

        private void PositionToolbar()
        {
            if (_toolbar == null) return;
            _toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double tw = _toolbar.DesiredSize.Width, th = _toolbar.DesiredSize.Height;
            Rect sel = RectDip(_selection.X, _selection.Y, _selection.Width, _selection.Height);
            double gap = 10;
            double x = sel.X;
            double y = sel.Y + sel.Height + gap;
            if (y + th > RootH - 8) y = sel.Y - th - gap;
            if (y < 8) y = Math.Max(8, Math.Min(sel.Y + sel.Height + gap, RootH - th - 8));
            x = Math.Max(8, Math.Min(x, Math.Max(8, RootW - tw - 8)));
            y = Math.Max(8, Math.Min(y, Math.Max(8, RootH - th - 8)));
            Canvas.SetLeft(_toolbar, x);
            Canvas.SetTop(_toolbar, y);
        }

        private bool IsInToolbar(object source)
        {
            DependencyObject d = source as DependencyObject;
            while (d != null)
            {
                if (ReferenceEquals(d, _toolbar)) return true;
                DependencyObject parent = null;
                try { parent = VisualTreeHelper.GetParent(d); } catch { }
                if (parent == null) { try { parent = LogicalTreeHelper.GetParent(d); } catch { } }
                d = parent;
            }
            return false;
        }

        private void OnRootMouseLeftDown(object sender, MouseButtonEventArgs e)
        {
            if (_closing) return;
            if (IsInToolbar(e.OriginalSource)) return;
            Point pos = e.GetPosition(_root);
            int px, py;
            DipToPixel(pos, out px, out py);
            BeginDrag(px, py);
            // Capture on the root Grid, not on the Window: with Window-level capture
            // WPF routes the subsequent MouseMove/MouseUp to the Window and these
            // root handlers never ran, leaving the live chip stuck at 0 × 0.
            try { _root.CaptureMouse(); } catch { }
            e.Handled = true;
        }

        private void OnRootMouseMove(object sender, MouseEventArgs e)
        {
            if (_closing) return;
            Point pos = e.GetPosition(_root);
            int px, py;
            DipToPixel(pos, out px, out py);
            MovePointer(px, py);
        }

        private void OnRootMouseLeftUp(object sender, MouseButtonEventArgs e)
        {
            if (_closing || !_dragging) return;
            Point pos = e.GetPosition(_root);
            int px, py;
            DipToPixel(pos, out px, out py);
            EndDrag(px, py);
            try { _root.ReleaseMouseCapture(); } catch { }
            e.Handled = true;
        }

        private void OnRootMouseRightDown(object sender, MouseButtonEventArgs e)
        {
            if (_closing) return;
            e.Handled = true;
            RaiseCancel();
        }

        private void DipToPixel(Point pos, out int px, out int py)
        {
            double sx = _snapshot.PixelWidth / RootW;
            double sy = _snapshot.PixelHeight / RootH;
            px = (int)Math.Round(pos.X * sx);
            py = (int)Math.Round(pos.Y * sy);
            px = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            py = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
        }

        private void BeginDrag(int px, int py)
        {
            px = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            py = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
            _anchorX = _cursorX = px;
            _anchorY = _cursorY = py;
            _dragging = true;
            _hasSelection = false;
            _selection = new Int32Rect(0, 0, 0, 0);
            _hint.Visibility = Visibility.Collapsed;
            _toolbar.Visibility = Visibility.Collapsed;
            ResetStatus();
            Cursor = Cursors.Cross;
            UpdateSelectionVisual();
            UpdateInfoChip();
        }

        private void MovePointer(int px, int py)
        {
            px = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            py = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
            _cursorX = px; _cursorY = py;
            if (_dragging)
            {
                UpdateSelectionVisual();
                UpdateInfoChip();
                return;
            }
            if (_infoChip != null && !_hasSelection)
            {
                _infoChip.Visibility = Visibility.Visible;
                UpdateInfoChip();
            }
        }

        private void EndDrag(int px, int py)
        {
            px = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            py = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
            _cursorX = px; _cursorY = py;
            _dragging = false;
            int left = Math.Min(_anchorX, _cursorX), top = Math.Min(_anchorY, _cursorY);
            int w = Math.Max(0, Math.Max(_anchorX, _cursorX) - left);
            int h = Math.Max(0, Math.Max(_anchorY, _cursorY) - top);
            if (w >= 1 && h >= 1)
            {
                _selection = new Int32Rect(left, top, w, h);
                _hasSelection = true;
                _infoChip.Visibility = Visibility.Collapsed;
                _hint.Visibility = Visibility.Collapsed;
                Cursor = Cursors.Arrow;
                UpdateSelectionVisual();
                _toolbar.Visibility = Visibility.Visible;
                PositionToolbar();
                UpdateLayout();
            }
            else
            {
                _hasSelection = false;
                _selection = new Int32Rect(0, 0, 0, 0);
                Cursor = Cursors.Cross;
                UpdateSelectionVisual();
                _hint.Visibility = Visibility.Visible;
                PositionHint();
            }
        }

        public void DevPointerDown(int px, int py)
        {
            BeginDrag(px, py);
        }

        public void DevPointerMove(int px, int py)
        {
            MovePointer(px, py);
        }

        public void DevPointerUp(int px, int py)
        {
            EndDrag(px, py);
        }

        public bool DevClickButton(string name)
        {
            switch (name)
            {
                case "copy": _copyBtn.PerformClick(); return true;
                case "save": _saveBtn.PerformClick(); return true;
                case "quick-save": _quickBtn.PerformClick(); return true;
                case "cancel": _cancelBtn.PerformClick(); return true;
                default: return false;
            }
        }

        public void SetStatus(string text, bool isError)
        {
            if (_statusText == null) return;
            _statusIsError = isError;
            _statusMessage = text ?? "";
            if (_statusMessage.Length == 0) { _statusText.Text = _defaultStatus; _statusText.Foreground = _p.TextMuted; return; }
            _statusText.Text = _statusMessage;
            _statusText.Foreground = isError ? _p.DangerText : _p.SuccessText;
        }

        public void ResetStatus()
        {
            if (_statusText == null) return;
            _statusIsError = false;
            _statusMessage = "";
            _statusText.Text = _defaultStatus;
            _statusText.Foreground = _p.TextMuted;
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_closing) return;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                RaiseCancel();
            }
            else if (e.Key == Key.Enter)
            {
                if (_hasSelection) { e.Handled = true; RaiseCopy(); }
            }
            else if (e.Key == Key.C && ctrl)
            {
                if (_hasSelection) { e.Handled = true; RaiseCopy(); }
            }
            else if (e.Key == Key.S && ctrl)
            {
                if (_hasSelection)
                {
                    e.Handled = true;
                    if (shift) RaiseQuickSave(); else RaiseSave();
                }
            }
        }

        private void RaiseCopy() { if (!_closing && _hasSelection && !_dragging) { Action a = CopyRequested; if (a != null) a(); } }
        private void RaiseSave() { if (!_closing && _hasSelection && !_dragging) { Action a = SaveRequested; if (a != null) a(); } }
        private void RaiseQuickSave() { if (!_closing && _hasSelection && !_dragging) { Action a = QuickSaveRequested; if (a != null) a(); } }
        private void RaiseCancel() { if (!_closing) { Action a = CancelRequested; if (a != null) a(); } }

        public void CloseSilently()
        {
            _closing = true;
            try { Close(); } catch { }
        }
    }
}
