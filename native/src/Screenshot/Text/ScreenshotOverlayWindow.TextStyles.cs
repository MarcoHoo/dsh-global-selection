using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow
    {
        private const double DefaultTextFontSizePx = SettingDefaults.DefaultScreenshotTextFontSize;
        private const double MinFontPx = SettingDefaults.MinScreenshotTextFontSize;
        private const double MaxFontPx = SettingDefaults.MaxScreenshotTextFontSize;
        // Persistent text style for the next/active text annotation (Snipaste text panel).
        private bool _textBold;
        private bool _textItalic;
        private bool _textStroke;
        private readonly string _initialTextFontFamily;
        private string _textFontFamily;
        private double _textFontSizePx; // physical snapshot px; dropdown and scaling use this value
        private double _initialTextFontSizePx = DefaultTextFontSizePx;

        private bool _textDefaultsReady;
        private ComboBox _textFontCombo;
        private ComboBox _textSizeCombo;
        private bool _textStyleBuilding;
        private List<string> _fontNames;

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
            foreach (string name in new[] { SettingDefaults.DefaultScreenshotTextFontFamily, "Microsoft YaHei", "Segoe UI" })
                if (names.Contains(name)) return name;
            return names[0];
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
            sizeCombo.ToolTip = UiText.Shortcut("fontSize", SettingDefaults.MinScreenshotTextFontSize
                + "–" + SettingDefaults.MaxScreenshotTextFontSize + " px");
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
            px = Math.Round(Math.Max(MinFontPx, Math.Min(MaxFontPx, px)), 1);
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
    }
}
