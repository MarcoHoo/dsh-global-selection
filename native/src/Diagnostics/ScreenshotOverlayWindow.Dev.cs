using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow
    {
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
                        Rect b = AnnotationTransform.Bounds(a);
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
