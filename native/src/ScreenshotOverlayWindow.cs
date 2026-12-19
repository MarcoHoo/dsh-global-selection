// ScreenshotOverlayWindow.cs - M2 full-virtual-screen screenshot editor:
// 8-handle selection, Snipaste-style icon toolbar + contextual style panel and annotations.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DshGlobalSelection
{
    internal enum ScreenshotHandle { None, NW, N, NE, E, SE, S, SW, W }

    internal sealed class ScreenshotOverlayWindow : Window
    {
        public event Action CopyRequested;
        public event Action SaveRequested;
        public event Action QuickSaveRequested;
        public event Action CancelRequested;

        private enum Gesture { None, Select, Move, Resize, Annotate }

        private static readonly Color SnipBlue = Color.FromRgb(0x20, 0x80, 0xF0);
        private static readonly Color SnipBg = Color.FromRgb(0xF2, 0xF2, 0xF2);
        private static readonly Color SnipIcon = Color.FromRgb(0x32, 0x32, 0x32);
        private static readonly Color SnipDisabled = Color.FromRgb(0x9A, 0x9A, 0x9A);
        private static readonly Color[] Swatches = new Color[]
        {
            C(0x000000), C(0x808080), C(0x7F0000), C(0xFF0000), C(0xFF8000), C(0xFFFF00), C(0x00C000), C(0x00B0F0), C(0x0060C0), C(0x8000C0),
            C(0xFFFFFF), C(0xC0C0C0), C(0xC09060), C(0xFFC0CB), C(0xFFD966), C(0xFFCC99), C(0xC6E0B4), C(0xB4D6E8), C(0xBDD7EE), C(0xD9C3E6)
        };
        private const int MinWidthPx = 1;
        private const int MaxWidthPx = 24;
        private const int WidthStepPx = 1;
        private const int DefaultWidthPx = 4;

        private readonly BitmapSource _snapshot;
        private readonly Native.RECT _bounds;
        private readonly Palette _p;
        private readonly bool _autoCopy;
        private readonly double _dpiScale;
        private readonly Grid _root = new Grid();
        private readonly Image _fullImage = new Image();
        private readonly Image _brightImage = new Image();
        private readonly Rectangle _dim = new Rectangle();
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
        private StackPanel _toolbarStack;
        private Border _stylePanel;
        private RectangleGeometry _brightClip;
        private readonly List<ScreenshotAnnotation> _annotations = new List<ScreenshotAnnotation>();
        private readonly Stack<ScreenshotAnnotation> _redo = new Stack<ScreenshotAnnotation>();
        private ScreenshotAnnotation _preview;
        private TextBox _textBox;
        private bool _textEditing;
        private Point _textAtPx;
        private const double TextFontDip = 16.0;
        private const double TextWrapDip = 240.0;

        private Gesture _gesture = Gesture.None;
        private ScreenshotHandle _handle = ScreenshotHandle.None;
        private bool _hasSelection;
        private bool _closing;
        private int _anchorX, _anchorY, _cursorX, _cursorY;
        private int _gestureStartX, _gestureStartY;
        private Int32Rect _gestureStartRect;
        private Int32Rect _selection;
        private ScreenshotTool _tool = ScreenshotTool.None;
        private ScreenshotTool _lastShapeTool = ScreenshotTool.Rectangle;
        private ScreenshotTool _lastLineTool = ScreenshotTool.Arrow;
        private Color _currentColor = Swatches[3];
        private int _strokeWidth = DefaultWidthPx;
        private bool _shapeFilled;
        private string _statusMessage = "";
        private bool _statusIsError;

        private static Color C(int rgb) { return Color.FromRgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF)); }
        private static SolidColorBrush Sb(Color c) { SolidColorBrush b = new SolidColorBrush(c); b.Freeze(); return b; }
        private static SolidColorBrush Sb(uint argb) { return Sb(Color.FromArgb((byte)(argb >> 24), (byte)((argb >> 16) & 0xFF), (byte)((argb >> 8) & 0xFF), (byte)(argb & 0xFF))); }
        private static readonly Brush BlueBrush = Sb(SnipBlue);
        private static readonly Brush BgBrush = Sb(SnipBg);
        private static readonly Brush IconBrush = Sb(SnipIcon);
        private static readonly Brush DisabledBrush = Sb(SnipDisabled);
        private static readonly Brush WhiteBrush = Sb(Colors.White);
        private static readonly Brush HoverBrush = Sb(0xFFE1E1E1);
        private static readonly Brush SepBrush = Sb(0xFFC8C8C8);
        private static readonly Brush ChipBg = Sb(0xE60B0B0B);
        private static readonly Brush ChipBorder = Sb(0x66FFFFFF);
        private static readonly Brush NeutralBorder = Sb(0xFFB5B5B5);
        private static readonly Brush SubBg = Sb(0xFFF8F8F8);
        private static readonly Brush ToastErr = Sb(0xFFFF9A9A);
        private static readonly Brush ToastOk = Sb(0xFFFFFFFF);

        public ScreenshotOverlayWindow(BitmapSource snapshot, Native.RECT bounds, Palette palette, bool autoCopy)
        {
            _snapshot = snapshot;
            _bounds = bounds;
            _p = palette;
            _autoCopy = autoCopy;
            _dpiScale = 1.0;
            try
            {
                Native.RECT work, mon; uint dpi;
                if (Native.TryGetWorkArea(new Native.POINT(bounds.Left + 1, bounds.Top + 1), out work, out mon, out dpi) && dpi >= 48) _dpiScale = dpi / 96.0;
            }
            catch { }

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
            Left = bounds.Left / _dpiScale;
            Top = bounds.Top / _dpiScale;
            Width = bounds.Width / _dpiScale;
            Height = bounds.Height / _dpiScale;

            BuildVisualTree();
            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            SizeChanged += delegate { OnRootSizeChanged(); };
            PreviewKeyDown += OnPreviewKeyDown;
            PreviewMouseWheel += OnPreviewMouseWheel;
            Closed += delegate { _closing = true; _textEditing = false; };
        }

        // ------------------------------------------------------------------
        // public state (also used by the controller/dev hooks)
        // ------------------------------------------------------------------
        public IntPtr Hwnd { get { try { return new WindowInteropHelper(this).Handle; } catch { return IntPtr.Zero; } } }
        public bool HasSelection { get { return _hasSelection; } }
        public bool IsDragging { get { return _gesture != Gesture.None; } }
        public Int32Rect SelectionPx { get { return _selection; } }
        public bool ToolbarVisible { get { return _toolbarStack != null && _toolbarStack.Visibility == Visibility.Visible && _hasSelection; } }
        public bool StylePanelVisible { get { return _stylePanel != null && _stylePanel.Visibility == Visibility.Visible; } }
        public string StatusText { get { return _statusMessage; } }
        public bool StatusIsError { get { return _statusIsError; } }
        public string HintText { get { return _hint != null && _hint.Visibility == Visibility.Visible && _hintText != null ? _hintText.Text : ""; } }
        public string InfoText { get { return _infoChip != null && _infoChip.Visibility == Visibility.Visible && _infoText != null ? _infoText.Text : ""; } }
        public string ToolName { get { return _tool.ToString(); } }
        public int AnnotationCount { get { return _annotations.Count; } }
        public int RedoCount { get { return _redo.Count; } }
        public bool CanUndo { get { return _annotations.Count > 0; } }
        public bool CanRedo { get { return _redo.Count > 0; } }
        public int HandleCount { get { return _hasSelection ? 8 : 0; } }
        public double ToolbarWidthDip { get { return _toolbarStack != null && _toolbarStack.ActualWidth > 1 ? _toolbarStack.ActualWidth : 0; } }
        public double ToolbarHeightDip { get { return _toolbarStack != null && _toolbarStack.ActualHeight > 1 ? _toolbarStack.ActualHeight : 0; } }
        public double PxPerDip { get { double w = RootW; return w > 1 ? _snapshot.PixelWidth / w : 1.0; } }

        public string Phase
        {
            get
            {
                switch (_gesture)
                {
                    case Gesture.Select: return "dragging";
                    case Gesture.Resize: return "resizing";
                    case Gesture.Move: return "moving";
                    case Gesture.Annotate: return "drawing";
                }
                return _hasSelection ? "selected" : "idle";
            }
        }

        public List<ScreenshotAnnotation> GetAnnotationsCopy()
        {
            return new List<ScreenshotAnnotation>(_annotations);
        }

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

            _annotationLayer = new ScreenshotAnnotationLayer();
            _annotationLayer.Annotations = _annotations;
            _annotationLayer.PixelWidth = _snapshot.PixelWidth;
            _annotationLayer.PixelHeight = _snapshot.PixelHeight;
            Panel.SetZIndex(_annotationLayer, 3);
            _root.Children.Add(_annotationLayer);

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
            _hintText = Ui.Text("拖动鼠标框选截图区域  ·  右键 / Esc 取消", 12.5, FontWeights.Medium, WhiteBrush);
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
            _layer.Children.Add(_toolbarStack);

            _root.MouseLeftButtonDown += OnRootMouseLeftDown;
            _root.MouseMove += OnRootMouseMove;
            _root.MouseLeftButtonUp += OnRootMouseLeftUp;
            _root.MouseRightButtonDown += OnRootMouseRightDown;
            _root.LostMouseCapture += OnLostMouseCapture;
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

        private double RootW { get { return _root.ActualWidth > 1 ? _root.ActualWidth : Math.Max(1.0, Width); } }
        private double RootH { get { return _root.ActualHeight > 1 ? _root.ActualHeight : Math.Max(1.0, Height); } }

        private Rect RectDip(int x, int y, int w, int h)
        {
            return new Rect(x * RootW / _snapshot.PixelWidth, y * RootH / _snapshot.PixelHeight,
                w * RootW / _snapshot.PixelWidth, h * RootH / _snapshot.PixelHeight);
        }
        private Rect RectDip(Int32Rect r) { return RectDip(r.X, r.Y, r.Width, r.Height); }

        private void OnRootSizeChanged()
        {
            if (_root == null || _root.ActualWidth <= 1 || _root.ActualHeight <= 1) return;
            PositionHint();
            PositionToast();
            UpdateSelectionVisual();
            if (ToolbarVisible) PositionToolbar();
        }

        // ------------------------------------------------------------------
        // toolbar (Snipaste-style main bar + contextual style panel)
        // ------------------------------------------------------------------
        private void RebuildToolbar()
        {
            if (_toolbarStack == null) return;
            _toolbarStack.Children.Clear();
            _stylePanel = null;
            if (!_hasSelection)
            {
                _toolbarStack.Visibility = Visibility.Collapsed;
                return;
            }
            _toolbarStack.Visibility = Visibility.Visible;
            _toolbarStack.Children.Add(BuildMainToolbar());
            if (_tool != ScreenshotTool.None && _tool != ScreenshotTool.Mosaic && _tool != ScreenshotTool.Eraser)
            {
                _stylePanel = BuildStylePanel();
                _toolbarStack.Children.Add(_stylePanel);
            }
            _toolbarStack.UpdateLayout();
            PositionToolbar();
        }

        private Border MakeToolButton(string icon, bool active, bool enabled, string tooltip, Action onClick)
        {
            Border b = new Border();
            b.Width = 31.5;
            b.Height = 31;
            b.Background = active ? BlueBrush : Brushes.Transparent;
            b.ToolTip = tooltip;
            b.SnapsToDevicePixels = true;
            b.Cursor = enabled ? Cursors.Hand : Cursors.Arrow;
            b.Child = ScreenshotToolbarIcons.Make(icon, enabled ? (active ? WhiteBrush : IconBrush) : DisabledBrush, 18);
            if (!enabled)
            {
                b.Opacity = 0.40;
                return b;
            }
            if (!active)
            {
                b.MouseEnter += delegate { if (b.Background == Brushes.Transparent) b.Background = HoverBrush; };
                b.MouseLeave += delegate { if (b.Background == HoverBrush) b.Background = Brushes.Transparent; };
            }
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                CommitActiveText();
                onClick();
            };
            return b;
        }

        private Border MakeSep()
        {
            Border s = new Border();
            s.Width = 1;
            s.Height = 18;
            s.Background = SepBrush;
            s.Margin = new Thickness(3, 0, 3, 0);
            s.VerticalAlignment = VerticalAlignment.Center;
            return s;
        }

        private Border BuildMainToolbar()
        {
            Border bar = new Border();
            bar.Background = BgBrush;
            bar.BorderBrush = BlueBrush;
            bar.BorderThickness = new Thickness(1);
            bar.Height = 33;
            bar.Padding = new Thickness(2, 0, 2, 0);
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            bar.SnapsToDevicePixels = true;
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.VerticalAlignment = VerticalAlignment.Center;
            bool shapeOn = _tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse;
            bool arrowOn = _tool == ScreenshotTool.Arrow || _tool == ScreenshotTool.Line;
            row.Children.Add(MakeToolButton("shape", shapeOn, true, "形状：矩形 / 椭圆（Tab 切换）", delegate { ActivateToolGroup("shape"); }));
            row.Children.Add(MakeToolButton("arrow", arrowOn, true, "箭头 / 直线（Tab 切换）", delegate { ActivateToolGroup("arrow"); }));
            row.Children.Add(MakeToolButton("pencil", _tool == ScreenshotTool.Pencil, true, "铅笔（B）", delegate { ActivateToolGroup("pencil"); }));
            row.Children.Add(MakeToolButton("marker", _tool == ScreenshotTool.Marker, true, "马克笔", delegate { ActivateToolGroup("marker"); }));
            row.Children.Add(MakeToolButton("mosaic", false, false, "马赛克 · 将在 M4 提供", null));
            row.Children.Add(MakeToolButton("text", _tool == ScreenshotTool.Text, true, "文字（T）", delegate { ActivateToolGroup("text"); }));
            row.Children.Add(MakeToolButton("eraser", false, false, "橡皮擦 · 将在 M4 提供", null));
            row.Children.Add(MakeSep());
            row.Children.Add(MakeToolButton("undo", false, CanUndo, "撤销（Ctrl+Z）", delegate { Undo(); }));
            row.Children.Add(MakeToolButton("redo", false, CanRedo, "重做（Ctrl+Y）", delegate { Redo(); }));
            row.Children.Add(MakeSep());
            row.Children.Add(MakeToolButton("close", false, true, "取消截图（Esc）", delegate { RaiseCancel(); }));
            row.Children.Add(MakeToolButton("pin", false, false, "贴图 · 将在 M3 提供", null));
            row.Children.Add(MakeToolButton("save", false, true, "保存为 PNG（Ctrl+S；Shift 点击 = 快速保存）", delegate { if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) RaiseQuickSave(); else RaiseSave(); }));
            row.Children.Add(MakeToolButton("copy", false, true, "复制到剪贴板（Enter / Ctrl+C）", delegate { RaiseCopy(); }));
            bar.Child = row;
            return bar;
        }

        private Border MakeStyleChoice(string icon, bool active, string tooltip, Action onClick)
        {
            Border b = new Border();
            b.Width = 31.5; b.Height = 31;
            b.Background = active ? BlueBrush : Brushes.Transparent;
            b.Cursor = Cursors.Hand;
            b.ToolTip = tooltip;
            b.SnapsToDevicePixels = true;
            b.Child = ScreenshotToolbarIcons.Make(icon, active ? WhiteBrush : IconBrush, 17);
            if (!active)
            {
                b.MouseEnter += delegate { if (b.Background == Brushes.Transparent) b.Background = HoverBrush; };
                b.MouseLeave += delegate { if (b.Background == HoverBrush) b.Background = Brushes.Transparent; };
            }
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true; CommitActiveText(); onClick();
            };
            return b;
        }

        private Border BuildStylePanel()
        {
            Border panel = new Border();
            panel.Background = BgBrush;
            panel.BorderBrush = BlueBrush;
            panel.BorderThickness = new Thickness(1);
            panel.Height = 33;
            panel.Margin = new Thickness(0, 4, 0, 0);
            panel.HorizontalAlignment = HorizontalAlignment.Left;
            panel.SnapsToDevicePixels = true;
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.VerticalAlignment = VerticalAlignment.Center;

            // In Snipaste the stroke-width tile and the solid-fill tile are mutually exclusive:
            // when a shape is filled, the thickness tile is NOT selected (white with a dark dot);
            // clicking it returns to outline mode. Other tools always keep thickness selected.
            bool thicknessActive = !((_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse) && _shapeFilled);
            Border thick = new Border();
            thick.Width = 33; thick.Height = 31;
            thick.Background = thicknessActive ? BlueBrush : Brushes.Transparent;
            thick.Cursor = Cursors.Hand;
            thick.ToolTip = thicknessActive
                ? ("笔画粗细：" + _strokeWidth + " px（1–" + MaxWidthPx + " px，步进 1 px；滚轮 / 点击 / 1·2 / [·] 调整）")
                : ("当前为实心填充，点击切换回描边/笔画粗细模式");
            Canvas dotCanvas = new Canvas();
            double dot = 3.0 + (_strokeWidth - MinWidthPx) * (8.0 / (MaxWidthPx - MinWidthPx));
            Ellipse dotEl = new Ellipse();
            dotEl.Width = dot; dotEl.Height = dot; dotEl.Fill = thicknessActive ? WhiteBrush : IconBrush;
            Canvas.SetLeft(dotEl, (33 - dot) / 2.0);
            Canvas.SetTop(dotEl, (31 - dot) / 2.0);
            dotCanvas.Children.Add(dotEl);
            thick.Child = dotCanvas;
            thick.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true; CommitActiveText();
                if ((_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse) && _shapeFilled)
                {
                    _shapeFilled = false;
                    Log.Info("screenshot: shape fill=False (thickness selected)");
                    SetStatus("形状填充：空心", false);
                    RebuildToolbar();
                }
                else CycleWidth(1);
            };
            thick.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true; CommitActiveText();
                if ((_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse) && _shapeFilled) return; // fill is a separate style; no thickness adjustment while selected
                CycleWidth(e.Delta > 0 ? 1 : -1);
            };
            row.Children.Add(thick);

            if (_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse)
            {
                row.Children.Add(MakeStyleChoice("fill-shape", _shapeFilled, _shapeFilled ? "实心填充：开（点击切换）" : "实心填充：关（点击切换）", delegate { ToggleShapeFill(); }));
                row.Children.Add(MakeSep());
                row.Children.Add(MakeStyleChoice("rectangle", _tool == ScreenshotTool.Rectangle, "矩形（Tab 切换）", delegate { SetTool(ScreenshotTool.Rectangle); }));
                row.Children.Add(MakeStyleChoice("ellipse", _tool == ScreenshotTool.Ellipse, "椭圆（Tab 切换）", delegate { SetTool(ScreenshotTool.Ellipse); }));
                row.Children.Add(MakeSep());
            }
            else if (_tool == ScreenshotTool.Arrow || _tool == ScreenshotTool.Line)
            {
                row.Children.Add(MakeSep());
                row.Children.Add(MakeStyleChoice("arrow", _tool == ScreenshotTool.Arrow, "箭头（Tab 切换）", delegate { SetTool(ScreenshotTool.Arrow); }));
                row.Children.Add(MakeStyleChoice("line", _tool == ScreenshotTool.Line, "直线（Tab 切换）", delegate { SetTool(ScreenshotTool.Line); }));
                row.Children.Add(MakeSep());
            }
            else
            {
                row.Children.Add(MakeSep());
            }

            Border current = new Border();
            current.Width = 30; current.Height = 26;
            current.Background = Sb(_currentColor);
            current.BorderBrush = Sb(0xFF8A8A8A);
            current.BorderThickness = new Thickness(1);
            current.Margin = new Thickness(2, 0, 4, 0);
            current.VerticalAlignment = VerticalAlignment.Center;
            current.ToolTip = "当前颜色" + (IsInSwatches(_currentColor) ? "" : " · 自定义（后续可调）");
            row.Children.Add(current);

            UniformGrid grid = new UniformGrid();
            grid.Rows = 2; grid.Columns = 10;
            grid.Width = 152; grid.Height = 31;
            grid.VerticalAlignment = VerticalAlignment.Center;
            for (int i = 0; i < Swatches.Length; i++)
            {
                Color col = Swatches[i];
                Border sb = new Border();
                sb.Background = Sb(col);
                sb.Margin = new Thickness(1.4, 1.3, 1.4, 1.3);
                sb.Cursor = Cursors.Hand;
                sb.ToolTip = HexOf(col);
                bool selectedSwatch = SameColor(col, _currentColor);
                sb.BorderBrush = selectedSwatch ? BlueBrush : Sb(0xFF9A9A9A);
                sb.BorderThickness = new Thickness(selectedSwatch ? 1.6 : 0.5);
                sb.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; CommitActiveText(); SetColor(col); };
                grid.Children.Add(sb);
            }
            row.Children.Add(grid);
            panel.Child = row;
            return panel;
        }

        private static bool SameColor(Color a, Color b) { return a.R == b.R && a.G == b.G && a.B == b.B; }
        private static bool IsInSwatches(Color c)
        {
            for (int i = 0; i < Swatches.Length; i++) if (SameColor(Swatches[i], c)) return true;
            return false;
        }
        private static string HexOf(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        private void ActivateToolGroup(string group)
        {
            ScreenshotTool next = ScreenshotTool.None;
            if (group == "shape") next = (_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse) ? ScreenshotTool.None : _lastShapeTool;
            else if (group == "arrow") next = (_tool == ScreenshotTool.Arrow || _tool == ScreenshotTool.Line) ? ScreenshotTool.None : _lastLineTool;
            else if (group == "pencil") next = _tool == ScreenshotTool.Pencil ? ScreenshotTool.None : ScreenshotTool.Pencil;
            else if (group == "marker") next = _tool == ScreenshotTool.Marker ? ScreenshotTool.None : ScreenshotTool.Marker;
            else if (group == "text") next = _tool == ScreenshotTool.Text ? ScreenshotTool.None : ScreenshotTool.Text;
            SetTool(next);
        }

        private void SetTool(ScreenshotTool t)
        {
            if (t == ScreenshotTool.Rectangle || t == ScreenshotTool.Ellipse) _lastShapeTool = t;
            if (t == ScreenshotTool.Arrow || t == ScreenshotTool.Line) _lastLineTool = t;
            _tool = t;
            Log.Info("screenshot: tool " + _tool);
            ResetStatus();
            RebuildToolbar();
            UpdateHoverCursor(_cursorX, _cursorY);
        }

        private bool ToggleVariant()
        {
            if (_tool == ScreenshotTool.Rectangle) { _tool = ScreenshotTool.Ellipse; _lastShapeTool = _tool; RebuildToolbar(); return true; }
            if (_tool == ScreenshotTool.Ellipse) { _tool = ScreenshotTool.Rectangle; _lastShapeTool = _tool; RebuildToolbar(); return true; }
            if (_tool == ScreenshotTool.Arrow) { _tool = ScreenshotTool.Line; _lastLineTool = _tool; RebuildToolbar(); return true; }
            if (_tool == ScreenshotTool.Line) { _tool = ScreenshotTool.Arrow; _lastLineTool = _tool; RebuildToolbar(); return true; }
            return false;
        }

        private void CycleWidth(int delta)
        {
            int next = _strokeWidth + delta * WidthStepPx;
            if (next > MaxWidthPx) next = MaxWidthPx;
            if (next < MinWidthPx) next = MinWidthPx;
            if (next == _strokeWidth)
            {
                SetStatus("笔画粗细：" + _strokeWidth + " px（范围 " + MinWidthPx + "–" + MaxWidthPx + " px）", false);
                return;
            }
            _strokeWidth = next;
            Log.Info("screenshot: width " + _strokeWidth + "px");
            SetStatus("笔画粗细：" + _strokeWidth + " px", false);
            RebuildToolbar();
        }

        private void SetColor(Color c) { _currentColor = c; ResetStatus(); RebuildToolbar(); }

        private void ToggleShapeFill()
        {
            _shapeFilled = !_shapeFilled;
            Log.Info("screenshot: shape fill=" + _shapeFilled);
            SetStatus(_shapeFilled ? "形状填充：实心" : "形状填充：空心", false);
            RebuildToolbar();
        }

        private void Undo()
        {
            if (_annotations.Count == 0) return;
            ScreenshotAnnotation last = _annotations[_annotations.Count - 1];
            _annotations.RemoveAt(_annotations.Count - 1);
            _redo.Push(last);
            Log.Info("screenshot: undo total=" + _annotations.Count + " redo=" + _redo.Count);
            _annotationLayer.InvalidateVisual();
            ResetStatus();
            RebuildToolbar();
        }

        private void Redo()
        {
            if (_redo.Count == 0) return;
            ScreenshotAnnotation a = _redo.Pop();
            _annotations.Add(a);
            Log.Info("screenshot: redo total=" + _annotations.Count + " redo=" + _redo.Count);
            _annotationLayer.InvalidateVisual();
            ResetStatus();
            RebuildToolbar();
        }

        private void ClearAllAnnotations()
        {
            if (_annotations.Count == 0) return;
            _annotations.Clear();
            _redo.Clear();
            _preview = null;
            _annotationLayer.Preview = null;
            _annotationLayer.InvalidateVisual();
            Log.Info("screenshot: annotations cleared");
            ResetStatus();
            RebuildToolbar();
        }

        private void PositionToolbar()
        {
            if (_toolbarStack == null || !_hasSelection) return;
            if (_toolbarStack.Visibility != Visibility.Visible) return;
            _toolbarStack.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double tw = _toolbarStack.DesiredSize.Width, th = _toolbarStack.DesiredSize.Height;
            if (tw < 1 || th < 1) return;
            Rect sel = RectDip(_selection);
            double gap = 5;
            double x = sel.Right - tw;
            double y = sel.Bottom + gap;
            if (y + th > RootH - 4) y = sel.Top - th - gap;
            if (y < 4) y = Math.Max(12, Math.Min(sel.Bottom + gap, RootH - th - 4));
            x = Math.Max(4, Math.Min(x, Math.Max(4, RootW - tw - 4)));
            y = Math.Max(4, Math.Min(y, Math.Max(4, RootH - th - 4)));
            Canvas.SetLeft(_toolbarStack, x);
            Canvas.SetTop(_toolbarStack, y);
        }

        // ------------------------------------------------------------------
        // selection visuals, handles and measurement label
        // ------------------------------------------------------------------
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
            _toast.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(_toast, Math.Max(8, (RootW - _toast.DesiredSize.Width) / 2));
            Canvas.SetTop(_toast, 26);
        }

        private bool CurrentRect(out int x, out int y, out int w, out int h)
        {
            x = y = w = h = 0;
            if (_hasSelection) { x = _selection.X; y = _selection.Y; w = _selection.Width; h = _selection.Height; return w > 0 && h > 0; }
            if (_gesture == Gesture.Select)
            {
                x = Math.Min(_anchorX, _cursorX); y = Math.Min(_anchorY, _cursorY);
                w = Math.Abs(_cursorX - _anchorX); h = Math.Abs(_cursorY - _anchorY);
                return w > 0 && h > 0;
            }
            return false;
        }

        private void UpdateSelectionVisual()
        {
            int x, y, w, h;
            bool show = CurrentRect(out x, out y, out w, out h);
            if (!show)
            {
                _brightImage.Visibility = Visibility.Collapsed;
                _outline.Visibility = Visibility.Collapsed;
                for (int i = 0; i < 8; i++) _handleEls[i].Visibility = Visibility.Collapsed;
                _infoChip.Visibility = Visibility.Collapsed;
                _annotationLayer.HasSelection = false;
                _annotationLayer.SelectionPx = new Int32Rect(0, 0, 0, 0);
                _annotationLayer.InvalidateVisual();
                return;
            }
            Rect rd = RectDip(x, y, w, h);
            if (rd.Width < 0.5 || rd.Height < 0.5)
            {
                _brightImage.Visibility = Visibility.Collapsed; _outline.Visibility = Visibility.Collapsed; _infoChip.Visibility = Visibility.Collapsed;
                _annotationLayer.HasSelection = false; _annotationLayer.SelectionPx = new Int32Rect(0, 0, 0, 0);
                _annotationLayer.InvalidateVisual();
                return;
            }
            _brightClip.Rect = rd;
            _annotationLayer.HasSelection = true;
            _annotationLayer.SelectionPx = new Int32Rect(x, y, w, h);
            _annotationLayer.InvalidateVisual();
            _brightImage.Visibility = Visibility.Visible;
            Canvas.SetLeft(_outline, rd.X); Canvas.SetTop(_outline, rd.Y);
            _outline.Width = rd.Width; _outline.Height = rd.Height;
            _outline.Visibility = Visibility.Visible;

            bool showHandles = _hasSelection;
            double[] cx = new double[] { rd.Left, rd.Left + rd.Width / 2.0, rd.Right, rd.Right, rd.Right, rd.Left + rd.Width / 2.0, rd.Left, rd.Left };
            double[] cy = new double[] { rd.Top, rd.Top, rd.Top, rd.Top + rd.Height / 2.0, rd.Bottom, rd.Bottom, rd.Bottom, rd.Top + rd.Height / 2.0 };
            for (int i = 0; i < 8; i++)
            {
                Ellipse e = _handleEls[i];
                if (showHandles)
                {
                    Canvas.SetLeft(e, cx[i] - 5); Canvas.SetTop(e, cy[i] - 5);
                    e.Visibility = Visibility.Visible;
                }
                else e.Visibility = Visibility.Collapsed;
            }

            _infoText.Text = w + " × " + h + " px";
            _infoChip.Visibility = Visibility.Visible;
            _infoChip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double iw = _infoChip.DesiredSize.Width, ih = _infoChip.DesiredSize.Height;
            double ix = rd.Left;
            double iy = rd.Top - ih - 5;
            if (iy < 4) iy = rd.Top + 5;
            if (ix + iw > RootW - 4) ix = RootW - iw - 4;
            Canvas.SetLeft(_infoChip, Math.Max(4, ix));
            Canvas.SetTop(_infoChip, Math.Max(4, iy));
        }

        // ------------------------------------------------------------------
        // hit-testing helpers
        // ------------------------------------------------------------------
        private ScreenshotHandle HitHandle(int px, int py)
        {
            if (!_hasSelection) return ScreenshotHandle.None;
            double radius = 10.0 * PxPerDip;
            double l = _selection.X, t = _selection.Y, r = l + _selection.Width, b = t + _selection.Height;
            double[] cx = new double[] { l, l + _selection.Width / 2.0, r, r, r, l + _selection.Width / 2.0, l, l };
            double[] cy = new double[] { t, t, t, t + _selection.Height / 2.0, b, b, b, t + _selection.Height / 2.0 };
            ScreenshotHandle[] ids = new ScreenshotHandle[] { ScreenshotHandle.NW, ScreenshotHandle.N, ScreenshotHandle.NE, ScreenshotHandle.E, ScreenshotHandle.SE, ScreenshotHandle.S, ScreenshotHandle.SW, ScreenshotHandle.W };
            double best = radius * radius; ScreenshotHandle hit = ScreenshotHandle.None;
            for (int i = 0; i < 8; i++)
            {
                double dx = px - cx[i], dy = py - cy[i]; double d = dx * dx + dy * dy;
                if (d <= best) { best = d; hit = ids[i]; }
            }
            return hit;
        }

        private static Cursor HandleCursor(ScreenshotHandle h)
        {
            switch (h)
            {
                case ScreenshotHandle.NW: case ScreenshotHandle.SE: return Cursors.SizeNWSE;
                case ScreenshotHandle.NE: case ScreenshotHandle.SW: return Cursors.SizeNESW;
                case ScreenshotHandle.N: case ScreenshotHandle.S: return Cursors.SizeNS;
                case ScreenshotHandle.E: case ScreenshotHandle.W: return Cursors.SizeWE;
            }
            return Cursors.Arrow;
        }

        private bool PointInSelection(int px, int py)
        {
            return _hasSelection && px >= _selection.X && py >= _selection.Y && px < _selection.X + _selection.Width && py < _selection.Y + _selection.Height;
        }

        private void UpdateHoverCursor(int px, int py)
        {
            if (_gesture != Gesture.None || _textEditing) return;
            ScreenshotHandle h = HitHandle(px, py);
            if (h != ScreenshotHandle.None) { Cursor = HandleCursor(h); return; }
            if (_hasSelection && _tool == ScreenshotTool.None && PointInSelection(px, py)) { Cursor = Cursors.SizeAll; return; }
            if (_tool != ScreenshotTool.None) { Cursor = Cursors.Cross; return; }
            Cursor = _hasSelection ? Cursors.Arrow : Cursors.Cross;
        }

        private bool IsInToolbar(object source)
        {
            DependencyObject d = source as DependencyObject;
            while (d != null)
            {
                if (ReferenceEquals(d, _toolbarStack)) return true;
                DependencyObject parent = null;
                try { parent = VisualTreeHelper.GetParent(d); } catch { }
                if (parent == null) { try { parent = LogicalTreeHelper.GetParent(d); } catch { } }
                d = parent;
            }
            return false;
        }

        private bool IsInTextBox(object source)
        {
            if (!_textEditing || _textBox == null) return false;
            DependencyObject d = source as DependencyObject;
            while (d != null)
            {
                if (ReferenceEquals(d, _textBox)) return true;
                DependencyObject parent = null;
                try { parent = VisualTreeHelper.GetParent(d); } catch { }
                if (parent == null) { try { parent = LogicalTreeHelper.GetParent(d); } catch { } }
                d = parent;
            }
            return false;
        }

        private void DipToPixel(Point pos, out int px, out int py)
        {
            double sx = _snapshot.PixelWidth / RootW, sy = _snapshot.PixelHeight / RootH;
            px = (int)Math.Round(pos.X * sx); py = (int)Math.Round(pos.Y * sy);
            px = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            py = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
        }

        // ------------------------------------------------------------------
        // mouse and keyboard input
        // ------------------------------------------------------------------
        private void OnRootMouseLeftDown(object sender, MouseButtonEventArgs e)
        {
            if (_closing) return;
            if (IsInToolbar(e.OriginalSource)) return;
            if (IsInTextBox(e.OriginalSource)) return;
            if (_textEditing) CommitActiveText();
            Point pos = e.GetPosition(_root);
            int px, py; DipToPixel(pos, out px, out py);
            bool accepted = HandlePointerDown(px, py);
            if (accepted && !_textEditing) { try { _root.CaptureMouse(); } catch { } }
            if (accepted) e.Handled = true;
        }

        private void OnRootMouseMove(object sender, MouseEventArgs e)
        {
            if (_closing || _textEditing) return;
            if (_gesture == Gesture.None && IsInToolbar(e.OriginalSource)) return;
            Point pos = e.GetPosition(_root);
            int px, py; DipToPixel(pos, out px, out py);
            HandlePointerMove(px, py);
        }

        private void OnRootMouseLeftUp(object sender, MouseButtonEventArgs e)
        {
            if (_closing || _gesture == Gesture.None) return;
            Point pos = e.GetPosition(_root);
            int px, py; DipToPixel(pos, out px, out py);
            HandlePointerUp(px, py);
            try { _root.ReleaseMouseCapture(); } catch { }
            e.Handled = true;
        }

        private void OnRootMouseRightDown(object sender, MouseButtonEventArgs e)
        {
            if (_closing) return;
            e.Handled = true;
            if (_textEditing) { CommitActiveText(); return; }
            if (_gesture == Gesture.Annotate)
            {
                HandlePointerUp(_cursorX, _cursorY);
                try { _root.ReleaseMouseCapture(); } catch { }
                return;
            }
            RaiseCancel();
        }

        private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_closing || _textEditing) return;
            if (IsInToolbar(e.OriginalSource)) return;
            if (_tool != ScreenshotTool.None && _tool != ScreenshotTool.Mosaic && _tool != ScreenshotTool.Eraser)
            {
                e.Handled = true;
                CycleWidth(e.Delta > 0 ? 1 : -1);
            }
        }

        private void OnLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_closing || _gesture == Gesture.None) return;
            if (_gesture == Gesture.Move || _gesture == Gesture.Resize) _selection = _gestureStartRect;
            else if (_gesture == Gesture.Annotate) { _preview = null; _annotationLayer.Preview = null; _annotationLayer.InvalidateVisual(); }
            _gesture = Gesture.None;
            UpdateSelectionVisual();
            if (_hasSelection) RebuildToolbar();
        }

        private bool HandlePointerDown(int px, int py)
        {
            ResetStatus();
            int cx = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            int cy = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
            _cursorX = cx; _cursorY = cy;
            if (_hasSelection)
            {
                ScreenshotHandle h = HitHandle(cx, cy);
                if (h != ScreenshotHandle.None)
                {
                    _gesture = Gesture.Resize; _handle = h;
                    _gestureStartX = cx; _gestureStartY = cy; _gestureStartRect = _selection;
                    return true;
                }
                if (_tool != ScreenshotTool.None && _tool != ScreenshotTool.Mosaic && _tool != ScreenshotTool.Eraser)
                {
                    if (_tool == ScreenshotTool.Text) { BeginTextEdit(cx, cy); return true; }
                    BeginAnnotation(cx, cy);
                    return true;
                }
                if (PointInSelection(cx, cy))
                {
                    _gesture = Gesture.Move; _gestureStartX = cx; _gestureStartY = cy; _gestureStartRect = _selection;
                    return true;
                }
            }
            _gesture = Gesture.Select;
            _anchorX = cx; _anchorY = cy; _cursorX = cx; _cursorY = cy;
            _hasSelection = false; _selection = new Int32Rect(0, 0, 0, 0);
            _hint.Visibility = Visibility.Collapsed;
            _toolbarStack.Visibility = Visibility.Collapsed;
            Cursor = Cursors.Cross;
            UpdateSelectionVisual();
            return true;
        }

        private void HandlePointerMove(int px, int py)
        {
            int cx = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            int cy = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
            _cursorX = cx; _cursorY = cy;
            if (_gesture == Gesture.Select) { UpdateSelectionVisual(); return; }
            if (_gesture == Gesture.Resize) { UpdateResize(cx, cy); return; }
            if (_gesture == Gesture.Move) { UpdateMove(cx, cy); return; }
            if (_gesture == Gesture.Annotate) { UpdateAnnotationPreview(cx, cy); return; }
            UpdateHoverCursor(cx, cy);
        }

        private void HandlePointerUp(int px, int py)
        {
            if (_gesture == Gesture.None) return;
            int cx = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            int cy = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
            _cursorX = cx; _cursorY = cy;
            if (_gesture == Gesture.Select)
            {
                _gesture = Gesture.None;
                int x = Math.Min(_anchorX, _cursorX), y = Math.Min(_anchorY, _cursorY);
                int w = Math.Abs(_cursorX - _anchorX), h = Math.Abs(_cursorY - _anchorY);
                if (w >= 1 && h >= 1)
                {
                    _selection = new Int32Rect(x, y, w, h); _hasSelection = true;
                    Log.Info("screenshot: selection set " + w + "x" + h + " at " + x + "," + y);
                    UpdateSelectionVisual(); RebuildToolbar();
                }
                else { _hasSelection = false; _selection = new Int32Rect(0, 0, 0, 0); _hint.Visibility = Visibility.Visible; PositionHint(); UpdateSelectionVisual(); }
                UpdateHoverCursor(cx, cy);
                return;
            }
            if (_gesture == Gesture.Resize || _gesture == Gesture.Move)
            {
                _gesture = Gesture.None; _handle = ScreenshotHandle.None;
                Log.Info("screenshot: selection adjusted " + _selection.Width + "x" + _selection.Height + " at " + _selection.X + "," + _selection.Y);
                UpdateSelectionVisual(); if (ToolbarVisible) PositionToolbar();
                UpdateHoverCursor(cx, cy);
                return;
            }
            if (_gesture == Gesture.Annotate)
            {
                FinishAnnotationPreview(cx, cy);
                _gesture = Gesture.None;
                UpdateHoverCursor(cx, cy);
            }
        }

        private void UpdateResize(int px, int py)
        {
            int left = _gestureStartRect.X, top = _gestureStartRect.Y;
            int right = left + _gestureStartRect.Width, bottom = top + _gestureStartRect.Height;
            int dx = px - _gestureStartX, dy = py - _gestureStartY;
            int sw = _snapshot.PixelWidth, sh = _snapshot.PixelHeight;
            switch (_handle)
            {
                case ScreenshotHandle.NW: left = Clamp(left + dx, 0, right - 1); top = Clamp(top + dy, 0, bottom - 1); break;
                case ScreenshotHandle.N: top = Clamp(top + dy, 0, bottom - 1); break;
                case ScreenshotHandle.NE: right = Clamp(right + dx, left + 1, sw); top = Clamp(top + dy, 0, bottom - 1); break;
                case ScreenshotHandle.E: right = Clamp(right + dx, left + 1, sw); break;
                case ScreenshotHandle.SE: right = Clamp(right + dx, left + 1, sw); bottom = Clamp(bottom + dy, top + 1, sh); break;
                case ScreenshotHandle.S: bottom = Clamp(bottom + dy, top + 1, sh); break;
                case ScreenshotHandle.SW: left = Clamp(left + dx, 0, right - 1); bottom = Clamp(bottom + dy, top + 1, sh); break;
                case ScreenshotHandle.W: left = Clamp(left + dx, 0, right - 1); break;
            }
            _selection = new Int32Rect(left, top, right - left, bottom - top);
            UpdateSelectionVisual();
            if (ToolbarVisible) PositionToolbar();
        }

        private void UpdateMove(int px, int py)
        {
            int dx = px - _gestureStartX, dy = py - _gestureStartY;
            int nx = Clamp(_gestureStartRect.X + dx, 0, _snapshot.PixelWidth - _gestureStartRect.Width);
            int ny = Clamp(_gestureStartRect.Y + dy, 0, _snapshot.PixelHeight - _gestureStartRect.Height);
            _selection = new Int32Rect(nx, ny, _gestureStartRect.Width, _gestureStartRect.Height);
            UpdateSelectionVisual();
            if (ToolbarVisible) PositionToolbar();
        }

        private static int Clamp(int v, int lo, int hi) { if (v < lo) return lo; if (v > hi) return hi; return v; }

        // ------------------------------------------------------------------
        // annotation gestures
        // ------------------------------------------------------------------
        private void BeginAnnotation(int px, int py)
        {
            ScreenshotAnnotation a = new ScreenshotAnnotation();
            a.Kind = _tool; a.Color = _currentColor; a.WidthPx = _strokeWidth;
            a.X1 = a.X2 = px; a.Y1 = a.Y2 = py;
            if (_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse) a.Filled = _shapeFilled;
            a.Points.Add(new Point(px, py));
            _preview = a;
            _annotationLayer.Preview = a;
            _annotationLayer.InvalidateVisual();
            _gesture = Gesture.Annotate;
        }

        private void UpdateAnnotationPreview(int px, int py)
        {
            if (_preview == null) return;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (_preview.Kind == ScreenshotTool.Pencil || _preview.Kind == ScreenshotTool.Marker)
            {
                Point last = _preview.Points[_preview.Points.Count - 1];
                double dx = px - last.X, dy = py - last.Y;
                if (dx * dx + dy * dy >= 4.0) _preview.Points.Add(new Point(px, py));
            }
            else
            {
                double x2 = px, y2 = py;
                if (shift && (_preview.Kind == ScreenshotTool.Rectangle || _preview.Kind == ScreenshotTool.Ellipse))
                {
                    double dx = px - _preview.X1, dy = py - _preview.Y1;
                    double side = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    x2 = _preview.X1 + Math.Sign(dx) * side; y2 = _preview.Y1 + Math.Sign(dy) * side;
                }
                else if (shift && (_preview.Kind == ScreenshotTool.Arrow || _preview.Kind == ScreenshotTool.Line))
                {
                    double dx = px - _preview.X1, dy = py - _preview.Y1;
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    if (len > 0.5)
                    {
                        double ang = Math.Atan2(dy, dx);
                        double snapped = Math.Round(ang / (Math.PI / 4.0)) * (Math.PI / 4.0);
                        x2 = _preview.X1 + Math.Cos(snapped) * len; y2 = _preview.Y1 + Math.Sin(snapped) * len;
                    }
                }
                _preview.X2 = x2; _preview.Y2 = y2;
            }
            _annotationLayer.InvalidateVisual();
        }

        private void FinishAnnotationPreview(int px, int py)
        {
            if (_preview == null) return;
            ScreenshotAnnotation a = _preview;
            bool keep = false;
            if (a.Kind == ScreenshotTool.Pencil || a.Kind == ScreenshotTool.Marker)
            {
                Point last = a.Points[a.Points.Count - 1];
                double dx = px - last.X, dy = py - last.Y;
                if (dx * dx + dy * dy >= 4.0) a.Points.Add(new Point(px, py));
                keep = a.Points.Count >= 2;
            }
            else if (a.Kind == ScreenshotTool.Rectangle || a.Kind == ScreenshotTool.Ellipse)
            {
                a.X2 = px; a.Y2 = py;
                keep = Math.Abs(a.X2 - a.X1) >= 2.0 && Math.Abs(a.Y2 - a.Y1) >= 2.0;
            }
            else if (a.Kind == ScreenshotTool.Arrow || a.Kind == ScreenshotTool.Line)
            {
                a.X2 = px; a.Y2 = py;
                double dx = a.X2 - a.X1, dy = a.Y2 - a.Y1;
                keep = dx * dx + dy * dy >= 9.0;
            }
            _preview = null; _annotationLayer.Preview = null;
            if (keep)
            {
                _annotations.Add(a);
                Log.Info("screenshot: annotation added kind=" + a.Kind + " total=" + _annotations.Count);
                _redo.Clear();
                if (_annotations.Count > 100) _annotations.RemoveAt(0);
                _annotationLayer.InvalidateVisual();
                RebuildToolbar();
            }
            else _annotationLayer.InvalidateVisual();
        }

        // ------------------------------------------------------------------
        // inline text tool
        // ------------------------------------------------------------------
        private void BeginTextEdit(int px, int py)
        {
            if (_textEditing) CommitActiveText();
            _gesture = Gesture.None;
            _textEditing = true;
            _textAtPx = new Point(px, py);
            TextBox tb = new TextBox();
            tb.FontFamily = Ui.Font;
            tb.FontSize = TextFontDip;
            tb.FontWeight = FontWeights.Normal;
            tb.Foreground = Sb(_currentColor);
            tb.Background = Sb(0x22000000);
            tb.BorderBrush = BlueBrush;
            tb.BorderThickness = new Thickness(1);
            tb.Padding = new Thickness(4, 2, 4, 2);
            tb.Width = TextWrapDip;
            tb.MinHeight = 30;
            tb.MaxHeight = 360;
            tb.AcceptsReturn = true;
            tb.TextWrapping = TextWrapping.Wrap;
            tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            tb.TextChanged += delegate { AdjustTextHeight(tb); };
            double dipX = px * RootW / _snapshot.PixelWidth;
            double dipY = py * RootH / _snapshot.PixelHeight;
            dipX = Math.Max(4, Math.Min(dipX, RootW - TextWrapDip - 4));
            Canvas.SetLeft(tb, dipX); Canvas.SetTop(tb, Math.Min(dipY, RootH - 34));
            _textBox = tb;
            _layer.Children.Add(tb);
            try { tb.Focus(); Keyboard.Focus(tb); } catch { }
            Dispatcher.BeginInvoke(new Action(delegate { try { tb.Focus(); Keyboard.Focus(tb); } catch { } }), DispatcherPriority.Input);
        }

        private void AdjustTextHeight(TextBox tb)
        {
            try
            {
                int lines = Math.Max(1, tb.LineCount);
                double h = Math.Max(30.0, lines * (tb.FontSize * 1.45) + 10.0);
                tb.Height = Math.Min(360.0, h);
            }
            catch { }
        }

        private void CommitActiveText()
        {
            if (!_textEditing) return;
            TextBox tb = _textBox; _textBox = null; _textEditing = false;
            if (tb != null)
            {
                string text = tb.Text ?? "";
                if (text.Trim().Length > 0)
                {
                    ScreenshotAnnotation a = new ScreenshotAnnotation();
                    a.Kind = ScreenshotTool.Text; a.Text = text; a.X = _textAtPx.X; a.Y = _textAtPx.Y;
                    a.FontSizePx = TextFontDip * PxPerDip; a.WrapWidthPx = TextWrapDip * PxPerDip;
                    a.Color = _currentColor; a.WidthPx = _strokeWidth;
                    _annotations.Add(a); _redo.Clear();
                    Log.Info("screenshot: annotation added kind=" + a.Kind + " total=" + _annotations.Count);
                    if (_annotations.Count > 100) _annotations.RemoveAt(0);
                }
                try { _layer.Children.Remove(tb); } catch { }
            }
            _annotationLayer.InvalidateVisual();
            if (_hasSelection) RebuildToolbar();
            ActivateAndFocus();
        }

        private void CancelActiveText()
        {
            if (!_textEditing) return;
            TextBox tb = _textBox; _textBox = null; _textEditing = false;
            if (tb != null) { try { _layer.Children.Remove(tb); } catch { } }
            ActivateAndFocus();
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_closing) return;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (_textEditing)
            {
                if (e.Key == Key.Escape) { e.Handled = true; CancelActiveText(); }
                else if (e.Key == Key.Enter && ctrl) { e.Handled = true; CommitActiveText(); }
                return;
            }
            if (e.Key == Key.Escape) { e.Handled = true; RaiseCancel(); return; }
            if (e.Key == Key.Enter) { if (_hasSelection) { e.Handled = true; RaiseCopy(); } return; }
            if (e.Key == Key.C && ctrl) { if (_hasSelection) { e.Handled = true; RaiseCopy(); } return; }
            if (e.Key == Key.S && ctrl) { if (_hasSelection) { e.Handled = true; if (shift) RaiseQuickSave(); else RaiseSave(); } return; }
            if (e.Key == Key.Z && ctrl && !shift) { Undo(); e.Handled = true; return; }
            if (e.Key == Key.Z && ctrl && shift) { ClearAllAnnotations(); e.Handled = true; return; }
            if (e.Key == Key.Y && ctrl) { Redo(); e.Handled = true; return; }
            if (e.Key == Key.D1 || e.Key == Key.OemOpenBrackets) { CycleWidth(-1); e.Handled = true; return; }
            if (e.Key == Key.D2 || e.Key == Key.OemCloseBrackets) { CycleWidth(1); e.Handled = true; return; }
            if ((e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down) && _hasSelection)
            {
                NudgeSelection(e.Key, ctrl, shift);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Tab) { if (ToggleVariant()) e.Handled = true; return; }            if (!ctrl && !shift)
            {
                if (e.Key == Key.R) { SetTool(ScreenshotTool.Rectangle); e.Handled = true; }
                else if (e.Key == Key.A) { SetTool(ScreenshotTool.Arrow); e.Handled = true; }
                else if (e.Key == Key.B) { SetTool(ScreenshotTool.Pencil); e.Handled = true; }
                else if (e.Key == Key.T) { SetTool(ScreenshotTool.Text); e.Handled = true; }
                else if (e.Key == Key.M) { SetStatus("马赛克将在 M4 提供", false); e.Handled = true; }
                else if (e.Key == Key.E) { SetStatus("橡皮擦将在 M4 提供", false); e.Handled = true; }
            }
        }

        private void NudgeSelection(Key key, bool ctrl, bool shift)
        {
            if (!_hasSelection) return;
            int l = _selection.X, t = _selection.Y, r = l + _selection.Width, b = t + _selection.Height;
            int sw = _snapshot.PixelWidth, sh = _snapshot.PixelHeight;
            if (key == Key.Left) { if (ctrl) l = Math.Max(0, l - 1); else if (shift) l = Math.Min(r - 1, l + 1); else { int nx = Math.Max(0, l - 1); r = nx + (r - l); l = nx; } }
            else if (key == Key.Right) { if (ctrl) r = Math.Min(sw, r + 1); else if (shift) r = Math.Max(l + 1, r - 1); else { int nx = Math.Min(sw - (r - l), l + 1); r = nx + (r - l); l = nx; } }
            else if (key == Key.Up) { if (ctrl) t = Math.Max(0, t - 1); else if (shift) t = Math.Min(b - 1, t + 1); else { int ny = Math.Max(0, t - 1); b = ny + (b - t); t = ny; } }
            else if (key == Key.Down) { if (ctrl) b = Math.Min(sh, b + 1); else if (shift) b = Math.Max(t + 1, b - 1); else { int ny = Math.Min(sh - (b - t), t + 1); b = ny + (b - t); t = ny; } }
            if (r <= l || b <= t) return;
            _selection = new Int32Rect(l, t, r - l, b - t);
            Log.Info("screenshot: selection nudged " + _selection.Width + "x" + _selection.Height + " at " + l + "," + t);
            UpdateSelectionVisual(); if (ToolbarVisible) PositionToolbar();
        }

        // ------------------------------------------------------------------
        // status, request events and close
        // ------------------------------------------------------------------
        public void SetStatus(string text, bool isError)
        {
            _statusIsError = isError;
            _statusMessage = text ?? "";
            if (_toast == null) return;
            if (_statusMessage.Length == 0) { _toast.Visibility = Visibility.Collapsed; return; }
            _toastText.Text = _statusMessage;
            _toastText.Foreground = isError ? ToastErr : ToastOk;
            _toast.Visibility = Visibility.Visible;
            PositionToast();
        }

        public void ResetStatus()
        {
            _statusIsError = false; _statusMessage = "";
            if (_toast != null) _toast.Visibility = Visibility.Collapsed;
        }

        private void RaiseCopy() { if (!_closing && _hasSelection && _gesture == Gesture.None) { Action a = CopyRequested; if (a != null) a(); } }
        private void RaiseSave() { if (!_closing && _hasSelection && _gesture == Gesture.None) { Action a = SaveRequested; if (a != null) a(); } }
        private void RaiseQuickSave() { if (!_closing && _hasSelection && _gesture == Gesture.None) { Action a = QuickSaveRequested; if (a != null) a(); } }
        private void RaiseCancel() { if (!_closing) { Action a = CancelRequested; if (a != null) a(); } }

        public void CloseSilently()
        {
            _closing = true;
            try { _root.ReleaseMouseCapture(); } catch { }
            try { Close(); } catch { }
        }

        // ------------------------------------------------------------------
        // dev/test hooks
        // ------------------------------------------------------------------
        public void DevPointerDown(int px, int py) { HandlePointerDown(px, py); }
        public void DevPointerMove(int px, int py) { HandlePointerMove(px, py); }
        public void DevPointerUp(int px, int py) { HandlePointerUp(px, py); }

        public bool DevClickButton(string name)
        {
            switch (name)
            {
                case "copy": RaiseCopy(); return true;
                case "save": RaiseSave(); return true;
                case "quick-save": RaiseQuickSave(); return true;
                case "cancel": RaiseCancel(); return true;
                default: return false;
            }
        }

        public bool DevActivateTool(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n == "mosaic" || n == "eraser" || n == "pin") return false;
            if (n == "shape") { ActivateToolGroup("shape"); return true; }
            if (n == "arrow") { ActivateToolGroup("arrow"); return true; }
            if (n == "pencil") { ActivateToolGroup("pencil"); return true; }
            if (n == "marker") { ActivateToolGroup("marker"); return true; }
            if (n == "text") { ActivateToolGroup("text"); return true; }
            if (n == "rectangle") { SetTool(ScreenshotTool.Rectangle); return true; }
            if (n == "ellipse") { SetTool(ScreenshotTool.Ellipse); return true; }
            if (n == "line") { SetTool(ScreenshotTool.Line); return true; }
            if (n == "none") { SetTool(ScreenshotTool.None); return true; }
            return false;
        }

        public bool DevToggleVariant() { return ToggleVariant(); }
        public void DevToggleShapeFill() { ToggleShapeFill(); }
        public void DevUndo() { Undo(); }
        public void DevRedo() { Redo(); }
        public bool ShapeFilled { get { return _shapeFilled; } }
        public bool ThicknessSelected { get { return !((_tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse) && _shapeFilled); } }
        public void DevCycleWidth(int delta) { CycleWidth(delta); }
        public void DevWheel(int delta) { CycleWidth(delta > 0 ? 1 : -1); }
        public bool DevSetColorIndex(int i)
        {
            if (i < 0 || i >= Swatches.Length) return false;
            SetColor(Swatches[i]); return true;
        }
        public bool DevSetTextAndCommit(string text)
        {
            if (!_textEditing || _textBox == null) return false;
            _textBox.Text = text ?? "";
            CommitActiveText();
            return true;
        }
        public double CurrentWidthPx { get { return _strokeWidth; } }
        public string CurrentColorHex { get { return HexOf(_currentColor); } }
    }
}
