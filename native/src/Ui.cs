// Ui.cs - shared WPF primitives: font helpers, vector icons and a code-templated button.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace DshGlobalSelection
{
    internal enum ButtonVariant
    {
        Primary,
        Secondary,
        Ghost,
        Toolbar,
        ToolbarAccent
    }

    internal enum ButtonTone
    {
        None,
        Success,
        Error
    }

    internal enum IconTone
    {
        MatchText,
        Accent
    }

    internal static class Ui
    {
        public static readonly FontFamily Font = new FontFamily("Segoe UI, Microsoft YaHei UI, Microsoft YaHei");
        public static readonly FontFamily MonoFont = new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI");

        // 16x16 icon geometries. Stroke icons are drawn with a ~1.9 unit pen.
        public const string IconSparkle =
            "M8 0.9 C8.46 4.55 10.35 6.44 14 6.9 C10.35 7.36 8.46 9.25 8 12.9 C7.54 9.25 5.65 7.36 2 6.9 C5.65 6.44 7.54 4.55 8 0.9 Z "
            + "M12.55 10.5 C12.74 12 13.6 12.86 15.1 13.05 C13.6 13.24 12.74 14.1 12.55 15.6 C12.36 14.1 11.5 13.24 10 13.05 C11.5 12.86 12.36 12 12.55 10.5 Z";
        public const string IconCopy =
            "M9.4 4.1 V3.5 C9.4 2.56 10.16 1.8 11.1 1.8 H12.5 C13.44 1.8 14.2 2.56 14.2 3.5 V10.0 C14.2 10.94 13.44 11.7 12.5 11.7 H11.2 "
            + "M4.9 4.1 H9.2 C10.18 4.1 10.98 4.9 10.98 5.88 V12.02 C10.98 13 10.18 13.8 9.2 13.8 H4.9 C3.92 13.8 3.12 13 3.12 12.02 V5.88 C3.12 4.9 3.92 4.1 4.9 4.1 Z";
        public const string IconCheck = "M2.8 8.55 L6.35 12.1 L13.25 4.4";
        public const string IconClose = "M3.7 3.7 L12.3 12.3 M12.3 3.7 L3.7 12.3";
        public const string IconStop = "M4.55 3.8 H11.45 C11.97 3.8 12.35 4.18 12.35 4.7 V11.3 C12.35 11.82 11.97 12.2 11.45 12.2 H4.55 C4.03 12.2 3.65 11.82 3.65 11.3 V4.7 C3.65 4.18 4.03 3.8 4.55 3.8 Z";
        public const string IconRetry = "M13.25 8 A5.25 5.25 0 1 1 11.72 4.2 M11.95 1.45 V4.65 H8.75";
        public const string IconError = "M8 1.5 A6.5 6.5 0 1 1 8 14.5 A6.5 6.5 0 1 1 8 1.5 Z M8 4.55 V8.7 M8 11.05 V11.12";
        public const string IconSpinner = "M8 1.5 A6.5 6.5 0 0 1 14.5 8";
        public const string IconTranslate = "M2.4 3.2 H8.2 M5.3 1.8 V3.2 M7.4 3.2 C7.05 6.0 5.3 8.15 2.2 9.5 M3.8 5.2 C4.35 7.0 5.8 8.5 8.2 9.5 M8.9 14 L11.25 8.2 H12.1 L14.45 14 M9.7 12.05 H13.65";
        public const string IconHistory = "M8 2.2 A5.8 5.8 0 1 1 2.2 8.05 M8 4.6 V8.2 L10.65 9.75";
        public const string IconSave =
            "M8 2.1 V10.0 M4.65 6.85 L8 10.2 L11.35 6.85 M2.9 13.4 H13.1";
        public const string IconTrash = "M3.2 4.5 H12.8 M6 4.5 V3.2 C6 2.72 6.32 2.4 6.8 2.4 H9.2 C9.68 2.4 10 2.72 10 3.2 V4.5 M4.45 4.5 L5.15 13.05 C5.22 13.68 5.74 14.2 6.37 14.2 H9.63 C10.26 14.2 10.78 13.68 10.85 13.05 L11.55 4.5 M6.7 7.15 V11.45 M9.3 7.15 V11.45";

        public static TextBlock Text(string text, double size, FontWeight weight, Brush fg)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text ?? "";
            tb.FontFamily = Font;
            tb.FontSize = size;
            tb.FontWeight = weight;
            tb.Foreground = fg;
            tb.TextWrapping = TextWrapping.NoWrap;
            tb.VerticalAlignment = VerticalAlignment.Center;
            tb.SnapsToDevicePixels = true;
            return tb;
        }

        public static DropShadowEffect Shadow(Palette p)
        {
            DropShadowEffect e = new DropShadowEffect();
            e.Color = Color.FromRgb(0, 0, 0);
            e.BlurRadius = p.ShadowBlur;
            e.ShadowDepth = p.ShadowDepth;
            e.Direction = 270;
            e.Opacity = p.ShadowOpacity;
            e.RenderingBias = RenderingBias.Quality;
            return e;
        }

        public static void SetShadow(FrameworkElement el, Palette p)
        {
            DropShadowEffect old = el.Effect as DropShadowEffect;
            if (old == null) { el.Effect = Shadow(p); return; }
            old.BlurRadius = p.ShadowBlur;
            old.ShadowDepth = p.ShadowDepth;
            old.Opacity = p.ShadowOpacity;
        }

        /// <summary>Build a crisp 16x16 vector icon wrapped in a Viewbox.</summary>
        public static Viewbox Icon(string data, double size, bool filled, Brush brush, double thickness, out Path path)
        {
            Path p = new Path();
            p.Data = Geometry.Parse(data);
            p.StrokeThickness = thickness;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.Stroke = brush;
            p.Fill = filled ? brush : null;
            if (filled) p.StrokeThickness = 0;
            Canvas c = new Canvas();
            c.Width = 16;
            c.Height = 16;
            c.Children.Add(p);
            Viewbox vb = new Viewbox();
            vb.Width = size;
            vb.Height = size;
            vb.Stretch = Stretch.Uniform;
            vb.Child = c;
            vb.HorizontalAlignment = HorizontalAlignment.Center;
            vb.VerticalAlignment = VerticalAlignment.Center;
            vb.IsHitTestVisible = false;
            path = p;
            return vb;
        }

        public static Border Rounded(Brush background, double radius)
        {
            Border b = new Border();
            b.Background = background;
            b.CornerRadius = new CornerRadius(radius);
            b.SnapsToDevicePixels = true;
            return b;
        }
    }

    /// <summary>
    /// Button with a tiny code-built ControlTemplate (rounded Border + ContentPresenter).
    /// Hover / pressed / disabled visuals are driven from UpdateVisual so palette changes
    /// and state changes (primary -> success) apply immediately.
    /// </summary>
    internal sealed class DshButton : Button
    {
        private readonly Path _iconPath;
        private readonly TextBlock _labelText;
        private readonly StackPanel _content;
        private ButtonVariant _variant;
        private ButtonTone _tone = ButtonTone.None;
        private IconTone _iconTone = IconTone.MatchText;
        private bool _iconFilled;
        private bool _pressed;
        private bool _hover;
        private bool _iconOnly;
        private Palette _palette;

        public DshButton(Palette palette, ButtonVariant variant, string label, string iconData, bool iconFilled,
            double iconSize, double height, double radius, Thickness padding, IconTone iconTone, bool focusable)
        {
            _palette = palette;
            _variant = variant;
            _iconTone = iconTone;
            _iconFilled = iconFilled;
            Focusable = focusable;
            IsTabStop = focusable;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            HorizontalContentAlignment = HorizontalAlignment.Center;
            VerticalContentAlignment = VerticalAlignment.Center;
            Height = height;
            MinWidth = 0;
            MinHeight = 0;
            OverridesDefaultStyle = true;
            FocusVisualStyle = null;

            // ---- template ----
            FrameworkElementFactory borderF = new FrameworkElementFactory(typeof(Border));
            borderF.Name = "bd";
            borderF.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            borderF.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            borderF.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            borderF.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            borderF.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            borderF.SetValue(Border.SnapsToDevicePixelsProperty, true);
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(Button.ContentProperty));
            cp.SetValue(ContentPresenter.ContentTemplateProperty, new TemplateBindingExtension(Button.ContentTemplateProperty));
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, false);
            borderF.AppendChild(cp);
            ControlTemplate tpl = new ControlTemplate(typeof(DshButton));
            tpl.VisualTree = borderF;
            Template = tpl;

            // ---- content ----
            _content = new StackPanel();
            _content.Orientation = Orientation.Horizontal;
            _content.VerticalAlignment = VerticalAlignment.Center;
            _content.HorizontalAlignment = HorizontalAlignment.Center;
            Viewbox vb = Ui.Icon(iconData, iconSize, iconFilled, Brushes.White, 1.9, out _iconPath);
            _iconPath.Name = "ico";
            _labelText = Ui.Text(label, 13, FontWeights.Medium, Brushes.White);
            _labelText.Margin = new Thickness(6, 0, 0, 0);
            _labelText.LineHeight = 18;
            _content.Children.Add(vb);
            _content.Children.Add(_labelText);
            Content = _content;
            Padding = padding;
            _iconOnly = false;
            IsEnabledChanged += delegate { UpdateVisual(); };
            UpdateVisual();
        }

        public ButtonVariant Variant { get { return _variant; } }
        public ButtonTone Tone { get { return _tone; } }
        public string Label { get { return _labelText.Text; } }

        public void ApplyPalette(Palette p)
        {
            _palette = p;
            UpdateVisual();
        }

        public void SetLabel(string text, string iconData, bool iconFilled)
        {
            _labelText.Text = text ?? "";
            _iconFilled = iconFilled;
            _iconPath.Data = Geometry.Parse(iconData);
            UpdateVisual();
        }

        public void SetOnlyIcon(string iconData, bool iconFilled, string tooltip)
        {
            _iconOnly = true;
            _labelText.Visibility = Visibility.Collapsed;
            _iconPath.Data = Geometry.Parse(iconData);
            _iconFilled = iconFilled;
            ToolTip = tooltip;
            UpdateVisual();
        }

        public void SetVariant(ButtonVariant v) { _variant = v; UpdateVisual(); }
        public void SetTone(ButtonTone t) { _tone = t; UpdateVisual(); }

        /// <summary>Programmatic click (used by --dev test hooks; honours IsEnabled).</summary>
        public void PerformClick()
        {
            if (!IsEnabled) return;
            RaiseEvent(new RoutedEventArgs(Button.ClickEvent, this));
        }

        protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); _hover = true; UpdateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); _hover = false; UpdateVisual(); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            _pressed = true;
            UpdateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            _pressed = false;
            UpdateVisual();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            _pressed = false;
            UpdateVisual();
        }

        private static Brush TransparentBrush
        {
            get { return Brushes.Transparent; }
        }

        private void UpdateVisual()
        {
            Palette p = _palette;
            if (p == null) return;
            bool enabled = IsEnabled;
            bool hover = _hover && enabled;
            bool pressed = _pressed && enabled && hover;

            Brush bg, fg, border;
            switch (_variant)
            {
                case ButtonVariant.Primary:
                    bg = p.AccentStrong; fg = p.OnAccent; border = p.AccentStrong;
                    if (hover) bg = p.AccentHover;
                    if (pressed) bg = p.AccentPressed;
                    break;
                case ButtonVariant.Secondary:
                    bg = p.ButtonBg; fg = p.ButtonText; border = p.ButtonBorder;
                    if (hover) bg = p.ButtonHover;
                    if (pressed) bg = p.ButtonPressed;
                    break;
                case ButtonVariant.Ghost:
                    bg = TransparentBrush; fg = p.TextSecondary; border = TransparentBrush;
                    if (hover) bg = p.CloseHover;
                    if (pressed) bg = p.ButtonBg;
                    break;
                case ButtonVariant.ToolbarAccent:
                    bg = TransparentBrush; fg = p.ToolbarText; border = TransparentBrush;
                    if (hover) bg = p.AccentSoft;
                    if (pressed) bg = p.AccentSoft;
                    break;
                default: // Toolbar
                    bg = TransparentBrush; fg = p.ToolbarText; border = TransparentBrush;
                    if (hover) bg = p.ToolbarHover;
                    if (pressed) bg = p.ToolbarHover;
                    break;
            }

            Brush iconBrush = fg;
            if (_iconTone == IconTone.Accent)
            {
                iconBrush = (_variant == ButtonVariant.ToolbarAccent || _variant == ButtonVariant.Toolbar) ? p.ToolbarAccent : p.Accent;
            }
            if (enabled && _tone == ButtonTone.Success)
            {
                iconBrush = p.SuccessText;
                if (_variant == ButtonVariant.Primary)
                {
                    bg = p.SuccessBg; border = p.SuccessBg; fg = p.OnAccent; iconBrush = p.OnAccent;
                    if (hover) bg = p.SuccessHover;
                }
                else
                {
                    fg = p.SuccessText;
                }
            }
            else if (enabled && _tone == ButtonTone.Error)
            {
                iconBrush = p.DangerText;
                if (_variant == ButtonVariant.Primary)
                {
                    bg = p.DangerBg; border = p.DangerBg; fg = p.OnAccent; iconBrush = p.OnAccent;
                    if (hover) bg = p.DangerHover;
                }
                else
                {
                    fg = p.DangerText;
                }
            }

            Background = bg;
            BorderBrush = border;
            BorderThickness = new Thickness(1);
            Foreground = fg;
            Opacity = enabled ? 1.0 : 0.42;

            _labelText.Foreground = fg;
            if (_iconFilled)
            {
                _iconPath.Fill = iconBrush;
                _iconPath.Stroke = null;
                _iconPath.StrokeThickness = 0;
            }
            else
            {
                _iconPath.Fill = null;
                _iconPath.Stroke = iconBrush;
                _iconPath.StrokeThickness = 1.9;
            }
        }
    }
}
