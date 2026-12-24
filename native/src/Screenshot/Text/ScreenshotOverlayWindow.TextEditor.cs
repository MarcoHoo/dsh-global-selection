using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow
    {
        private ScreenshotAnnotation _editingExistingText;
        private int _editingExistingTextIndex = -1;

        private TextBox _textBox;
        private Canvas _textEditRoot;
        private Border _textEditBorder;
        private Border[] _textScaleHandles;
        private Border _textRotateHandle;
        private bool _textEditing;
        private Point _textAtPx;

        private double _textBoxWidthPx; // current text box width in snapshot px (auto-grows with the longest line)
        private const double TextMinWidthDip = 40.0;
        private double _textAngleDeg;
        private double _textMeasuredHeightDip;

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
            if (_textEditing) CommitActiveText();
            int idx = _history.BeginTextEdit(a);
            if (idx < 0) return;
            _annotationLayer.InvalidateVisual();
            _tool = ScreenshotTool.Text;
            Log.Info("screenshot: edit existing text at index=" + idx + " total=" + _annotations.Count);
            BeginTextEditorAt((int)Math.Round(a.X), (int)Math.Round(a.Y), a, idx);
            if (_hasSelection) RebuildToolbar();
        }

        private void BeginTextEditorAt(int px, int py, ScreenshotAnnotation existing, int existingIndex)
        {
            if (_textEditing) CommitActiveText();
            EnsureTextDefaults();
            _drag.End();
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
                _textFontSizePx = Math.Max(MinFontPx, Math.Min(MaxFontPx, existing.FontSizePx));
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
            if (_drag.Kind == Gesture.TextScale || _drag.Kind == Gesture.TextRotate) _drag.End();
            if (tb != null)
            {
                string text = tb.Text ?? "";
                if (text.Trim().Length > 0)
                {
                    ScreenshotAnnotation a = MakeTextAnnotation(tb);
                    _history.Commit(a, editingExisting != null ? editingIndex : -1);
                    Log.Info("screenshot: text style font=" + _textFontFamily + " size=" + FormatFontSize(_textFontSizePx) + "px bold=" + _textBold + " italic=" + _textItalic + " stroke=" + _textStroke + " angle=" + Math.Round(_textAngleDeg, 1) + " width=" + Math.Round(_textBoxWidthPx, 1));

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
            UpdateHoverCursor(_drag.X, _drag.Y);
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
            if (_drag.Kind == Gesture.TextScale || _drag.Kind == Gesture.TextRotate) _drag.End();
            _textEditRoot = null; _textEditBorder = null; _textScaleHandles = null; _textRotateHandle = null;
            if (root != null) { try { _layer.Children.Remove(root); } catch { } }
            else if (tb != null) { try { _layer.Children.Remove(tb); } catch { } }
            if (editingExisting != null)
            {
                _history.CancelTextEdit(editingExisting, editingIndex);
                Log.Info("screenshot: text edit cancelled, restored original text at index=" + editingIndex);
            }
            _annotationLayer.Preview = null; _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
            ActivateAndFocus();
            UpdateHoverCursor(_drag.X, _drag.Y);
        }
    }
}
