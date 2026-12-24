using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow
    {
        private static readonly Color SnipBlue = Color.FromRgb(0x20, 0x80, 0xF0);
        private static readonly Color SnipBg = Color.FromRgb(0xF2, 0xF2, 0xF2);
        private static readonly Color SnipIcon = Color.FromRgb(0x32, 0x32, 0x32);
        private static readonly Color SnipDisabled = Color.FromRgb(0x9A, 0x9A, 0x9A);
        private static readonly Color[] Swatches = new Color[]
        {
            C(0x000000), C(0x808080), C(0x7F0000), C(0xFF0000), C(0xFF8000), C(0xFFFF00), C(0x00C000), C(0x00B0F0), C(0x0060C0), C(0x8000C0),
            C(0xFFFFFF), C(0xC0C0C0), C(0xC09060), C(0xFFC0CB), C(0xFFD966), C(0xFFCC99), C(0xC6E0B4), C(0xB4D6E8), C(0xBDD7EE), C(0xD9C3E6)
        };
        private const int MinWidthPx = SettingDefaults.MinScreenshotStrokeWidth;
        private const int MaxWidthPx = SettingDefaults.MaxScreenshotStrokeWidth;
        private const int WidthStepPx = 1;
        private const int DefaultWidthPx = SettingDefaults.DefaultScreenshotStrokeWidth;

        private StackPanel _toolbarStack;
        private Border _stylePanel;

        private ScreenshotTool _tool = ScreenshotTool.None;
        private ScreenshotTool _lastShapeTool = ScreenshotTool.Rectangle;
        private ScreenshotTool _lastLineTool = ScreenshotTool.Arrow;
        private ScreenshotTool _lastMosaicTool = ScreenshotTool.Mosaic;
        private Color _currentColor = Swatches[3];
        private int _strokeWidth = DefaultWidthPx;
        private bool _shapeFilled;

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
    }
}
