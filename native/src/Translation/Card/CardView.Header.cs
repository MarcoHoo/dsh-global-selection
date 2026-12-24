using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DshScreenKit
{
    internal sealed partial class CardView
    {
        private Border _badge;
        private TextBlock _title;
        private Button _langButton;
        private TextBlock _langLabel;
        private Path _langChevron;
        private Border _chip;
        private TextBlock _chipText;
        private Path _dragGripVisual;
        private DshButton _closeBtn;

        private string _target = "";
        private string _targetLabel = "";
        private string _targetChoice = "auto";
        private Popup _langPopup;

        public static bool IsTargetLanguage(string code)
        {
            return UiText.TargetCode(code) != null;
        }

        public static string TargetLanguageLabel(string code)
        {
            return UiText.Target(code, null);
        }

        public string ResolvedTarget { get { return UiText.ResolvedCode(_target, _targetLabel); } }
        public string TargetLanguageChoice { get { return _targetChoice; } }
        public string LanguageButtonText { get { return _langLabel != null ? _langLabel.Text : ""; } }

        private void BuildHeader(Grid layout, Palette palette)
        {
            // ---------------- header ----------------
            Grid header = new Grid();
            header.Background = Brushes.Transparent;
            header.Cursor = Cursors.SizeAll;
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _badge = new Border();
            _badge.Width = 30;
            _badge.Height = 30;
            _badge.CornerRadius = new CornerRadius(9);
            _badge.VerticalAlignment = VerticalAlignment.Center;
            Path badgePath;
            Viewbox badgeIcon = Ui.Icon(Ui.IconSparkle, 16, true, Brushes.White, 0, out badgePath);
            _badge.Child = badgeIcon;
            Grid.SetColumn(_badge, 0);
            header.Children.Add(_badge);

            _title = Ui.Text(UiText.T("translate"), 15.5, FontWeights.SemiBold, palette.TextPrimary);
            _title.MaxWidth = 108;
            _title.TextTrimming = TextTrimming.CharacterEllipsis;
            _title.Margin = new Thickness(10, 0, 10, 0);
            _title.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_title, 1);
            header.Children.Add(_title);

            // Target-language dropdown. Looks like the old target chip but opens a
            // neutral list of languages; selecting one re-translates the current
            // card immediately and becomes the session default for later cards.
            _langLabel = Ui.Text(UiText.T("targetAuto"), 11.5, FontWeights.Medium, palette.ChipText);
            _langLabel.MaxWidth = 145;
            _langLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            _langLabel.LineHeight = 17;
            _langLabel.VerticalAlignment = VerticalAlignment.Center;
            _langChevron = new Path();
            _langChevron.Data = Geometry.Parse("M 1,2.5 L 4.5,6 L 8,2.5");
            _langChevron.Width = 9;
            _langChevron.Height = 9;
            _langChevron.Stretch = Stretch.Uniform;
            _langChevron.StrokeThickness = 1.4;
            _langChevron.StrokeStartLineCap = PenLineCap.Round;
            _langChevron.StrokeEndLineCap = PenLineCap.Round;
            _langChevron.StrokeLineJoin = PenLineJoin.Round;
            _langChevron.Stroke = palette.ChipText;
            _langChevron.VerticalAlignment = VerticalAlignment.Center;
            _langChevron.Margin = new Thickness(5, 1, 0, 0);
            _langChevron.IsHitTestVisible = false;

            StackPanel langContent = new StackPanel();
            langContent.Orientation = Orientation.Horizontal;
            langContent.VerticalAlignment = VerticalAlignment.Center;
            langContent.Children.Add(_langLabel);
            langContent.Children.Add(_langChevron);

            _langButton = new Button();
            _langButton.Content = langContent;
            _langButton.Background = palette.AccentSoft;
            _langButton.Foreground = palette.ChipText;
            _langButton.BorderThickness = new Thickness(0);
            _langButton.Padding = new Thickness(0);
            _langButton.Cursor = Cursors.Hand;
            _langButton.Focusable = true;
            _langButton.IsTabStop = true;
            _langButton.VerticalAlignment = VerticalAlignment.Center;
            _langButton.Margin = new Thickness(0, 0, 6, 0);
            ControlTemplate langTemplate = new ControlTemplate(typeof(Button));
            FrameworkElementFactory langBorder = new FrameworkElementFactory(typeof(Border));
            langBorder.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            langBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            langBorder.SetValue(Border.PaddingProperty, new Thickness(8, 4, 7, 4));
            FrameworkElementFactory langPresenter = new FrameworkElementFactory(typeof(ContentPresenter));
            langPresenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            langPresenter.SetBinding(ContentPresenter.ContentProperty, new Binding("Content") { RelativeSource = RelativeSource.TemplatedParent });
            langBorder.AppendChild(langPresenter);
            langTemplate.VisualTree = langBorder;
            _langButton.Template = langTemplate;
            _langButton.Click += delegate { ToggleLanguageMenu(); };
            _langButton.MouseEnter += delegate { try { _langButton.Opacity = 0.9; } catch { } };
            _langButton.MouseLeave += delegate { try { _langButton.Opacity = 1.0; } catch { } };
            AutomationProperties.SetName(_langButton, UiText.T("targetLabel"));
            ToolTipService.SetToolTip(_langButton, UiText.T("targetHint"));
            Grid.SetColumn(_langButton, 2);
            header.Children.Add(_langButton);

            _chip = new Border();
            _chip.CornerRadius = new CornerRadius(8);
            _chip.Padding = new Thickness(8, 4, 8, 4);
            _chip.VerticalAlignment = VerticalAlignment.Center;
            _chip.Margin = new Thickness(0, 0, 6, 0);
            _chip.Visibility = Visibility.Collapsed;
            _chipText = Ui.Text(UiText.T("translating"), 11.5, FontWeights.Medium, palette.ChipText);
            _chipText.LineHeight = 15;
            _chip.Child = _chipText;
            Grid.SetColumn(_chip, 3);
            header.Children.Add(_chip);

            // Small six-dot grip next to the title: a visible affordance that the
            // header can be dragged. It is non-interactive; the header handles the
            // press. The column-3 star spacer keeps it right-aligned before Close.
            GeometryGroup dots = new GeometryGroup();
            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 2; col++)
                {
                    dots.Children.Add(new EllipseGeometry(new Point(col == 0 ? 1.5 : 6.5, 2 + row * 5), 1.15, 1.15));
                }
            }
            _dragGripVisual = new Path();
            _dragGripVisual.Data = dots;
            _dragGripVisual.Fill = palette.TextMuted;
            _dragGripVisual.Width = 8;
            _dragGripVisual.Height = 15;
            _dragGripVisual.Stretch = Stretch.None;
            _dragGripVisual.HorizontalAlignment = HorizontalAlignment.Right;
            _dragGripVisual.VerticalAlignment = VerticalAlignment.Center;
            _dragGripVisual.Margin = new Thickness(0, 0, 5, 0);
            _dragGripVisual.IsHitTestVisible = false;
            _dragGripVisual.Opacity = 0.8;
            Grid.SetColumn(_dragGripVisual, 4);
            header.Children.Add(_dragGripVisual);

            _closeBtn = new DshButton(palette, ButtonVariant.Ghost, "", Ui.IconClose, false, 16, 28, 8,
                new Thickness(0), IconTone.MatchText, true);
            _closeBtn.Width = 28;
            _closeBtn.SetOnlyIcon(Ui.IconClose, false, UiText.Shortcut("close", "Esc"));
            _closeBtn.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(_closeBtn, UiText.T("close"));
            _closeBtn.Click += delegate
            {
                EventHandler h = CloseRequested;
                if (h != null) h(this, EventArgs.Empty);
            };
            Grid.SetColumn(_closeBtn, 5);
            header.Children.Add(_closeBtn);
            header.MouseLeftButtonDown += OnHeaderMouseLeftButtonDown;
            _title.Cursor = Cursors.SizeAll;
            _badge.Cursor = Cursors.SizeAll;
            _chip.Cursor = Cursors.SizeAll;
            ToolTipService.SetToolTip(_title, UiText.T("moveWindow"));

            Grid.SetRow(header, 0);
            layout.Children.Add(header);
        }

        private void OnHeaderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            CloseLanguageMenu();
            // Let controls inside the header (notably Close) keep their own clicks.
            DependencyObject cur = e.OriginalSource as DependencyObject;
            Grid header = sender as Grid;
            while (cur != null && !ReferenceEquals(cur, header))
            {
                if (cur is ButtonBase) return;
                cur = VisualTreeHelper.GetParent(cur);
            }
            if (e.ClickCount == 2)
            {
                e.Handled = true;
                EventHandler reset = ResetLayoutRequested;
                if (reset != null) reset(this, EventArgs.Empty);
                return;
            }
            if (e.LeftButton != MouseButtonState.Pressed) return;
            EventHandler drag = DragRequested;
            if (drag != null) drag(this, EventArgs.Empty);
        }

        /// <summary>Set the selected language for the current card (does not raise an event).</summary>
        public void SetTargetChoice(string code)
        {
            _targetChoice = UiText.TargetCode(code) ?? "auto";
            UpdateLanguageButton();
        }

        public bool LanguageMenuOpen { get { return _langPopup != null && _langPopup.IsOpen; } }
        public IntPtr LanguageMenuHandle
        {
            get
            {
                if (!LanguageMenuOpen) return IntPtr.Zero;
                var source = PresentationSource.FromVisual(_langPopup.Child) as System.Windows.Interop.HwndSource;
                return source == null ? IntPtr.Zero : source.Handle;
            }
        }

        public void CloseLanguageMenu()
        {
            try
            {
                if (_langPopup != null) _langPopup.IsOpen = false;
            }
            catch { }
        }

        private void ToggleLanguageMenu()
        {
            try
            {
                if (_langPopup == null)
                {
                    _langPopup = new Popup();
                    _langPopup.PlacementTarget = _langButton;
                    _langPopup.Placement = PlacementMode.Bottom;
                    _langPopup.StaysOpen = false;
                    _langPopup.AllowsTransparency = true;
                    _langPopup.PopupAnimation = PopupAnimation.Fade;
                    _langPopup.HorizontalOffset = -16;
                    _langPopup.VerticalOffset = -12;
                }
                if (_langPopup.IsOpen)
                {
                    _langPopup.IsOpen = false;
                    return;
                }
                var menu = new TargetLanguageMenu(_palette, _targetChoice,
                    delegate(string code) { CloseLanguageMenu(); SelectTargetLanguage(code); },
                    delegate { CloseLanguageMenu(); _langButton.Focus(); });
                if (Resources.Contains(typeof(ScrollBar))) menu.Resources[typeof(ScrollBar)] = Resources[typeof(ScrollBar)];
                menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                _langPopup.Child = menu;

                // Open above the button when there isn't enough room below
                // (cards often sit near the bottom of the screen).
                try
                {
                    Point screenTop = _langButton.PointToScreen(new Point(0, 0));
                    double scale = VisualTreeHelper.GetDpi(_langButton).PixelsPerDip;
                    if (scale <= 0.1) scale = 1.0;
                    Native.POINT probe = new Native.POINT
                    {
                        X = (int)screenTop.X,
                        Y = (int)(screenTop.Y + _langButton.ActualHeight * scale)
                    };
                    Native.RECT work, mon;
                    uint dpi;
                    if (Native.TryGetWorkArea(probe, out work, out mon, out dpi))
                    {
                        bool openBelow = probe.Y + menu.DesiredSize.Height * scale + 4 <= work.Bottom;
                        _langPopup.Placement = openBelow ? PlacementMode.Bottom : PlacementMode.Top;
                        _langPopup.VerticalOffset = openBelow ? -12 : 12;
                    }
                }
                catch { }
                _langPopup.IsOpen = true;
            }
            catch (Exception ex) { Log.Exception("language menu", ex); }
        }

        private void SelectTargetLanguage(string code)
        {
            if (!IsTargetLanguage(code)) return;
            bool changed = !string.Equals(code, _targetChoice, StringComparison.Ordinal);
            _targetChoice = code;
            UpdateLanguageButton();
            // Re-selecting Auto on a historical translation can request a new language.
            bool newAutoTarget = code == "auto" && ResolvedTarget != null && ResolvedTarget != UiText.Language;
            if (!changed && !newAutoTarget) return;
            Action<string> h = TargetLanguageChanged;
            if (h != null) h(code);
        }

        private void UpdateLanguageButton()
        {
            if (_langLabel == null) return;
            string text;
            if (_targetChoice == "auto")
            {
                text = UiText.T("targetAuto") + " · " + UiText.Target(ResolvedTarget ?? UiText.Language, null);
            }
            else
            {
                text = TargetLanguageLabel(_targetChoice);
            }
            _langLabel.Text = text;
            if (_langButton != null)
            {
                string tip = _targetChoice == "auto"
                    ? text + "\n" + UiText.T("targetHint")
                    : UiText.T("targetLabel") + " · " + TargetLanguageLabel(_targetChoice);
                ToolTipService.SetToolTip(_langButton, tip);
            }
        }

        private static string FallbackLabel(string target)
        {
            return UiText.Target(target, target);
        }

        private string TargetChipText(string label)
        {
            return string.IsNullOrEmpty(label) ? UiText.T("translating") : UiText.Target(_target, label);
        }

        private void SetChip(string text, ChipTone tone)
        {
            _chipText.Text = text ?? "";
            _chipTone = tone;
            ApplyChipVisual();
        }

        private void ApplyChipVisual()
        {
            Palette p = _palette;
            if (p == null) return;
            if (_chipTone == ChipTone.Error)
            {
                _chip.Background = p.ChipErrorBg;
                _chipText.Foreground = p.ChipErrorText;
            }
            else if (_chipTone == ChipTone.Neutral)
            {
                _chip.Background = p.ChipNeutralBg;
                _chipText.Foreground = p.ChipNeutralText;
            }
            else
            {
                _chip.Background = p.AccentSoft;
                _chipText.Foreground = p.ChipText;
            }
        }

        private static Brush MakeBadgeBrush(Palette p)
        {
            SolidColorBrush a = p.AccentGradStart as SolidColorBrush;
            SolidColorBrush b = p.AccentGradEnd as SolidColorBrush;
            if (a == null || b == null) return p.AccentStrong;
            LinearGradientBrush g = new LinearGradientBrush(a.Color, b.Color, new Point(0, 0), new Point(1, 1));
            g.Freeze();
            return g;
        }
    }
}
