// ScreenshotOverlayWindow.cs - M2 full-virtual-screen screenshot editor:
// 8-handle selection, Snipaste-style icon toolbar + contextual style panel and annotations.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal enum ScreenshotHandle { None, NW, N, NE, E, SE, S, SW, W }

    internal sealed partial class ScreenshotOverlayWindow : Window
    {
        public event Action CopyRequested;
        public event Action PinRequested;
        public event Action SaveRequested;
        public event Action CancelRequested;

        private enum Gesture { None, Select, Move, Resize, Annotate, TextScale, TextRotate, TextMove, AnnotateResize, AnnotateMove }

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
        private const int DefaultWidthPx = 6;

        private readonly BitmapSource _snapshot;
        private readonly Native.RECT _bounds;
        private readonly Palette _p;
        private readonly bool _autoCopy;
        private readonly double _dpiScale;
        private readonly Grid _root = new Grid();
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
        private StackPanel _toolbarStack;
        private Border _stylePanel;
        private readonly List<ScreenshotAnnotation> _annotations = new List<ScreenshotAnnotation>();
        private readonly Stack<ScreenshotAnnotation> _redo = new Stack<ScreenshotAnnotation>();
        private ScreenshotAnnotation _preview;
        private readonly Border[] _annotationHandleEls = new Border[8];
        private ScreenshotAnnotation _annotationTransformStart;
        private int _annotationHandleIndex = -1;
        private ScreenshotAnnotation _editingExistingText;
        private int _editingExistingTextIndex = -1;
        private bool _undoShouldRestoreDeletion;
        private TextBox _textBox;
        private Canvas _textEditRoot;
        private Border _textEditBorder;
        private Border[] _textScaleHandles;
        private Border _textRotateHandle;
        private bool _textEditing;
        private Point _textAtPx;
        private const double DefaultTextFontSizePx = 30.0;
        // Persistent text style for the next/active text annotation (Snipaste text panel).
        private bool _textBold;
        private bool _textItalic;
        private bool _textStroke;
        private readonly string _initialTextFontFamily;
        private string _textFontFamily;
        private double _textFontSizePx; // physical snapshot px; dropdown and scaling use this value
        private double _initialTextFontSizePx = DefaultTextFontSizePx;
        private double _textBoxWidthPx; // current text box width in snapshot px (auto-grows with the longest line)
        private const double TextMinWidthDip = 40.0;
        private double _textAngleDeg;
        private double _textMeasuredHeightDip;
        private bool _textDefaultsReady;
        private ComboBox _textFontCombo;
        private ComboBox _textSizeCombo;
        private bool _textStyleBuilding;
        private List<string> _fontNames;
        // Text handle gesture state
        private double _textGestureStartFont;
        private double _textGestureCenterX, _textGestureCenterY;
        private double _textGestureStartDist = 1.0;
        private double _textGestureStartPointerAngle;
        private double _textGestureStartAngle;
        private double _textGestureStartX, _textGestureStartY;
        private double _textMoveStartX, _textMoveStartY;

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
        private ScreenshotTool _lastMosaicTool = ScreenshotTool.Mosaic;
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

        public ScreenshotOverlayWindow(BitmapSource snapshot, Native.RECT bounds, Palette palette, bool autoCopy,
            int initialStrokeWidth = DefaultWidthPx, double initialTextFontSizePx = DefaultTextFontSizePx,
            string initialTextFontFamily = null, RecordingQuality initialRecordingQuality = RecordingQuality.High,
            bool startInVideoMode = false)
        {
            _videoMode = startInVideoMode;
            _recordOptions = new RecordingOptions(initialRecordingQuality);
            _snapshot = snapshot;
            _bounds = bounds;
            _p = palette;
            _autoCopy = autoCopy;
            _strokeWidth = initialStrokeWidth < MinWidthPx ? MinWidthPx : (initialStrokeWidth > MaxWidthPx ? MaxWidthPx : initialStrokeWidth);
            _initialTextFontSizePx = initialTextFontSizePx < 6.0 ? 6.0 : (initialTextFontSizePx > 300.0 ? 300.0 : initialTextFontSizePx);
            _textFontSizePx = _initialTextFontSizePx;
            _dpiScale = 1.0;
            try
            {
                Native.RECT work, mon; uint dpi;
                if (Native.TryGetWorkArea(new Native.POINT(bounds.Left + 1, bounds.Top + 1), out work, out mon, out dpi) && dpi >= 48) _dpiScale = dpi / 96.0;
            }
            catch { }

            Title = "DSH " + UiText.T("groupScreenshot");
            WindowStyle = WindowStyle.None;
            // The frozen desktop already covers the whole HWND. Keep the dimming
            // inside WPF so a dual-4K drag never needs a layered window.
            AllowsTransparency = false;
            Background = Brushes.Black;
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

            _initialTextFontFamily = initialTextFontFamily;
            BuildVisualTree();
            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            SizeChanged += delegate { OnRootSizeChanged(); };
            PreviewKeyDown += OnPreviewKeyDown;
            PreviewMouseWheel += OnPreviewMouseWheel;
            Closed += delegate { _closing = true; CancelSelectionFrame(); _textEditing = false; };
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
            return new Rect(x * RootW / _snapshot.PixelWidth, y * RootH / _snapshot.PixelHeight,
                w * RootW / _snapshot.PixelWidth, h * RootH / _snapshot.PixelHeight);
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

        private void EnsureTextDefaults()
        {
            if (_textDefaultsReady || RootW <= 1) return;
            _textFontSizePx = _initialTextFontSizePx;
            _textBoxWidthPx = TextMinWidthDip * PxPerDip;
            _textDefaultsReady = true;
        }

        // Font enumeration belongs to the text editor, not Alt+Q.
        private string ResolveInitialFontFamily(string requested)
        {
            string wanted = (requested ?? "").Trim();
            if (wanted.Length > 0)
            {
                foreach (string name in GetFontNames())
                    if (string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase)) return name;
                Log.Info("screenshot: configured initial text font unavailable, using default: " + wanted);
            }
            return PickDefaultFontFamily();
        }

        private string PickDefaultFontFamily()
        {
            List<string> names = GetFontNames();
            foreach (string name in new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" })
                if (names.Contains(name)) return name;
            return names[0];
        }

        // ------------------------------------------------------------------
        // toolbar (Snipaste-style main bar + contextual style panel)
        // ------------------------------------------------------------------
        private void RebuildToolbar()
        {
            if (_toolbarStack == null) return;
            if (_stylePanel != null) _toolbarStack.Children.Remove(_stylePanel);
            _stylePanel = null;
            if (!_hasSelection)
            {
                _toolbarStack.Visibility = Visibility.Collapsed;
                return;
            }
            _toolbarStack.Visibility = Visibility.Visible;
            RebuildCommands();
            if (!_videoMode && _tool != ScreenshotTool.None)
            {
                _stylePanel = BuildStylePanel();
                Thickness margin = _stylePanel.Margin;
                margin.Left += CommandOffset;
                _stylePanel.Margin = margin;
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

        private StackPanel ScreenshotCommands()
        {
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.VerticalAlignment = VerticalAlignment.Center;
            bool shapeOn = _tool == ScreenshotTool.Rectangle || _tool == ScreenshotTool.Ellipse;
            bool arrowOn = _tool == ScreenshotTool.Arrow || _tool == ScreenshotTool.Line;
            row.Children.Add(MakeToolButton("shape", shapeOn, true, UiText.T("rectangle") + " / " + UiText.Shortcut("ellipse", "Tab"), delegate { ActivateToolGroup("shape"); }));
            row.Children.Add(MakeToolButton("arrow", arrowOn, true, UiText.T("arrow") + " / " + UiText.Shortcut("line", "Tab"), delegate { ActivateToolGroup("arrow"); }));
            row.Children.Add(MakeToolButton("pencil", _tool == ScreenshotTool.Pencil, true, UiText.Shortcut("pencil", "B"), delegate { ActivateToolGroup("pencil"); }));
            row.Children.Add(MakeToolButton("marker", _tool == ScreenshotTool.Marker, true, UiText.T("marker"), delegate { ActivateToolGroup("marker"); }));
            row.Children.Add(MakeToolButton("mosaic", _tool == ScreenshotTool.Mosaic || _tool == ScreenshotTool.Blur, true, UiText.T("mosaic") + " / " + UiText.Shortcut("blur", "Tab, M"), delegate { ActivateToolGroup("mosaic"); }));
            row.Children.Add(MakeToolButton("text", _tool == ScreenshotTool.Text, true, UiText.Shortcut("text", "T"), delegate { ActivateToolGroup("text"); }));
            row.Children.Add(MakeToolButton("eraser", _tool == ScreenshotTool.Eraser, true, UiText.Shortcut("eraser", "E"), delegate { ActivateToolGroup("eraser"); }));
            row.Children.Add(MakeSep());
            row.Children.Add(MakeToolButton("undo", false, CanUndo, UiText.Shortcut("undo", "Ctrl+Z"), delegate { Undo(); }));
            row.Children.Add(MakeToolButton("redo", false, CanRedo, UiText.Shortcut("redo", "Ctrl+Y"), delegate { Redo(); }));
            row.Children.Add(MakeSep());
            row.Children.Add(MakeToolButton("close", false, true, UiText.Shortcut("pinHistoryShortenCancel", "Esc"), delegate { RaiseCancel(); }));
            row.Children.Add(MakeToolButton("pin", false, true, UiText.Shortcut("pinImage", "Ctrl+T / MMB"), delegate { RaisePin(); }));
            row.Children.Add(MakeToolButton("save", false, true, UiText.Shortcut("saveScreenshot", "Ctrl+S"), delegate { RaiseSave(); }));
            row.Children.Add(MakeToolButton("copy", false, true, UiText.Shortcut("copy", "Enter / Ctrl+C"), delegate { RaiseCopy(); }));
            return row;
        }

        // ------------------------------------------------------------------
        // textured text style panel (B / I / outline, font family, font size, colour palette)
        // ------------------------------------------------------------------
        private List<string> GetFontNames()
        {
            if (_fontNames != null) return _fontNames;
            List<string> names = new List<string>();
            try { foreach (FontFamily ff in Fonts.SystemFontFamilies) names.Add(ff.Source); } catch { }
            names.Sort(StringComparer.CurrentCultureIgnoreCase);
            if (names.Count == 0) names.Add("Segoe UI");
            _fontNames = names;
            return names;
        }

        private static void StyleTextCombo(ComboBox c, double width)
        {
            c.Width = width;
            c.Height = 27;
            c.FontSize = 12.5;
            c.FontFamily = Ui.Font;
            c.VerticalAlignment = VerticalAlignment.Center;
            c.Margin = new Thickness(2, 0, 2, 0);
            c.BorderBrush = NeutralBorder;
            c.BorderThickness = new Thickness(1);
            c.Background = Brushes.White;
            c.MaxDropDownHeight = 300;
            c.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e) { if (!c.IsDropDownOpen) e.Handled = true; };
        }

        private Border MakeTextToggleButton(string label, bool active, string tooltip, Action onClick, bool bold, bool italic, string fontName)
        {
            Border b = new Border();
            b.Width = 31.5; b.Height = 31;
            b.Background = active ? BlueBrush : Brushes.Transparent;
            b.Cursor = Cursors.Hand; b.ToolTip = tooltip; b.SnapsToDevicePixels = true;
            TextBlock t = new TextBlock();
            t.Text = label; t.FontSize = 14.5;
            t.FontFamily = new FontFamily(fontName);
            t.FontWeight = bold ? FontWeights.Bold : FontWeights.Medium;
            t.FontStyle = italic ? FontStyles.Italic : FontStyles.Normal;
            t.Foreground = active ? WhiteBrush : IconBrush;
            t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
            b.Child = t;
            if (!active)
            {
                b.MouseEnter += delegate { if (b.Background == Brushes.Transparent) b.Background = HoverBrush; };
                b.MouseLeave += delegate { if (b.Background == HoverBrush) b.Background = Brushes.Transparent; };
            }
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; onClick(); };
            return b;
        }

        private Border BuildTextStylePanel()
        {
            _textStyleBuilding = true;
            Border panel = new Border();
            panel.Background = BgBrush; panel.BorderBrush = BlueBrush; panel.BorderThickness = new Thickness(1);
            panel.Height = 33; panel.Margin = new Thickness(0, 4, 0, 0);
            panel.HorizontalAlignment = HorizontalAlignment.Left; panel.SnapsToDevicePixels = true;
            StackPanel row = new StackPanel(); row.Orientation = Orientation.Horizontal; row.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(MakeTextToggleButton("B", _textBold, UiText.Shortcut("bold", "Ctrl+B"), delegate { ToggleTextBold(); }, true, false, "Segoe UI"));
            row.Children.Add(MakeTextToggleButton("I", _textItalic, UiText.Shortcut("italic", "Ctrl+I"), delegate { ToggleTextItalic(); }, false, true, "Georgia"));
            row.Children.Add(MakeTextToggleButton("A", _textStroke, UiText.T("outline"), delegate { ToggleTextStroke(); }, true, false, "Segoe UI"));
            row.Children.Add(MakeSep());

            ComboBox fontCombo = new ComboBox();
            StyleTextCombo(fontCombo, 168);
            fontCombo.ToolTip = UiText.T("font");
            fontCombo.IsTextSearchEnabled = true;
            fontCombo.ItemsSource = GetFontNames();
            object selectedFont = fontCombo.Items.Contains(TextFontFamily) ? (object)TextFontFamily : null;
            fontCombo.SelectedItem = selectedFont;
            if (fontCombo.SelectedItem == null)
            {
                string fallback = PickDefaultFontFamily();
                if (fontCombo.Items.Contains(fallback)) fontCombo.SelectedItem = fallback;
            }
            _textFontCombo = fontCombo;
            fontCombo.SelectionChanged += delegate(object s, SelectionChangedEventArgs e)
            {
                if (_textStyleBuilding) return;
                string fam = fontCombo.SelectedItem as string;
                if (!string.IsNullOrEmpty(fam)) SetTextFontFamily(fam);
            };
            row.Children.Add(fontCombo);
            row.Children.Add(MakeSep());

            ComboBox sizeCombo = new ComboBox();
            StyleTextCombo(sizeCombo, 50);
            sizeCombo.IsEditable = true;
            sizeCombo.IsTextSearchEnabled = false;
            sizeCombo.ToolTip = UiText.Shortcut("fontSize", "6–300 px");
            sizeCombo.ItemsSource = new string[] { "8", "9", "10", "11", "12", "14", "16", "18", "20", "24", "28", "32", "36", "40", "48", "56", "64", "72", "96" };
            sizeCombo.Text = FormatFontSize(_textFontSizePx);
            _textSizeCombo = sizeCombo;
            sizeCombo.SelectionChanged += delegate(object s, SelectionChangedEventArgs e)
            {
                if (_textStyleBuilding) return;
                string v = sizeCombo.SelectedItem as string;
                double n;
                if (v != null && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out n))
                {
                    SetTextFontSize(n); RefocusTextEditorSoft();
                    // With IsTextSearchEnabled=false, resetting SelectedIndex=-1 inside SelectionChanged
                    // leaves an editable ComboBox blank once the selection transaction returns (when no
                    // text editor is active to take focus). Re-apply the numeric text after it settles.
                    Dispatcher.BeginInvoke(new Action(SetTextSizeComboText), DispatcherPriority.Background);
                }
            };
            sizeCombo.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { e.Handled = true; CommitFontSizeEntry(true); }
            };
            sizeCombo.LostFocus += delegate { CommitFontSizeEntry(false); };
            row.Children.Add(sizeCombo);
            row.Children.Add(MakeSep());

            Border current = new Border();
            current.Width = 30; current.Height = 26;
            current.Background = Sb(_currentColor);
            current.BorderBrush = Sb(0xFF8A8A8A);
            current.BorderThickness = new Thickness(1);
            current.Margin = new Thickness(2, 0, 4, 0);
            current.VerticalAlignment = VerticalAlignment.Center;
            current.ToolTip = UiText.T("color") + (IsInSwatches(_currentColor) ? "" : " · " + UiText.T("custom"));
            row.Children.Add(current);

            UniformGrid grid = new UniformGrid();
            grid.Rows = 2; grid.Columns = 10; grid.Width = 152; grid.Height = 31;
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
                sb.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    // Colour changes apply live to the text being edited (no commit, unlike other tools).
                    SetColor(col);
                    if (_textEditing) { ApplyTextStyleToEditor(); RefocusTextEditorSoft(); }
                };
                grid.Children.Add(sb);
            }
            row.Children.Add(grid);
            panel.Child = row;
            _textStyleBuilding = false;
            return panel;
        }

        private static string FormatFontSize(double px)
        {
            double r = Math.Round(px, 1);
            if (Math.Abs(r - Math.Round(r)) < 0.05) return ((int)Math.Round(r)).ToString(CultureInfo.InvariantCulture);
            return r.ToString("0.#", CultureInfo.InvariantCulture);
        }

        private void SetTextSizeComboText()
        {
            if (_textSizeCombo == null) return;
            bool prev = _textStyleBuilding; _textStyleBuilding = true;
            try { _textSizeCombo.SelectedIndex = -1; _textSizeCombo.Text = FormatFontSize(_textFontSizePx); }
            catch { }
            finally { _textStyleBuilding = prev; }
        }

        private void CommitFontSizeEntry(bool refocus)
        {
            if (_textSizeCombo == null) return;
            string raw = (_textSizeCombo.Text ?? "").Trim();
            double n;
            if (raw.Length > 0 && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out n))
            {
                SetTextFontSize(n);
                if (refocus) RefocusTextEditorSoft();
            }
            else SetTextSizeComboText();
        }

        private void SetTextFontFamily(string family)
        {
            if (string.IsNullOrEmpty(family) || _textFontFamily == family) return;
            _textFontFamily = family;
            Log.Info("screenshot: text font=" + family);
            if (_textEditing) { ApplyTextStyleToEditor(); RefocusTextEditorSoft(); }
        }

        private void SetTextFontSize(double px)
        {
            if (double.IsNaN(px) || double.IsInfinity(px)) return;
            px = Math.Round(Math.Max(6.0, Math.Min(300.0, px)), 1);
            if (Math.Abs(px - _textFontSizePx) < 0.05) { SetTextSizeComboText(); return; }
            _textFontSizePx = px;
            Log.Info("screenshot: text font size=" + FormatFontSize(px) + "px");
            if (_textEditing && _textBox != null) ApplyTextStyleToEditor();
            SetTextSizeComboText();
        }

        private void ToggleTextBold()
        {
            _textBold = !_textBold;
            Log.Info("screenshot: text bold=" + _textBold);
            if (_textEditing) ApplyTextStyleToEditor();
            RebuildToolbar();
            RefocusTextEditorSoft();
        }

        private void ToggleTextItalic()
        {
            _textItalic = !_textItalic;
            Log.Info("screenshot: text italic=" + _textItalic);
            if (_textEditing) ApplyTextStyleToEditor();
            RebuildToolbar();
            RefocusTextEditorSoft();
        }

        private void ToggleTextStroke()
        {
            _textStroke = !_textStroke;
            Log.Info("screenshot: text stroke=" + _textStroke);
            if (_textEditing) ApplyTextStyleToEditor();
            RebuildToolbar();
            RefocusTextEditorSoft();
        }

        private void RefocusTextEditorSoft()
        {
            if (!_textEditing || _textBox == null) return;
            TextBox tb = _textBox;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_textEditing && ReferenceEquals(_textBox, tb))
                { try { tb.Focus(); Keyboard.Focus(tb); } catch { } }
            }), DispatcherPriority.Input);
        }

        private void ApplyTextStyleToEditor()
        {
            if (!_textEditing || _textBox == null) return;
            try
            {
                _textBox.FontFamily = string.IsNullOrEmpty(_textFontFamily) ? Ui.Font : new FontFamily(_textFontFamily);
                _textBox.FontSize = Math.Max(1.0, _textFontSizePx / PxPerDip);
                _textBox.FontWeight = _textBold ? FontWeights.Bold : FontWeights.Normal;
                _textBox.FontStyle = _textItalic ? FontStyles.Italic : FontStyles.Normal;
                _textBox.Effect = null;
                // For stroke mode the real outlined text is rendered in the annotation layer below the TextBox;
                // make the TextBox glyphs transparent and keep only its caret so the outline is visible live.
                _textBox.Foreground = _textStroke ? Brushes.Transparent : Sb(_currentColor);
                try { _textBox.CaretBrush = Sb(_currentColor); } catch { }
                AutoSizeTextWidth();
                AdjustTextHeight(_textBox);
                LayoutTextEditChrome();
                UpdateEditingTextPreview();
            }
            catch { }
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

        private Border MakeTextStyleChoice(string text, bool active, string tooltip, Action onClick)
        {
            Border b = new Border();
            b.Height = 31;
            b.Padding = new Thickness(12, 0, 12, 0);
            b.Margin = new Thickness(0, 0, 2, 0);
            b.Background = active ? BlueBrush : Brushes.Transparent;
            b.Cursor = Cursors.Hand;
            b.ToolTip = tooltip;
            b.SnapsToDevicePixels = true;
            TextBlock t = Ui.Text(text, 12.5, FontWeights.Medium, active ? WhiteBrush : IconBrush);
            t.FlowDirection = UiText.Direction;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            b.Child = t;
            if (!active)
            {
                b.MouseEnter += delegate { if (b.Background == Brushes.Transparent) b.Background = HoverBrush; };
                b.MouseLeave += delegate { if (b.Background == HoverBrush) b.Background = Brushes.Transparent; };
            }
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; CommitActiveText(); onClick(); };
            return b;
        }

        private Border BuildStrengthChoice(string label)
        {
            Border strength = MakeTextStyleChoice(label + " " + _strokeWidth + " px", false,
                label + " " + _strokeWidth + " px (1–" + MaxWidthPx + " px) · " + UiText.T("clickAdjust"),
                delegate { CycleWidth(1); });
            strength.MouseWheel += delegate(object s, MouseWheelEventArgs e) { e.Handled = true; CycleWidth(e.Delta > 0 ? 1 : -1); };
            return strength;
        }

        private Border BuildRedactionStylePanel()
        {
            Border panel = new Border();
            panel.Background = BgBrush; panel.BorderBrush = BlueBrush; panel.BorderThickness = new Thickness(1);
            panel.Height = 33; panel.Margin = new Thickness(0, 4, 0, 0);
            panel.HorizontalAlignment = HorizontalAlignment.Left; panel.SnapsToDevicePixels = true;
            StackPanel row = new StackPanel(); row.Orientation = Orientation.Horizontal; row.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(MakeTextStyleChoice(UiText.T("mosaic"), _tool == ScreenshotTool.Mosaic, UiText.Shortcut("mosaic", "Tab"), delegate { SetTool(ScreenshotTool.Mosaic); }));
            row.Children.Add(MakeTextStyleChoice(UiText.T("blur"), _tool == ScreenshotTool.Blur, UiText.Shortcut("blur", "Tab"), delegate { SetTool(ScreenshotTool.Blur); }));
            row.Children.Add(MakeSep());
            row.Children.Add(BuildStrengthChoice(_tool == ScreenshotTool.Blur ? UiText.T("blurStrength") : UiText.T("grain")));
            panel.Child = row;
            return panel;
        }

        private Border BuildEraserStylePanel()
        {
            Border panel = new Border();
            panel.Background = BgBrush; panel.BorderBrush = BlueBrush; panel.BorderThickness = new Thickness(1);
            panel.Height = 33; panel.Margin = new Thickness(0, 4, 0, 0);
            panel.HorizontalAlignment = HorizontalAlignment.Left; panel.SnapsToDevicePixels = true;
            StackPanel row = new StackPanel(); row.Orientation = Orientation.Horizontal; row.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(BuildStrengthChoice(UiText.T("eraserSize")));
            row.Children.Add(MakeSep());
            TextBlock hint = Ui.Text(UiText.T("eraseHint"), 12, FontWeights.Medium, IconBrush);
            hint.FlowDirection = UiText.Direction;
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.Margin = new Thickness(4, 0, 10, 0);
            row.Children.Add(hint);
            panel.Child = row;
            return panel;
        }

        private Border BuildStylePanel()
        {
            if (_tool == ScreenshotTool.Text) return BuildTextStylePanel();
            if (_tool == ScreenshotTool.Mosaic || _tool == ScreenshotTool.Blur) return BuildRedactionStylePanel();
            if (_tool == ScreenshotTool.Eraser) return BuildEraserStylePanel();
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
                ? (UiText.T("stroke") + " " + _strokeWidth + " px (1–" + MaxWidthPx + " px) · " + UiText.T("clickAdjust") + " / 1·2 / [·]")
                : (UiText.T("stroke"));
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
                    SetStatus(UiText.T("fill") + " · " + UiText.T("heroOff"), false);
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
                row.Children.Add(MakeStyleChoice("fill-shape", _shapeFilled, _shapeFilled ? UiText.T("fill") + " · " + UiText.T("heroOn") : UiText.T("fill") + " · " + UiText.T("heroOff"), delegate { ToggleShapeFill(); }));
                row.Children.Add(MakeSep());
                row.Children.Add(MakeStyleChoice("rectangle", _tool == ScreenshotTool.Rectangle, UiText.Shortcut("rectangle", "Tab"), delegate { SetTool(ScreenshotTool.Rectangle); }));
                row.Children.Add(MakeStyleChoice("ellipse", _tool == ScreenshotTool.Ellipse, UiText.Shortcut("ellipse", "Tab"), delegate { SetTool(ScreenshotTool.Ellipse); }));
                row.Children.Add(MakeSep());
            }
            else if (_tool == ScreenshotTool.Arrow || _tool == ScreenshotTool.Line)
            {
                row.Children.Add(MakeSep());
                row.Children.Add(MakeStyleChoice("arrow", _tool == ScreenshotTool.Arrow, UiText.Shortcut("arrow", "Tab"), delegate { SetTool(ScreenshotTool.Arrow); }));
                row.Children.Add(MakeStyleChoice("line", _tool == ScreenshotTool.Line, UiText.Shortcut("line", "Tab"), delegate { SetTool(ScreenshotTool.Line); }));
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
            current.ToolTip = UiText.T("color") + (IsInSwatches(_currentColor) ? "" : " · " + UiText.T("custom"));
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
            else if (group == "mosaic") next = (_tool == ScreenshotTool.Mosaic || _tool == ScreenshotTool.Blur) ? ScreenshotTool.None : _lastMosaicTool;
            else if (group == "eraser") next = _tool == ScreenshotTool.Eraser ? ScreenshotTool.None : ScreenshotTool.Eraser;
            SetTool(next);
        }

        private void ConvertActiveRedactionKind(ScreenshotTool target)
        {
            if (target != ScreenshotTool.Mosaic && target != ScreenshotTool.Blur) return;
            ScreenshotAnnotation active = _preview != null ? _preview : ActiveAnnotation;
            if (active == null || (active.Kind != ScreenshotTool.Mosaic && active.Kind != ScreenshotTool.Blur) || active.Kind == target) return;
            string previous = active.Kind.ToString();
            active.Kind = target;
            Log.Info("screenshot: active redaction " + previous + " -> " + target);
            _annotationLayer.InvalidateVisual();
        }

        private void SetTool(ScreenshotTool t)
        {
            ScreenshotTool previousTool = _tool;
            if (t == ScreenshotTool.Rectangle || t == ScreenshotTool.Ellipse) _lastShapeTool = t;
            if (t == ScreenshotTool.Arrow || t == ScreenshotTool.Line) _lastLineTool = t;
            if (t == ScreenshotTool.Mosaic || t == ScreenshotTool.Blur) _lastMosaicTool = t;
            _tool = t;
            if ((previousTool == ScreenshotTool.Mosaic || previousTool == ScreenshotTool.Blur) && (t == ScreenshotTool.Mosaic || t == ScreenshotTool.Blur) && previousTool != t)
                ConvertActiveRedactionKind(t);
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
            if (_tool == ScreenshotTool.Mosaic) { SetTool(ScreenshotTool.Blur); return true; }
            if (_tool == ScreenshotTool.Blur) { SetTool(ScreenshotTool.Mosaic); return true; }
            return false;
        }

        private string WidthLabel()
        {
            if (_tool == ScreenshotTool.Mosaic) return UiText.T("grain");
            if (_tool == ScreenshotTool.Blur) return UiText.T("blurStrength");
            if (_tool == ScreenshotTool.Eraser) return UiText.T("eraserSize");
            return UiText.T("stroke");
        }

        private void SyncActiveRedactionStrength()
        {
            // Only the currently active mosaic/blur box (or the one being dragged) follows the strength.
            ScreenshotAnnotation active = _preview != null ? _preview : ActiveAnnotation;
            if (active == null || (active.Kind != ScreenshotTool.Mosaic && active.Kind != ScreenshotTool.Blur)) return;
            // The strength label/panel only exists in the mosaic/blur tool group; do not alter an active
            // redaction box when the user is adjusting another tool's stroke width.
            if (_preview == null && _tool != ScreenshotTool.Mosaic && _tool != ScreenshotTool.Blur) return;
            if (Math.Abs(active.WidthPx - _strokeWidth) <= 0.001) return;
            active.WidthPx = _strokeWidth;
            _annotationLayer.InvalidateVisual();
        }

        private void CycleWidth(int delta)
        {
            int next = _strokeWidth + delta * WidthStepPx;
            if (next > MaxWidthPx) next = MaxWidthPx;
            if (next < MinWidthPx) next = MinWidthPx;
            if (next == _strokeWidth)
            {
                SetStatus(WidthLabel() + " " + _strokeWidth + " px (" + MinWidthPx + "–" + MaxWidthPx + " px)", false);
                return;
            }
            _strokeWidth = next;
            SyncActiveRedactionStrength();
            Log.Info("screenshot: width " + _strokeWidth + "px");
            SetStatus(WidthLabel() + " " + _strokeWidth + " px", false);
            RebuildToolbar();
        }

        private void SetColor(Color c) { _currentColor = c; ResetStatus(); if (_textEditing && _tool == ScreenshotTool.Text) ApplyTextStyleToEditor(); RebuildToolbar(); }

        private void ToggleShapeFill()
        {
            _shapeFilled = !_shapeFilled;
            Log.Info("screenshot: shape fill=" + _shapeFilled);
            SetStatus(_shapeFilled ? UiText.T("fill") + " · " + UiText.T("heroOn") : UiText.T("fill") + " · " + UiText.T("heroOff"), false);
            RebuildToolbar();
        }

        private void DeleteActiveAnnotation()
        {
            if (_gesture != Gesture.None) return;
            ScreenshotAnnotation a = ActiveAnnotation;
            if (a == null) return;
            _annotations.RemoveAt(_annotations.Count - 1);
            a.InvalidateDrawing();
            _redo.Push(a);
            _undoShouldRestoreDeletion = true;
            _annotationTransformStart = null; _annotationHandleIndex = -1;
            Log.Info("screenshot: annotation deleted kind=" + a.Kind + " remaining=" + _annotations.Count);
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
            ResetStatus();
            RebuildToolbar();
        }

        private void Undo()
        {
            if (_undoShouldRestoreDeletion)
            {
                _undoShouldRestoreDeletion = false;
                if (_redo.Count > 0)
                {
                    ScreenshotAnnotation restored = _redo.Pop();
                    _annotations.Add(restored);
                    Log.Info("screenshot: undo delete kind=" + restored.Kind + " total=" + _annotations.Count);
                    _annotationLayer.InvalidateVisual();
                    UpdateAnnotationSelectionVisual();
                    ResetStatus(); RebuildToolbar();
                    return;
                }
            }
            if (_annotations.Count == 0) return;
            _undoShouldRestoreDeletion = false;
            ScreenshotAnnotation last = _annotations[_annotations.Count - 1];
            _annotations.RemoveAt(_annotations.Count - 1);
            last.InvalidateDrawing();
            _redo.Push(last);
            Log.Info("screenshot: undo total=" + _annotations.Count + " redo=" + _redo.Count);
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
            ResetStatus();
            RebuildToolbar();
        }

        private void Redo()
        {
            if (_redo.Count == 0) return;
            _undoShouldRestoreDeletion = false;
            ScreenshotAnnotation a = _redo.Pop();
            _annotations.Add(a);
            Log.Info("screenshot: redo total=" + _annotations.Count + " redo=" + _redo.Count);
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
            ResetStatus();
            RebuildToolbar();
        }

        private void ClearAllAnnotations()
        {
            if (_annotations.Count == 0) return;
            _annotations.Clear();
            _redo.Clear();
            _preview = null;
            _undoShouldRestoreDeletion = false;
            _annotationTransformStart = null; _annotationHandleIndex = -1;
            _annotationLayer.Preview = null;
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
            Log.Info("screenshot: annotations cleared");
            ResetStatus();
            RebuildToolbar();
        }

        private void PositionToolbar()
        {
            if (_toolbarStack == null || !_hasSelection) return;
            if (_toolbarStack.Visibility != Visibility.Visible) return;
            Rect screen = SelectionMonitor();
            if (_primaryRow != null && _compact != (screen.Width < 572)) RebuildCommands();
            if (!_toolbarStack.IsMeasureValid)
                _toolbarStack.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double tw = _toolbarStack.DesiredSize.Width, th = _toolbarStack.DesiredSize.Height;
            if (tw < 1 || th < 1) return;
            // Like Snipaste: the main toolbar stays right-aligned to the selection (its position is
            // independent of the secondary panel's width). A wider style panel (text) simply grows
            // to the right from the same left edge instead of shifting the main toolbar left.
            double mainW = tw;
            if (_toolbarStack.Children.Count > 0)
            {
                FrameworkElement mainEl = _toolbarStack.Children[0] as FrameworkElement;
                if (mainEl != null && mainEl.DesiredSize.Width > 1) mainW = mainEl.DesiredSize.Width;
            }
            Rect sel = RectDip(_selection);
            double gap = 5;
            double x = sel.Right - mainW;
            double y = sel.Bottom + gap;
            if (y + th > screen.Bottom - 4) y = sel.Top - th - gap;
            if (y < screen.Top + 4) y = Math.Min(sel.Bottom + gap, screen.Bottom - th - 4);
            x = Math.Max(screen.Left + 4, Math.Min(x, screen.Right - mainW - 4));
            y = Math.Max(screen.Top + 4, Math.Min(y, screen.Bottom - th - 4));
            if (_stylePanel != null)
            {
                // A wide text palette can shift left without moving the primary commands.
                double m = Math.Max(0, Math.Min(CommandOffset, screen.Right - x - 4 - _stylePanel.DesiredSize.Width + _stylePanel.Margin.Left));
                var inset = _stylePanel.Margin;
                if (Math.Abs(inset.Left - m) > 0.5) { inset.Left = m; _stylePanel.Margin = inset; }
            }
            Canvas.SetLeft(_toolbarStack, x);
            Canvas.SetTop(_toolbarStack, y);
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

        // Mouse input may arrive much faster than the display refreshes. Retain
        // the latest physical coordinates and lay out the selection once per frame.
        private void QueueSelectionFrame()
        {
            _lastDragTick = Environment.TickCount;
            _selectionDirty = true;
            if (_watchingFrames) return;
            _watchingFrames = true;
            CompositionTarget.Rendering += OnSelectionFrame;
        }

        private void CancelSelectionFrame()
        {
            if (!_watchingFrames) return;
            CompositionTarget.Rendering -= OnSelectionFrame;
            _watchingFrames = _selectionDirty = false;
        }

        private void OnSelectionFrame(object sender, EventArgs e)
        {
            // WPF can raise extra callbacks during layout. A short idle grace
            // period keeps its display clock active between pointer packets.
            if (_closing || !_selectionDirty)
            {
                if (_closing || unchecked(Environment.TickCount - _lastDragTick) >= 50) CancelSelectionFrame();
                return;
            }
            _selectionDirty = false;
            UpdateSelectionVisual();
            if (ToolbarVisible) PositionToolbar();
        }

        // NW, N, NE, E, SE, S, SW, W. Shared by rendering and hit testing.
        private static Point HandleCenter(Rect r, int index)
        {
            double x = (index == 1 || index == 5) ? r.X + r.Width / 2 :
                (index >= 2 && index <= 4 ? r.Right : r.Left);
            double y = (index == 3 || index == 7) ? r.Y + r.Height / 2 :
                (index >= 4 && index <= 6 ? r.Bottom : r.Top);
            return new Point(x, y);
        }

        private void UpdateSelectionVisual()
        {
            int x, y, w, h;
            bool show = CurrentRect(out x, out y, out w, out h);
            Rect rd = show ? RectDip(x, y, w, h) : Rect.Empty;
            _mask.SetCutout(RootW, RootH, rd);
            if (!show)
            {
                _outline.Visibility = Visibility.Collapsed;
                for (int i = 0; i < 8; i++) _handleEls[i].Visibility = Visibility.Collapsed;
                _infoChip.Visibility = Visibility.Collapsed;
                return;
            }
            Canvas.SetLeft(_outline, rd.X); Canvas.SetTop(_outline, rd.Y);
            _outline.Width = rd.Width; _outline.Height = rd.Height;
            _outline.Visibility = Visibility.Visible;
            if (_hasSelection)
            {
                for (int i = 0; i < 8; i++)
                {
                    Point center = HandleCenter(rd, i);
                    Ellipse e = _handleEls[i];
                    Canvas.SetLeft(e, center.X - 5); Canvas.SetTop(e, center.Y - 5);
                    e.Visibility = Visibility.Visible;
                }
            }

            if (w != _labelWidth || h != _labelHeight)
            {
                _labelWidth = w; _labelHeight = h;
                _infoText.Text = w + " × " + h + " px" + RecordingHint();
                _infoChip.InvalidateMeasure();
            }
            _infoChip.Visibility = Visibility.Visible;
            Rect display = _videoMode ? SelectionMonitor() : new Rect(0, 0, RootW, RootH);
            _infoChip.MaxWidth = Math.Max(1, display.Width - 8);
            _infoText.TextWrapping = TextWrapping.Wrap;
            if (!_infoChip.IsMeasureValid)
                _infoChip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double iw = _infoChip.DesiredSize.Width, ih = _infoChip.DesiredSize.Height;
            double ix = rd.Left;
            double iy = rd.Top - ih - 5;
            if (iy < display.Top + 4) iy = rd.Top + 5;
            if (ix + iw > display.Right - 4) ix = display.Right - iw - 4;
            Canvas.SetLeft(_infoChip, Math.Max(display.Left + 4, ix));
            Canvas.SetTop(_infoChip, Math.Max(display.Top + 4, iy));
        }

        // ------------------------------------------------------------------
        // last drawn annotation: geometry, handles and hit-testing
        // ------------------------------------------------------------------
        private ScreenshotAnnotation ActiveAnnotation
        {
            get
            {
                if (_videoMode || _textEditing || _preview != null || _annotations.Count == 0) return null;
                ScreenshotAnnotation last = _annotations[_annotations.Count - 1];
                return (last.Kind == ScreenshotTool.Text || last.Kind == ScreenshotTool.Eraser) ? null : last;
            }
        }

        private static Rect GetAnnotationBounds(ScreenshotAnnotation a)
        {
            if (a == null) return Rect.Empty;
            if (a.Kind == ScreenshotTool.Pencil || a.Kind == ScreenshotTool.Marker || a.Kind == ScreenshotTool.Eraser)
            {
                if (a.Points == null || a.Points.Count == 0) return new Rect(a.X1, a.Y1, 0, 0);
                double pl = a.Points[0].X, pr = pl, pt = a.Points[0].Y, pb = pt;
                for (int i = 1; i < a.Points.Count; i++)
                {
                    pl = Math.Min(pl, a.Points[i].X); pr = Math.Max(pr, a.Points[i].X);
                    pt = Math.Min(pt, a.Points[i].Y); pb = Math.Max(pb, a.Points[i].Y);
                }
                return new Rect(pl, pt, Math.Max(0, pr - pl), Math.Max(0, pb - pt));
            }
            double l = Math.Min(a.X1, a.X2), t = Math.Min(a.Y1, a.Y2);
            return new Rect(l, t, Math.Abs(a.X2 - a.X1), Math.Abs(a.Y2 - a.Y1));
        }

        private static Point[] GetAnnotationHandlePointsPx(ScreenshotAnnotation a)
        {
            if (a == null) return new Point[0];
            if (a.Kind == ScreenshotTool.Arrow || a.Kind == ScreenshotTool.Line)
                return new Point[] { new Point(a.X1, a.Y1), new Point(a.X2, a.Y2) };
            Rect b = GetAnnotationBounds(a);
            double mx = b.Left + b.Width / 2.0, my = b.Top + b.Height / 2.0;
            return new Point[] {
                new Point(b.Left, b.Top), new Point(mx, b.Top), new Point(b.Right, b.Top),
                new Point(b.Right, my), new Point(b.Right, b.Bottom), new Point(mx, b.Bottom),
                new Point(b.Left, b.Bottom), new Point(b.Left, my) };
        }

        private static ScreenshotAnnotation CloneAnnotation(ScreenshotAnnotation a)
        {
            if (a == null) return null;
            ScreenshotAnnotation c = new ScreenshotAnnotation();
            c.Kind = a.Kind; c.X1 = a.X1; c.Y1 = a.Y1; c.X2 = a.X2; c.Y2 = a.Y2;
            c.Points = a.Points != null ? new List<Point>(a.Points) : new List<Point>();
            c.Text = a.Text; c.X = a.X; c.Y = a.Y; c.FontSizePx = a.FontSizePx; c.TextWidthPx = a.TextWidthPx;
            c.FontFamily = a.FontFamily; c.Bold = a.Bold; c.Italic = a.Italic;
            c.TextStroke = a.TextStroke; c.AngleDeg = a.AngleDeg; c.CenterX = a.CenterX; c.CenterY = a.CenterY;
            c.Color = a.Color; c.WidthPx = a.WidthPx; c.Filled = a.Filled;
            return c;
        }

        private static void CopyAnnotationGeometry(ScreenshotAnnotation from, ScreenshotAnnotation to)
        {
            if (from == null || to == null) return;
            to.X1 = from.X1; to.Y1 = from.Y1; to.X2 = from.X2; to.Y2 = from.Y2;
            to.Points = from.Points != null ? new List<Point>(from.Points) : new List<Point>();
        }

        private void UpdateAnnotationSelectionVisual()
        {
            for (int i = 0; i < 8; i++) if (_annotationHandleEls[i] != null) _annotationHandleEls[i].Visibility = Visibility.Collapsed;
            ScreenshotAnnotation a = ActiveAnnotation;
            if (a == null) return;
            Point[] pts = GetAnnotationHandlePointsPx(a);
            double kx = RootW / _snapshot.PixelWidth, ky = RootH / _snapshot.PixelHeight;
            int n = Math.Min(pts.Length, 8);
            for (int i = 0; i < n; i++)
            {
                Border h = _annotationHandleEls[i];
                Canvas.SetLeft(h, pts[i].X * kx - 5.0);
                Canvas.SetTop(h, pts[i].Y * ky - 5.0);
                h.Visibility = Visibility.Visible;
            }
        }

        private int HitAnnotationHandle(int px, int py)
        {
            ScreenshotAnnotation a = ActiveAnnotation;
            if (a == null) return -1;
            Point[] pts = GetAnnotationHandlePointsPx(a);
            double radius = 10.0 * PxPerDip;
            double best = radius * radius; int hit = -1;
            for (int i = 0; i < pts.Length && i < 8; i++)
            {
                double dx = px - pts[i].X, dy = py - pts[i].Y; double d = dx * dx + dy * dy;
                if (d <= best) { best = d; hit = i; }
            }
            return hit;
        }

        private static double PointSegmentDistanceSq(double px, double py, double ax, double ay, double bx, double by)
        {
            double vx = bx - ax, vy = by - ay;
            double wx = px - ax, wy = py - ay;
            double len2 = vx * vx + vy * vy;
            double t = len2 <= 0.0001 ? 0 : Math.Max(0, Math.Min(1, (wx * vx + wy * vy) / len2));
            double dx = px - (ax + vx * t), dy = py - (ay + vy * t);
            return dx * dx + dy * dy;
        }

        private bool HitAnnotationBody(ScreenshotAnnotation a, int px, int py)
        {
            if (a == null) return false;
            double tol = 4.0 * PxPerDip;
            if (a.Kind == ScreenshotTool.Arrow || a.Kind == ScreenshotTool.Line)
            {
                double r = Math.Max(8.0 * PxPerDip, a.WidthPx / 2.0 + tol);
                return PointSegmentDistanceSq(px, py, a.X1, a.Y1, a.X2, a.Y2) <= r * r;
            }
            Rect b = GetAnnotationBounds(a);
            return px >= b.Left - tol && px <= b.Right + tol && py >= b.Top - tol && py <= b.Bottom + tol;
        }

        private bool PointInTextAnnotation(ScreenshotAnnotation a, int px, int py)
        {
            if (a == null || a.Kind != ScreenshotTool.Text) return false;
            double W = Math.Max(1.0, a.TextWidthPx);
            double H = 2.0 * (a.CenterY - a.Y);
            if (H < 1.0) H = Math.Max(a.FontSizePx * 1.3, 20.0 * PxPerDip);
            double cx = a.CenterX, cy = a.CenterY;
            if (Math.Abs(cx) < 0.001 && Math.Abs(cy) < 0.001) { cx = a.X + W / 2.0; cy = a.Y + H / 2.0; }
            double rad = a.AngleDeg * Math.PI / 180.0, cos = Math.Cos(rad), sin = Math.Sin(rad);
            double dx = px - cx, dy = py - cy;
            double ux = cos * dx + sin * dy, uy = -sin * dx + cos * dy;
            double pad = 4.0 * PxPerDip;
            return Math.Abs(ux) <= W / 2.0 + pad && Math.Abs(uy) <= H / 2.0 + pad;
        }

        private ScreenshotAnnotation HitTextAnnotation(int px, int py)
        {
            if (_videoMode) return null;
            for (int i = _annotations.Count - 1; i >= 0; i--)
            {
                ScreenshotAnnotation a = _annotations[i];
                if (PointInTextAnnotation(a, px, py)) return a;
            }
            return null;
        }

        private bool TryBeginAnnotationHandleGesture(int px, int py)
        {
            ScreenshotAnnotation a = ActiveAnnotation;
            int hit = HitAnnotationHandle(px, py);
            if (a == null || hit < 0) return false;
            _annotationTransformStart = CloneAnnotation(a);
            _annotationHandleIndex = hit;
            _gestureStartX = px; _gestureStartY = py;
            _gesture = Gesture.AnnotateResize;
            return true;
        }

        private bool TryBeginAnnotationMoveGesture(int px, int py)
        {
            ScreenshotAnnotation a = ActiveAnnotation;
            if (a == null || !HitAnnotationBody(a, px, py)) return false;
            _annotationTransformStart = CloneAnnotation(a);
            _gestureStartX = px; _gestureStartY = py;
            _gesture = Gesture.AnnotateMove;
            return true;
        }

        private void UpdateAnnotationResize(int px, int py)
        {
            ScreenshotAnnotation a = ActiveAnnotation;
            ScreenshotAnnotation st = _annotationTransformStart;
            if (a == null || st == null) return;
            double dx = px - _gestureStartX, dy = py - _gestureStartY;
            double sw = _snapshot.PixelWidth, sh = _snapshot.PixelHeight;
            if (a.Kind == ScreenshotTool.Arrow || a.Kind == ScreenshotTool.Line)
            {
                if (_annotationHandleIndex == 0)
                {
                    a.X1 = Math.Max(0, Math.Min(sw, st.X1 + dx));
                    a.Y1 = Math.Max(0, Math.Min(sh, st.Y1 + dy));
                }
                else
                {
                    a.X2 = Math.Max(0, Math.Min(sw, st.X2 + dx));
                    a.Y2 = Math.Max(0, Math.Min(sh, st.Y2 + dy));
                }
            }
            else
            {
                Rect b = GetAnnotationBounds(st);
                double l = b.Left, t = b.Top, r = b.Right, bm = b.Bottom;
                double minSpan = 2.0;
                switch (_annotationHandleIndex)
                {
                    case 0: l = Math.Max(0, Math.Min(l + dx, r - minSpan)); t = Math.Max(0, Math.Min(t + dy, bm - minSpan)); break;
                    case 1: t = Math.Max(0, Math.Min(t + dy, bm - minSpan)); break;
                    case 2: r = Math.Max(l + minSpan, Math.Min(sw, r + dx)); t = Math.Max(0, Math.Min(t + dy, bm - minSpan)); break;
                    case 3: r = Math.Max(l + minSpan, Math.Min(sw, r + dx)); break;
                    case 4: r = Math.Max(l + minSpan, Math.Min(sw, r + dx)); bm = Math.Max(t + minSpan, Math.Min(sh, bm + dy)); break;
                    case 5: bm = Math.Max(t + minSpan, Math.Min(sh, bm + dy)); break;
                    case 6: l = Math.Max(0, Math.Min(l + dx, r - minSpan)); bm = Math.Max(t + minSpan, Math.Min(sh, bm + dy)); break;
                    case 7: l = Math.Max(0, Math.Min(l + dx, r - minSpan)); break;
                }
                if (a.Kind == ScreenshotTool.Rectangle || a.Kind == ScreenshotTool.Ellipse || a.Kind == ScreenshotTool.Mosaic || a.Kind == ScreenshotTool.Blur)
                {
                    a.X1 = l; a.Y1 = t; a.X2 = r; a.Y2 = bm;
                }
                else if (a.Kind == ScreenshotTool.Pencil || a.Kind == ScreenshotTool.Marker || a.Kind == ScreenshotTool.Eraser)
                {
                    List<Point> pts = new List<Point>(st.Points.Count);
                    for (int i = 0; i < st.Points.Count; i++)
                    {
                        double nx = b.Width > 0.01 ? l + (st.Points[i].X - b.Left) * (r - l) / b.Width : (l + r) / 2.0;
                        double ny = b.Height > 0.01 ? t + (st.Points[i].Y - b.Top) * (bm - t) / b.Height : (t + bm) / 2.0;
                        pts.Add(new Point(nx, ny));
                    }
                    a.Points = pts;
                }
            }
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
        }

        private void UpdateAnnotationMove(int px, int py)
        {
            ScreenshotAnnotation a = ActiveAnnotation;
            ScreenshotAnnotation st = _annotationTransformStart;
            if (a == null || st == null) return;
            double dx = px - _gestureStartX, dy = py - _gestureStartY;
            Rect b = GetAnnotationBounds(st);
            double sw = _snapshot.PixelWidth, sh = _snapshot.PixelHeight;
            double minDx = -b.Left, maxDx = sw - b.Right; if (minDx > maxDx) { minDx = 0; maxDx = 0; }
            double minDy = -b.Top, maxDy = sh - b.Bottom; if (minDy > maxDy) { minDy = 0; maxDy = 0; }
            double tx = Math.Max(minDx, Math.Min(dx, maxDx));
            double ty = Math.Max(minDy, Math.Min(dy, maxDy));
            if (a.Kind == ScreenshotTool.Pencil || a.Kind == ScreenshotTool.Marker || a.Kind == ScreenshotTool.Eraser)
            {
                List<Point> pts = new List<Point>(st.Points.Count);
                for (int i = 0; i < st.Points.Count; i++) pts.Add(new Point(st.Points[i].X + tx, st.Points[i].Y + ty));
                a.Points = pts;
            }
            else
            {
                a.X1 = st.X1 + tx; a.Y1 = st.Y1 + ty; a.X2 = st.X2 + tx; a.Y2 = st.Y2 + ty;
            }
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
        }

        private void RestoreAnnotationTransform()
        {
            ScreenshotAnnotation a = ActiveAnnotation;
            if (a != null && _annotationTransformStart != null) CopyAnnotationGeometry(_annotationTransformStart, a);
            _annotationTransformStart = null; _annotationHandleIndex = -1;
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
        }

        // ------------------------------------------------------------------
        // hit-testing helpers
        // ------------------------------------------------------------------
        private ScreenshotHandle HitHandle(int px, int py)
        {
            if (!_hasSelection) return ScreenshotHandle.None;
            double radius = 10.0 * PxPerDip;
            Rect bounds = new Rect(_selection.X, _selection.Y, _selection.Width, _selection.Height);
            double best = radius * radius; ScreenshotHandle hit = ScreenshotHandle.None;
            for (int i = 0; i < 8; i++)
            {
                Point center = HandleCenter(bounds, i);
                double dx = px - center.X, dy = py - center.Y; double d = dx * dx + dy * dy;
                if (d <= best) { best = d; hit = (ScreenshotHandle)(i + 1); }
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
            if (_gesture != Gesture.None) return;
            if (_textEditing)
            {
                int hit = HitTextHandle(px, py);
                if (hit == TextHitTL || hit == TextHitBR) Cursor = Cursors.SizeNWSE;
                else if (hit == TextHitBL) Cursor = Cursors.SizeNESW;
                else if (hit == TextHitRotate || hit == TextHitClose) Cursor = Cursors.Hand;
                else if (hit == TextHitEdge) Cursor = Cursors.SizeAll;
                else Cursor = Cursors.IBeam;
                return;
            }
            if (_tool != ScreenshotTool.Eraser)
            {
                int ah = HitAnnotationHandle(px, py);
                if (ah >= 0)
                {
                    ScreenshotAnnotation active = ActiveAnnotation;
                    if (active != null && (active.Kind == ScreenshotTool.Arrow || active.Kind == ScreenshotTool.Line)) Cursor = Cursors.SizeAll;
                    else Cursor = HandleCursor((ScreenshotHandle)(ah + 1));
                    return;
                }
            }
            ScreenshotHandle h = HitHandle(px, py);
            if (h != ScreenshotHandle.None) { Cursor = HandleCursor(h); return; }
            if ((_tool == ScreenshotTool.Text || _tool == ScreenshotTool.None) && HitTextAnnotation(px, py) != null) { Cursor = Cursors.IBeam; return; }
            if (ActiveAnnotation != null && _tool != ScreenshotTool.Text && _tool != ScreenshotTool.Eraser && HitAnnotationBody(ActiveAnnotation, px, py)) { Cursor = Cursors.SizeAll; return; }
            if (_hasSelection && _tool == ScreenshotTool.None && PointInSelection(px, py)) { Cursor = Cursors.SizeAll; return; }
            if (_tool == ScreenshotTool.Text) { Cursor = Cursors.IBeam; return; }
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
            Point pos = e.GetPosition(_root);
            int px, py; DipToPixel(pos, out px, out py);
            bool accepted = HandlePointerDown(px, py);
            if (accepted && _gesture != Gesture.None) { try { _root.CaptureMouse(); } catch { } }
            if (accepted) e.Handled = true;
        }

        private void OnRootMouseMove(object sender, MouseEventArgs e)
        {
            if (_closing) return;
            Point pos = e.GetPosition(_root);
            int px, py; DipToPixel(pos, out px, out py);
            if (_textEditing)
            {
                if (_gesture == Gesture.TextScale || _gesture == Gesture.TextRotate || _gesture == Gesture.TextMove) { HandlePointerMove(px, py); return; }
                if (_gesture == Gesture.None && !IsInToolbar(e.OriginalSource)) UpdateHoverCursor(px, py);
                return;
            }
            if (_gesture == Gesture.None && IsInToolbar(e.OriginalSource)) return;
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

        private void OnRootMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_closing || _videoMode || e.ChangedButton != MouseButton.Middle) return;
            if (IsInToolbar(e.OriginalSource)) return;
            if (IsInTextBox(e.OriginalSource)) return;
            if (_textEditing) CommitActiveText();
            if (!_hasSelection || _gesture != Gesture.None) return;
            Point pos = e.GetPosition(_root);
            int px, py; DipToPixel(pos, out px, out py);
            if (!PointInSelection(px, py)) return;
            e.Handled = true;
            RaisePin();
        }

        private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_closing || _textEditing) return;
            if (IsInToolbar(e.OriginalSource)) return;
            if (_tool != ScreenshotTool.None)
            {
                e.Handled = true;
                CycleWidth(e.Delta > 0 ? 1 : -1);
            }
        }

        private void RestoreSelection()
        {
            _selection = _gestureStartRect;
            _hasSelection = _selection.Width > 0 && _selection.Height > 0;
            if (!_hasSelection)
            {
                _hint.Visibility = Visibility.Visible;
                PositionHint();
            }
        }

        private void OnLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_closing || _gesture == Gesture.None) return;
            CancelSelectionFrame();
            if (_gesture == Gesture.TextScale || _gesture == Gesture.TextRotate || _gesture == Gesture.TextMove) { _gesture = Gesture.None; return; }
            if (_gesture == Gesture.AnnotateResize || _gesture == Gesture.AnnotateMove) { RestoreAnnotationTransform(); _gesture = Gesture.None; return; }
            if (_gesture == Gesture.Move || _gesture == Gesture.Resize || _gesture == Gesture.Select) RestoreSelection();
            else if (_gesture == Gesture.Annotate) { _preview = null; _annotationLayer.Preview = null; _annotationLayer.InvalidateVisual(); }
            _gesture = Gesture.None;
            UpdateSelectionVisual();
            UpdateAnnotationSelectionVisual();
            if (_hasSelection) RebuildToolbar();
        }

        private bool HandlePointerDown(int px, int py)
        {
            if (_recordPreparing || _recordPrompt != null) return false;
            ResetStatus();
            int cx = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            int cy = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
            _cursorX = cx; _cursorY = cy;
            if (_textEditing)
            {
                if (TryBeginTextHandleGesture(cx, cy)) return true;
                CommitActiveText();
            }
            // Text annotations are editable at any time (not just the last one): clicking an old
            // text with the Text tool or no active tool re-opens that annotation's editor.
            if (_tool == ScreenshotTool.Text || _tool == ScreenshotTool.None)
            {
                ScreenshotAnnotation hitText = HitTextAnnotation(cx, cy);
                if (hitText != null) { BeginEditExistingText(hitText); return true; }
            }
            // The last non-text annotation has Snipaste-style handles; handles and selection-box
            // handles take priority over moving the annotation body or starting a new stroke.
            if (_tool != ScreenshotTool.Eraser && TryBeginAnnotationHandleGesture(cx, cy)) return true;
            if (_hasSelection)
            {
                ScreenshotHandle h = HitHandle(cx, cy);
                if (h != ScreenshotHandle.None)
                {
                    _gesture = Gesture.Resize; _handle = h;
                    _gestureStartX = cx; _gestureStartY = cy; _gestureStartRect = _selection;
                    return true;
                }
            }
            if (_tool != ScreenshotTool.Text && _tool != ScreenshotTool.Eraser && TryBeginAnnotationMoveGesture(cx, cy)) return true;
            if (_hasSelection)
            {
                if (_tool != ScreenshotTool.None)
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
            // An outside click replaces the previous selection only if it becomes a drag.
            _gestureStartRect = _hasSelection ? _selection : Int32Rect.Empty;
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
            if (_gesture == Gesture.TextScale) { UpdateTextScale(cx, cy); return; }
            if (_gesture == Gesture.TextRotate) { UpdateTextRotate(cx, cy); return; }
            if (_gesture == Gesture.TextMove) { UpdateTextMove(cx, cy); return; }
            if (_gesture == Gesture.AnnotateResize) { UpdateAnnotationResize(cx, cy); return; }
            if (_gesture == Gesture.AnnotateMove) { UpdateAnnotationMove(cx, cy); return; }
            if (_gesture == Gesture.Select || _gesture == Gesture.Resize || _gesture == Gesture.Move)
            {
                if (_gesture == Gesture.Resize) UpdateResize(cx, cy);
                if (_gesture == Gesture.Move) UpdateMove(cx, cy);
                QueueSelectionFrame();
                return;
            }
            if (_gesture == Gesture.Annotate) { UpdateAnnotationPreview(cx, cy); return; }
            UpdateHoverCursor(cx, cy);
        }

        private void HandlePointerUp(int px, int py)
        {
            if (_gesture == Gesture.None) return;
            int cx = Math.Max(0, Math.Min(_snapshot.PixelWidth, px));
            int cy = Math.Max(0, Math.Min(_snapshot.PixelHeight, py));
            CancelSelectionFrame();
            // Mouse-up may precede the next render or even the final MouseMove.
            if (_gesture == Gesture.Resize) UpdateResize(cx, cy);
            else if (_gesture == Gesture.Move) UpdateMove(cx, cy);
            else if (_gesture == Gesture.AnnotateMove) UpdateAnnotationMove(cx, cy);
            else if (_gesture == Gesture.AnnotateResize) UpdateAnnotationResize(cx, cy);
            _cursorX = cx; _cursorY = cy;
            if (_gesture == Gesture.TextScale)
            {
                _gesture = Gesture.None;
                Log.Info("screenshot: text scaled font=" + FormatFontSize(_textFontSizePx) + "px box=" + (int)Math.Round(_textBoxWidthPx) + "px");
                RefocusTextEditorSoft();
                return;
            }
            if (_gesture == Gesture.TextRotate)
            {
                _gesture = Gesture.None;
                Log.Info("screenshot: text rotated angle=" + Math.Round(_textAngleDeg, 1));
                RefocusTextEditorSoft();
                return;
            }
            if (_gesture == Gesture.TextMove)
            {
                _gesture = Gesture.None;
                Log.Info("screenshot: text moved to " + Math.Round(_textAtPx.X, 1) + "," + Math.Round(_textAtPx.Y, 1));
                RefocusTextEditorSoft();
                return;
            }
            if (_gesture == Gesture.AnnotateResize || _gesture == Gesture.AnnotateMove)
            {
                bool wasResize = _gesture == Gesture.AnnotateResize;
                _gesture = Gesture.None; _annotationTransformStart = null; _annotationHandleIndex = -1;
                ScreenshotAnnotation ta = _annotations.Count > 0 ? _annotations[_annotations.Count - 1] : null;
                Log.Info("screenshot: annotation " + (wasResize ? "resized" : "moved") + " kind=" + (ta != null ? ta.Kind.ToString() : "?") + " total=" + _annotations.Count);
                UpdateAnnotationSelectionVisual();
                UpdateHoverCursor(cx, cy);
                return;
            }
            if (_gesture == Gesture.Select)
            {
                _gesture = Gesture.None;
                int x = Math.Min(_anchorX, _cursorX), y = Math.Min(_anchorY, _cursorY);
                int w = Math.Abs(_cursorX - _anchorX), h = Math.Abs(_cursorY - _anchorY);
                if (w >= 1 && h >= 1)
                {
                    _selection = new Int32Rect(x, y, w, h); _hasSelection = true;
                    Log.Info("screenshot: selection set " + w + "x" + h + " at " + x + "," + y);
                }
                else RestoreSelection();
                UpdateSelectionVisual();
                if (_hasSelection) RebuildToolbar();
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
        }

        private void UpdateMove(int px, int py)
        {
            int dx = px - _gestureStartX, dy = py - _gestureStartY;
            int nx = Clamp(_gestureStartRect.X + dx, 0, _snapshot.PixelWidth - _gestureStartRect.Width);
            int ny = Clamp(_gestureStartRect.Y + dy, 0, _snapshot.PixelHeight - _gestureStartRect.Height);
            _selection = new Int32Rect(nx, ny, _gestureStartRect.Width, _gestureStartRect.Height);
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
            UpdateAnnotationSelectionVisual();
            _gesture = Gesture.Annotate;
        }

        private void UpdateAnnotationPreview(int px, int py)
        {
            if (_preview == null) return;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (_preview.Kind == ScreenshotTool.Pencil || _preview.Kind == ScreenshotTool.Marker || _preview.Kind == ScreenshotTool.Eraser)
            {
                Point last = _preview.Points[_preview.Points.Count - 1];
                double dx = px - last.X, dy = py - last.Y;
                if (dx * dx + dy * dy >= 4.0) _preview.Points.Add(new Point(px, py));
            }
            else
            {
                double x2 = px, y2 = py;
                if (shift && (_preview.Kind == ScreenshotTool.Rectangle || _preview.Kind == ScreenshotTool.Ellipse || _preview.Kind == ScreenshotTool.Mosaic || _preview.Kind == ScreenshotTool.Blur))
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
            if (a.Kind == ScreenshotTool.Pencil || a.Kind == ScreenshotTool.Marker || a.Kind == ScreenshotTool.Eraser)
            {
                Point last = a.Points[a.Points.Count - 1];
                double dx = px - last.X, dy = py - last.Y;
                if (dx * dx + dy * dy >= 4.0) a.Points.Add(new Point(px, py));
                keep = a.Points.Count >= 2;
            }
            else if (a.Kind == ScreenshotTool.Rectangle || a.Kind == ScreenshotTool.Ellipse || a.Kind == ScreenshotTool.Mosaic || a.Kind == ScreenshotTool.Blur)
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
                _undoShouldRestoreDeletion = false;
                _annotations.Add(a);
                Log.Info("screenshot: annotation added kind=" + a.Kind + " total=" + _annotations.Count);
                _redo.Clear();
                if (_annotations.Count > 100) _annotations.RemoveAt(0);
                _annotationLayer.InvalidateVisual();
                RebuildToolbar();
            }
            else _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
        }

        // ------------------------------------------------------------------
        // inline text tool
        // ------------------------------------------------------------------
        private void BeginTextEdit(int px, int py)
        {
            BeginTextEditorAt(px, py, null, -1);
        }

        private void BeginEditExistingText(ScreenshotAnnotation a)
        {
            if (a == null || a.Kind != ScreenshotTool.Text) return;
            int idx = _annotations.IndexOf(a);
            if (idx < 0) return;
            if (_textEditing) CommitActiveText();
            _annotations.RemoveAt(idx);
            _annotationLayer.InvalidateVisual();
            _undoShouldRestoreDeletion = false;
            _tool = ScreenshotTool.Text;
            Log.Info("screenshot: edit existing text at index=" + idx + " total=" + _annotations.Count);
            BeginTextEditorAt((int)Math.Round(a.X), (int)Math.Round(a.Y), a, idx);
            if (_hasSelection) RebuildToolbar();
        }

        private void BeginTextEditorAt(int px, int py, ScreenshotAnnotation existing, int existingIndex)
        {
            if (_textEditing) CommitActiveText();
            EnsureTextDefaults();
            _gesture = Gesture.None;
            _textEditing = true;
            _editingExistingText = existing;
            _editingExistingTextIndex = existingIndex;
            double dipX, dipY, boxWidthDip;
            if (existing == null)
            {
                _textAngleDeg = 0;
                _textBoxWidthPx = TextMinWidthDip * PxPerDip;
                _textAtPx = new Point(px, py);
                dipX = px / PxPerDip; dipY = py / PxPerDip;
                double minX = 7.0, maxX = Math.Max(minX, RootW - TextMinWidthDip - 7.0);
                dipX = Math.Max(minX, Math.Min(dipX, maxX));
                dipY = Math.Max(30.0, Math.Min(dipY, Math.Max(30.0, RootH - 40.0)));
                _textAtPx = new Point(dipX * PxPerDip, dipY * PxPerDip);
            }
            else
            {
                _textBold = existing.Bold; _textItalic = existing.Italic; _textStroke = existing.TextStroke;
                _textFontFamily = string.IsNullOrEmpty(existing.FontFamily) ? PickDefaultFontFamily() : existing.FontFamily;
                _textFontSizePx = Math.Max(6.0, Math.Min(300.0, existing.FontSizePx));
                _textBoxWidthPx = Math.Max(TextMinWidthDip * PxPerDip, existing.TextWidthPx);
                _textAngleDeg = existing.AngleDeg;
                _textAtPx = new Point(existing.X, existing.Y);
                _currentColor = existing.Color;
                dipX = existing.X / PxPerDip; dipY = existing.Y / PxPerDip;
            }
            boxWidthDip = Math.Max(20.0, _textBoxWidthPx / PxPerDip);

            TextBox tb = new TextBox();
            tb.FontFamily = Ui.Font;
            tb.FontSize = Math.Max(1.0, _textFontSizePx / PxPerDip);
            tb.FontWeight = FontWeights.Normal;
            tb.Foreground = Sb(_currentColor);
            tb.Background = Brushes.Transparent;
            tb.BorderThickness = new Thickness(0);
            tb.Padding = new Thickness(0);
            tb.Width = boxWidthDip;
            tb.Height = 33;
            tb.AcceptsReturn = true;
            // Snipaste-style input: never auto-wrap. Only an explicit Enter / Shift+Enter
            // starts a new line; the box grows to show every line without any scrollbar.
            tb.TextWrapping = TextWrapping.NoWrap;
            tb.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            tb.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            tb.TextChanged += delegate { AutoSizeTextWidth(); AdjustTextHeight(tb); UpdateEditingTextPreview(); };

            Canvas root = new Canvas();
            root.Width = boxWidthDip + 14.0;
            root.Height = 30.0 + tb.Height + 7.0;
            _textEditRoot = root;
            Panel.SetZIndex(root, 10); // below toolbar (30), above selection visuals
            tb.Name = "ScreenshotTextEditor";
            _textBox = tb;
            Canvas.SetLeft(tb, 7.0); Canvas.SetTop(tb, 30.0);
            root.Children.Add(tb);
            BuildTextEditChrome();
            Canvas.SetLeft(root, dipX - 7.0); Canvas.SetTop(root, dipY - 30.0);
            _layer.Children.Add(root);
            tb.Text = existing != null ? (existing.Text ?? "") : "";
            ApplyTextStyleToEditor();
            UpdateAnnotationSelectionVisual();
            try { tb.Focus(); Keyboard.Focus(tb); } catch { }
            Dispatcher.BeginInvoke(new Action(delegate { if (_textEditing && ReferenceEquals(_textBox, tb)) { try { tb.Focus(); Keyboard.Focus(tb); } catch { } } }), DispatcherPriority.Input);
        }

        private static Border MakeTextGizmo(string glyph, double size, bool circle)
        {
            Border b = new Border();
            b.Width = size; b.Height = size;
            b.Background = Brushes.White;
            b.BorderBrush = BlueBrush;
            b.BorderThickness = new Thickness(1.2);
            b.CornerRadius = new CornerRadius(circle ? size / 2.0 : 2.0);
            b.SnapsToDevicePixels = true;
            b.IsHitTestVisible = false;
            TextBlock t = new TextBlock();
            t.Text = glyph;
            t.FontFamily = new FontFamily("Segoe UI Symbol");
            t.FontSize = circle ? 11.0 : 9.5;
            t.Foreground = BlueBrush;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            b.Child = t;
            return b;
        }

        private void BuildTextEditChrome()
        {
            if (_textEditRoot == null) return;
            _textEditBorder = new Border();
            _textEditBorder.BorderBrush = BlueBrush;
            _textEditBorder.BorderThickness = new Thickness(1);
            _textEditBorder.Background = Brushes.Transparent;
            _textEditBorder.IsHitTestVisible = false;
            _textEditRoot.Children.Add(_textEditBorder);
            // 0 = top-left scale, 1 = top-right close (blue X), 2 = bottom-left scale, 3 = bottom-right scale.
            string[] glyphs = new string[] { "↖", "✕", "↙", "↘" };
            _textScaleHandles = new Border[4];
            for (int i = 0; i < 4; i++)
            {
                Border h = MakeTextGizmo(glyphs[i], 14.0, false);
                if (i == 1)
                {
                    h.Background = BlueBrush;
                    TextBlock closeGlyph = h.Child as TextBlock;
                    if (closeGlyph != null) { closeGlyph.Foreground = WhiteBrush; closeGlyph.FontSize = 10.0; }
                }
                _textScaleHandles[i] = h;
                _textEditRoot.Children.Add(h);
            }
            _textRotateHandle = MakeTextGizmo("⟳", 20.0, true);
            _textEditRoot.Children.Add(_textRotateHandle);
            LayoutTextEditChrome();
        }

        private void LayoutTextEditChrome()
        {
            if (_textEditRoot == null || _textBox == null) return;
            double boxWidthDip = Math.Max(20.0, _textBoxWidthPx / PxPerDip);
            double boxH = Math.Max(10.0, _textBox.Height);
            const double padL = 7.0, padT = 30.0, padR = 7.0, padB = 7.0;
            _textEditRoot.Width = boxWidthDip + padL + padR;
            _textEditRoot.Height = boxH + padT + padB;
            _textBox.Width = boxWidthDip;
            Canvas.SetLeft(_textBox, padL); Canvas.SetTop(_textBox, padT);
            if (_textEditBorder != null)
            {
                Canvas.SetLeft(_textEditBorder, padL - 2.0); Canvas.SetTop(_textEditBorder, padT - 2.0);
                _textEditBorder.Width = boxWidthDip + 4.0; _textEditBorder.Height = boxH + 4.0;
            }
            if (_textScaleHandles != null)
            {
                double hs = 14.0;
                double[] hx = new double[] { padL - hs / 2.0, padL + boxWidthDip - hs / 2.0, padL - hs / 2.0, padL + boxWidthDip - hs / 2.0 };
                double[] hy = new double[] { padT - hs / 2.0, padT - hs / 2.0, padT + boxH - hs / 2.0, padT + boxH - hs / 2.0 };
                for (int i = 0; i < 4; i++) { Canvas.SetLeft(_textScaleHandles[i], hx[i]); Canvas.SetTop(_textScaleHandles[i], hy[i]); }
            }
            if (_textRotateHandle != null)
            {
                Canvas.SetLeft(_textRotateHandle, padL + boxWidthDip / 2.0 - 10.0);
                Canvas.SetTop(_textRotateHandle, 1.0);
            }
            Canvas.SetLeft(_textEditRoot, _textAtPx.X / PxPerDip - padL);
            Canvas.SetTop(_textEditRoot, _textAtPx.Y / PxPerDip - padT);
            _textEditRoot.RenderTransform = new RotateTransform(_textAngleDeg, padL + boxWidthDip / 2.0, padT + boxH / 2.0);
            UpdateEditingTextPreview();
        }

        private const int TextHitNone = 0, TextHitRotate = 1, TextHitClose = 2, TextHitTL = 3, TextHitBL = 4, TextHitBR = 5, TextHitEdge = 6;

        private int HitTextHandle(int px, int py)
        {
            if (!_textEditing || _textBox == null || _textEditRoot == null) return TextHitNone;
            double W = _textBoxWidthPx;
            double H = Math.Max(1.0, _textBox.Height * PxPerDip);
            double cx = _textAtPx.X + W / 2.0, cy = _textAtPx.Y + H / 2.0;
            double rad = _textAngleDeg * Math.PI / 180.0;
            double cos = Math.Cos(rad), sin = Math.Sin(rad);
            double dx = px - cx, dy = py - cy;
            double ux = cos * dx + sin * dy;
            double uy = -sin * dx + cos * dy;
            double radius = 11.0 * PxPerDip;
            double best = radius * radius;
            int corner = -1;
            double[] hx = new double[] { -W / 2.0, W / 2.0, -W / 2.0, W / 2.0 };
            double[] hy = new double[] { -H / 2.0, -H / 2.0, H / 2.0, H / 2.0 };
            for (int i = 0; i < 4; i++)
            {
                double ddx = ux - hx[i], ddy = uy - hy[i];
                double d2 = ddx * ddx + ddy * ddy;
                if (d2 <= best) { best = d2; corner = i; }
            }
            if (corner == 0) return TextHitTL;
            if (corner == 1) return TextHitClose;
            if (corner == 2) return TextHitBL;
            if (corner == 3) return TextHitBR;
            // Rotation handle sits above the top-centre; its centre is 19 DIP above the text top edge.
            double rx = 0.0, ry = -H / 2.0 - 19.0 * PxPerDip;
            double rdx = ux - rx, rdy = uy - ry;
            double rr = 14.0 * PxPerDip;
            if (rdx * rdx + rdy * rdy <= rr * rr) return TextHitRotate;
            // A 6 DIP band just outside the input box (covers the drawn border plus a comfortable grab margin).
            bool insideBox = Math.Abs(ux) <= W / 2.0 && Math.Abs(uy) <= H / 2.0;
            double band = 6.0 * PxPerDip;
            if (!insideBox && Math.Abs(ux) <= W / 2.0 + band && Math.Abs(uy) <= H / 2.0 + band) return TextHitEdge;
            return TextHitNone;
        }

        private bool TryBeginTextHandleGesture(int px, int py)
        {
            int hit = HitTextHandle(px, py);
            if (hit == TextHitNone) return false;
            if (hit == TextHitClose)
            {
                Log.Info("screenshot: text close handle");
                CancelActiveText();
                return true;
            }
            double W = _textBoxWidthPx;
            double H = Math.Max(1.0, _textBox.Height * PxPerDip);
            double cx = _textAtPx.X + W / 2.0, cy = _textAtPx.Y + H / 2.0;
            if (hit == TextHitRotate)
            {
                _gesture = Gesture.TextRotate;
                _textGestureCenterX = cx; _textGestureCenterY = cy;
                _textGestureStartPointerAngle = Math.Atan2(py - cy, px - cx) * 180.0 / Math.PI;
                _textGestureStartAngle = _textAngleDeg;
                return true;
            }
            if (hit == TextHitEdge)
            {
                _gesture = Gesture.TextMove;
                _textGestureStartX = px; _textGestureStartY = py;
                _textMoveStartX = _textAtPx.X; _textMoveStartY = _textAtPx.Y;
                return true;
            }
            _gesture = Gesture.TextScale;
            _textGestureStartFont = _textFontSizePx;
            _textGestureCenterX = cx; _textGestureCenterY = cy;
            double gdx = px - cx, gdy = py - cy;
            _textGestureStartDist = Math.Max(1.0, Math.Sqrt(gdx * gdx + gdy * gdy));
            return true;
        }

        private void UpdateTextScale(int px, int py)
        {
            double dx = px - _textGestureCenterX, dy = py - _textGestureCenterY;
            double dist = Math.Max(1.0, Math.Sqrt(dx * dx + dy * dy));
            double factor = dist / _textGestureStartDist;
            double newFont = Math.Max(6.0, Math.Min(300.0, Math.Round(_textGestureStartFont * factor, 1)));
            if (Math.Abs(newFont - _textFontSizePx) > 0.01)
            {
                _textFontSizePx = newFont;
                if (_textBox != null)
                {
                    _textBox.FontSize = Math.Max(1.0, newFont / PxPerDip);
                    ApplyTextStyleToEditor(); // auto width + height + live preview
                    // Scaling is centred on the input box's geometric centre: keep the centre fixed,
                    // expanding/shrinking equally on both sides instead of anchoring at the top-left.
                    _textAtPx = new Point(_textGestureCenterX - _textBoxWidthPx / 2.0,
                        _textGestureCenterY - (_textBox.Height * PxPerDip) / 2.0);
                    LayoutTextEditChrome();
                }
                SetTextSizeComboText();
                LayoutTextEditChrome();
            }
        }

        private void UpdateTextRotate(int px, int py)
        {
            double cur = Math.Atan2(py - _textGestureCenterY, px - _textGestureCenterX) * 180.0 / Math.PI;
            double ang = _textGestureStartAngle + (cur - _textGestureStartPointerAngle);
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) ang = Math.Round(ang / 15.0) * 15.0;
            while (ang > 180.0) ang -= 360.0;
            while (ang < -180.0) ang += 360.0;
            _textAngleDeg = ang;
            LayoutTextEditChrome();
        }

        private double MeasureUnwrappedTextWidthPx(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0.0;
            try
            {
                FontFamily family = string.IsNullOrEmpty(_textFontFamily) ? Ui.Font : new FontFamily(_textFontFamily);
                Typeface tf = new Typeface(family, _textItalic ? FontStyles.Italic : FontStyles.Normal, _textBold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
                string norm = text.Replace("\r\n", "\n").Replace('\r', '\n');
                FormattedText ft = new FormattedText(norm, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, Math.Max(1.0, _textFontSizePx), Brushes.Black, 1.0);
                return ft.WidthIncludingTrailingWhitespace;
            }
            catch { return 0.0; }
        }

        private void AutoSizeTextWidth()
        {
            if (!_textEditing || _textBox == null) return;
            double measured = MeasureUnwrappedTextWidthPx(_textBox.Text ?? "");
            double minPx = TextMinWidthDip * PxPerDip;
            double padPx = 12.0 * PxPerDip;
            // No upper clamp: the longest logical line may grow arbitrarily wide, so the
            // editor never wraps implicitly. Only user-typed newlines start a new line.
            double target = Math.Max(minPx, measured + padPx);
            if (Math.Abs(target - _textBoxWidthPx) < 0.3) return;
            _textBoxWidthPx = target;
            _textBox.Width = Math.Max(1.0, target / PxPerDip);
            LayoutTextEditChrome();
        }

        private ScreenshotAnnotation MakeTextAnnotation(TextBox tb)
        {
            ScreenshotAnnotation a = new ScreenshotAnnotation();
            a.Kind = ScreenshotTool.Text; a.Text = tb.Text ?? ""; a.X = _textAtPx.X; a.Y = _textAtPx.Y;
            a.FontSizePx = _textFontSizePx; a.TextWidthPx = _textBoxWidthPx;
            a.FontFamily = _textFontFamily; a.Bold = _textBold; a.Italic = _textItalic; a.TextStroke = _textStroke;
            a.AngleDeg = _textAngleDeg;
            a.CenterX = _textAtPx.X + _textBoxWidthPx / 2.0;
            a.CenterY = _textAtPx.Y + (tb.Height * PxPerDip) / 2.0;
            a.Color = _currentColor; a.WidthPx = _strokeWidth;
            return a;
        }

        private void UpdateEditingTextPreview()
        {
            if (_annotationLayer == null) return;
            if (!_textEditing || _textBox == null || !_textStroke || string.IsNullOrEmpty(_textBox.Text))
            {
                _annotationLayer.Preview = null;
                _annotationLayer.InvalidateVisual();
                return;
            }
            // Real live outlined text, rendered by the same renderer as the committed annotation.
            _annotationLayer.Preview = MakeTextAnnotation(_textBox);
            _annotationLayer.InvalidateVisual();
        }

        private void UpdateTextMove(int px, int py)
        {
            double dx = px - _textGestureStartX, dy = py - _textGestureStartY;
            _textAtPx = new Point(_textMoveStartX + dx, _textMoveStartY + dy);
            LayoutTextEditChrome();
        }

        private double MeasureTextHeightDip(string text)
        {
            if (string.IsNullOrEmpty(text)) text = " ";
            try
            {
                FontFamily family = string.IsNullOrEmpty(_textFontFamily) ? Ui.Font : new FontFamily(_textFontFamily);
                Typeface tf = new Typeface(family, _textItalic ? FontStyles.Italic : FontStyles.Normal, _textBold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
                string norm = text.Replace("\r\n", "\n").Replace('\r', '\n');
                // FormattedText does not count the empty line after a trailing newline, while
                // the TextBox (and its caret) does. Measure that line too so Enter at the end
                // grows the box instead of clipping the new line.
                if (norm.EndsWith("\n")) norm += " ";
                FormattedText ft = new FormattedText(norm, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, Math.Max(1.0, _textFontSizePx), Brushes.Black, 1.0);
                return ft.Height / PxPerDip;
            }
            catch { return _textFontSizePx / PxPerDip * 1.3; }
        }

        private void AdjustTextHeight(TextBox tb)
        {
            try
            {
                // No wrap and no maximum height: the box follows the real line count (including
                // trailing empty lines) plus a small 4 DIP padding, so every line stays visible
                // and the TextBox never needs an internal scrollbar.
                double measuredDip = MeasureTextHeightDip(tb.Text ?? "");
                _textMeasuredHeightDip = measuredDip;
                double hDip = Math.Max(18.0, measuredDip + 4.0);
                tb.Height = hDip;
            }
            catch { }
            LayoutTextEditChrome();
        }

        private void CommitActiveText()
        {
            if (!_textEditing) return;
            TextBox tb = _textBox;
            Canvas root = _textEditRoot;
            ScreenshotAnnotation editingExisting = _editingExistingText;
            int editingIndex = _editingExistingTextIndex;
            _editingExistingText = null; _editingExistingTextIndex = -1;
            _textBox = null; _textEditing = false;
            if (_gesture == Gesture.TextScale || _gesture == Gesture.TextRotate) _gesture = Gesture.None;
            if (tb != null)
            {
                string text = tb.Text ?? "";
                if (text.Trim().Length > 0)
                {
                    ScreenshotAnnotation a = MakeTextAnnotation(tb);
                    if (editingExisting != null)
                    {
                        int idx = Math.Max(0, Math.Min(editingIndex, _annotations.Count));
                        _annotations.Insert(idx, a);
                        Log.Info("screenshot: text annotation updated index=" + idx + " total=" + _annotations.Count);
                    }
                    else
                    {
                        _annotations.Add(a);
                        Log.Info("screenshot: annotation added kind=" + a.Kind + " total=" + _annotations.Count);
                    }
                    Log.Info("screenshot: text style font=" + _textFontFamily + " size=" + FormatFontSize(_textFontSizePx) + "px bold=" + _textBold + " italic=" + _textItalic + " stroke=" + _textStroke + " angle=" + Math.Round(_textAngleDeg, 1) + " width=" + Math.Round(_textBoxWidthPx, 1));
                    _redo.Clear();
                    _undoShouldRestoreDeletion = false;
                    if (_annotations.Count > 100) _annotations.RemoveAt(0);
                }
                else if (editingExisting != null)
                {
                    Log.Info("screenshot: existing text annotation removed (empty) total=" + _annotations.Count);
                }
            }
            if (root != null) { try { _layer.Children.Remove(root); } catch { } }
            _textEditRoot = null; _textEditBorder = null; _textScaleHandles = null; _textRotateHandle = null;
            _annotationLayer.Preview = null;
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
            if (_hasSelection) RebuildToolbar();
            ActivateAndFocus();
            UpdateHoverCursor(_cursorX, _cursorY);
        }

        private void CancelActiveText()
        {
            if (!_textEditing) return;
            TextBox tb = _textBox;
            Canvas root = _textEditRoot;
            ScreenshotAnnotation editingExisting = _editingExistingText;
            int editingIndex = _editingExistingTextIndex;
            _editingExistingText = null; _editingExistingTextIndex = -1;
            _textBox = null; _textEditing = false;
            if (_gesture == Gesture.TextScale || _gesture == Gesture.TextRotate) _gesture = Gesture.None;
            _textEditRoot = null; _textEditBorder = null; _textScaleHandles = null; _textRotateHandle = null;
            if (root != null) { try { _layer.Children.Remove(root); } catch { } }
            else if (tb != null) { try { _layer.Children.Remove(tb); } catch { } }
            if (editingExisting != null)
            {
                int idx = Math.Max(0, Math.Min(editingIndex, _annotations.Count));
                _annotations.Insert(idx, editingExisting);
                Log.Info("screenshot: text edit cancelled, restored original text at index=" + idx);
            }
            _annotationLayer.Preview = null; _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
            ActivateAndFocus();
            UpdateHoverCursor(_cursorX, _cursorY);
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_closing) return;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (_videoMode)
            {
                e.Handled = true;
                if (e.Key == Key.Escape) RaiseCancel();
                else if (!_recordPreparing && _recordPrompt == null && _gesture == Gesture.None &&
                    (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down))
                    NudgeSelection(e.Key, ctrl, shift);
                return;
            }
            if (_textEditing)
            {
                if (ctrl && !shift && e.Key == Key.B) { e.Handled = true; ToggleTextBold(); return; }
                if (ctrl && !shift && e.Key == Key.I) { e.Handled = true; ToggleTextItalic(); return; }
                if (e.Key == Key.Escape) { e.Handled = true; CancelActiveText(); }
                else if (e.Key == Key.Enter && ctrl) { e.Handled = true; CommitActiveText(); }
                return;
            }
            if (e.Key == Key.Delete && ActiveAnnotation != null) { e.Handled = true; DeleteActiveAnnotation(); return; }
            if (e.Key == Key.Escape) { e.Handled = true; RaiseCancel(); return; }
            if (e.Key == Key.Enter) { if (_hasSelection) { e.Handled = true; RaiseCopy(); } return; }
            if (e.Key == Key.C && ctrl) { if (_hasSelection) { e.Handled = true; RaiseCopy(); } return; }
            if (e.Key == Key.S && ctrl) { if (_hasSelection) { e.Handled = true; RaiseSave(); } return; }
            if (e.Key == Key.T && ctrl) { if (_hasSelection) { e.Handled = true; RaisePin(); } return; }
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
                else if (e.Key == Key.M) { ActivateToolGroup("mosaic"); e.Handled = true; }
                else if (e.Key == Key.E) { ActivateToolGroup("eraser"); e.Handled = true; }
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

        private void RaiseCopy() { if (!_videoMode && !_closing && _hasSelection && _gesture == Gesture.None) { Action a = CopyRequested; if (a != null) a(); } }
        private void RaisePin() { if (!_videoMode && !_closing && _hasSelection && _gesture == Gesture.None && _selection.Width > 0 && _selection.Height > 0) { Action a = PinRequested; if (a != null) a(); } }
        private void RaiseSave() { if (!_videoMode && !_closing && _hasSelection && _gesture == Gesture.None) { Action a = SaveRequested; if (a != null) a(); } }
        private void RaiseCancel() { if (!_closing && !HandleRecordingCancel()) RequestClose(); }
        private void RequestClose() { Action a = CancelRequested; if (a != null) a(); }

        /// <summary>
        /// Global pin hotkey while the screenshot overlay is open: behave like the pin button
        /// (commit an active text edit first, then pin the current selection).
        /// </summary>
        public bool TryPinFromShortcut()
        {
            if (_closing || _videoMode) return false;
            if (_textEditing) CommitActiveText();
            if (!_hasSelection || _gesture != Gesture.None || _selection.Width <= 0 || _selection.Height <= 0) return false;
            RaisePin();
            return true;
        }

        public void CloseSilently()
        {
            _closing = true;
            CancelSelectionFrame();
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
                case "video-mode": SelectMode(true); return _videoMode;
                case "capture-mode": SelectMode(false); return !_videoMode;
                case "record-start": RequestRecording(); return _videoMode;
                case "speaker": ToggleSound(false); return _videoMode;
                case "mic": ToggleSound(true); return _videoMode;
                case "copy": RaiseCopy(); return true;
                case "pin": RaisePin(); return true;
                case "save": RaiseSave(); return true;
                case "cancel": RaiseCancel(); return true;
                default: return false;
            }
        }

        public bool DevActivateTool(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n == "pin") return false;
            if (n == "shape") { ActivateToolGroup("shape"); return true; }
            if (n == "arrow") { ActivateToolGroup("arrow"); return true; }
            if (n == "pencil") { ActivateToolGroup("pencil"); return true; }
            if (n == "marker") { ActivateToolGroup("marker"); return true; }
            if (n == "text") { ActivateToolGroup("text"); return true; }
            if (n == "mosaic") { ActivateToolGroup("mosaic"); return true; }
            if (n == "blur") { SetTool(ScreenshotTool.Blur); return true; }
            if (n == "eraser") { ActivateToolGroup("eraser"); return true; }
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
        public bool DevSetTypingText(string text)
        {
            if (!_textEditing || _textBox == null) return false;
            _textBox.Text = text ?? "";
            _textBox.CaretIndex = _textBox.Text.Length; // dev typing behaves like a user typing at the end
            return true;
        }
        public bool DevRaiseKey(string key)
        {
            if (_textBox == null || !string.Equals(key, "Enter", StringComparison.OrdinalIgnoreCase)) return false;
            PresentationSource source = PresentationSource.FromVisual(_textBox);
            if (source == null) return false;
            KeyEventArgs preview = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter);
            preview.RoutedEvent = Keyboard.PreviewKeyDownEvent;
            _textBox.RaiseEvent(preview);
            if (preview.Handled) return false;
            KeyEventArgs down = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter);
            down.RoutedEvent = Keyboard.KeyDownEvent;
            _textBox.RaiseEvent(down);
            return down.Handled;
        }
        public bool DevSetTextAndCommit(string text)
        {
            if (!_textEditing || _textBox == null) return false;
            _textBox.Text = text ?? "";
            CommitActiveText();
            return true;
        }
        public string CursorName
        {
            get
            {
                Cursor c = Cursor;
                if (c == Cursors.IBeam) return "IBeam";
                if (c == Cursors.SizeNWSE) return "SizeNWSE";
                if (c == Cursors.SizeNESW) return "SizeNESW";
                if (c == Cursors.Hand) return "Hand";
                if (c == Cursors.Arrow) return "Arrow";
                if (c == Cursors.Cross) return "Cross";
                if (c == Cursors.SizeAll) return "SizeAll";
                if (c == Cursors.SizeWE) return "SizeWE";
                if (c == Cursors.SizeNS) return "SizeNS";
                return "Other";
            }
        }
        public bool TextEditing { get { return _textEditing; } }
        public bool TextBold { get { return _textBold; } }
        public bool TextItalic { get { return _textItalic; } }
        public bool TextStroke { get { return _textStroke; } }
        public string TextFontFamily
        {
            get { return _textFontFamily ?? (_textFontFamily = ResolveInitialFontFamily(_initialTextFontFamily)); }
        }
        public double TextFontSizePx { get { return _textFontSizePx; } }
        public double TextBoxWidthPx { get { return _textBoxWidthPx; } }
        public double TextMeasuredHeightDip { get { return _textMeasuredHeightDip; } }
        public double TextBoxExtentHeightDip { get { return _textBox != null ? _textBox.ExtentHeight : 0.0; } }
        public double TextBoxExtentWidthDip { get { return _textBox != null ? _textBox.ExtentWidth : 0.0; } }
        public double TextBoxViewportHeightDip { get { return _textBox != null ? _textBox.ViewportHeight : 0.0; } }
        public double TextBoxViewportWidthDip { get { return _textBox != null ? _textBox.ViewportWidth : 0.0; } }
        public string TextBoxTextWrapping { get { return _textBox != null ? _textBox.TextWrapping.ToString() : ""; } }
        public string TextBoxVerticalScrollBarVisibility { get { return _textBox != null ? _textBox.VerticalScrollBarVisibility.ToString() : ""; } }
        public string TextBoxHorizontalScrollBarVisibility { get { return _textBox != null ? _textBox.HorizontalScrollBarVisibility.ToString() : ""; } }
        public int TextBoxLineCount { get { return _textBox != null ? _textBox.LineCount : 0; } }
        public double ToolbarLeftDip { get { if (_toolbarStack == null) return 0.0; double v = Canvas.GetLeft(_toolbarStack); return double.IsNaN(v) ? 0.0 : v; } }
        public double MainToolbarWidthDip { get { return _toolbarStack != null && _toolbarStack.Children.Count > 0 ? ((FrameworkElement)_toolbarStack.Children[0]).DesiredSize.Width : 0.0; } }
        public double TextAngleDeg { get { return _textAngleDeg; } }
        public double TextBoxHeightPx { get { return _textBox != null ? _textBox.Height * PxPerDip : 0; } }
        public double TextCenterX { get { return _textAtPx.X + _textBoxWidthPx / 2.0; } }
        public double TextCenterY { get { return _textAtPx.Y + TextBoxHeightPx / 2.0; } }
        public void DevToggleTextBold() { ToggleTextBold(); }
        public void DevToggleTextItalic() { ToggleTextItalic(); }
        public void DevToggleTextStroke() { ToggleTextStroke(); }
        public void DevSetTextFontFamily(string family) { SetTextFontFamily(family); if (_hasSelection) RebuildToolbar(); }
        public void DevSetTextFontSize(double px) { SetTextFontSize(px); }
        public int AnnotationHandleCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < 8; i++) if (_annotationHandleEls[i] != null && _annotationHandleEls[i].Visibility == Visibility.Visible) n++;
                return n;
            }
        }
        public string ActiveAnnotationKind { get { ScreenshotAnnotation a = ActiveAnnotation; return a == null ? "none" : a.Kind.ToString(); } }
        public string EditingText { get { return _textEditing && _textBox != null ? (_textBox.Text ?? "") : ""; } }
        private static string FmtNum(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
        public string AnnotationSummary
        {
            get
            {
                List<string> parts = new List<string>();
                for (int i = 0; i < _annotations.Count; i++)
                {
                    ScreenshotAnnotation a = _annotations[i];
                    if (a.Kind == ScreenshotTool.Text)
                    {
                        double th = Math.Max(1.0, 2.0 * (a.CenterY - a.Y));
                        parts.Add("Text[" + (a.Text ?? "").Replace("\n", "\\n") + "]{x=" + FmtNum(a.X) + ",y=" + FmtNum(a.Y) + ",w=" + FmtNum(a.TextWidthPx) + ",h=" + FmtNum(th) + ",cx=" + FmtNum(a.CenterX) + ",cy=" + FmtNum(a.CenterY) + ",ang=" + FmtNum(a.AngleDeg) + ",font=" + a.FontFamily + ",size=" + FmtNum(a.FontSizePx) + ",bold=" + a.Bold + ",italic=" + a.Italic + ",stroke=" + a.TextStroke + "}");
                    }
                    else if (a.Kind == ScreenshotTool.Pencil || a.Kind == ScreenshotTool.Marker || a.Kind == ScreenshotTool.Eraser)
                    {
                        Rect b = GetAnnotationBounds(a);
                        parts.Add(a.Kind + "{x1=" + FmtNum(b.Left) + ",y1=" + FmtNum(b.Top) + ",x2=" + FmtNum(b.Right) + ",y2=" + FmtNum(b.Bottom) + ",n=" + a.Points.Count + "}");
                    }
                    else
                    {
                        parts.Add(a.Kind + "{x1=" + FmtNum(a.X1) + ",y1=" + FmtNum(a.Y1) + ",x2=" + FmtNum(a.X2) + ",y2=" + FmtNum(a.Y2) + ",filled=" + a.Filled + "}");
                    }
                }
                return string.Join("|", parts.ToArray());
            }
        }
        public bool DevDeleteActive() { if (ActiveAnnotation == null) return false; DeleteActiveAnnotation(); return true; }
        public bool DevCancelText() { if (!_textEditing) return false; CancelActiveText(); return true; }
        public double CurrentWidthPx { get { return _strokeWidth; } }
        public string CurrentColorHex { get { return HexOf(_currentColor); } }
    }
}
