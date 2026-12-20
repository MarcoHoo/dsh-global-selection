// Searchable target picker for the translation card. The search box keeps
// keyboard focus so typing after arrow navigation continues filtering.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DshGlobalSelection
{
    internal sealed class TargetLanguageMenu : Border
    {
        private sealed class LanguageButton : Button
        {
            public string Code;
            public string SearchText;
        }

        private readonly Palette _palette;
        private readonly string _choice;
        private readonly Action<string> _select;
        private readonly Action _dismiss;
        private readonly ScrollViewer _scroll = new ScrollViewer();
        private readonly StackPanel _stack = new StackPanel();
        private readonly List<LanguageButton> _rows = new List<LanguageButton>();
        private readonly List<LanguageButton> _matches = new List<LanguageButton>();
        private readonly TextBlock _empty;
        private readonly TextBox _search = new TextBox();
        private readonly ControlTemplate _template = BuildLanguageRowTemplate();
        private int _index;

        internal int MatchCount { get { return _matches.Count; } }
        internal string CurrentCode { get { return MatchCount == 0 ? null : _matches[_index].Code; } }
        internal string Query { get { return _search.Text; } set { _search.Text = value; } }

        public TargetLanguageMenu(Palette palette, string choice, Action<string> select, Action dismiss)
        {
            _palette = palette;
            _choice = UiText.TargetCode(choice) ?? "auto";
            _select = select;
            _dismiss = dismiss;
            Margin = new Thickness(16);
            Width = 320;
            FlowDirection = UiText.Direction;
            CornerRadius = new CornerRadius(12);
            BorderThickness = new Thickness(1);
            Background = palette.MenuBg;
            BorderBrush = palette.MenuBorder;
            Padding = new Thickness(7);
            Effect = Ui.Shadow(palette);

            var panel = new StackPanel();
            Child = panel;
            var field = new Grid();
            var placeholder = Ui.Text(UiText.T("languageSearch"), 13, FontWeights.Normal, palette.TextMuted);
            placeholder.IsHitTestVisible = false;
            placeholder.Margin = new Thickness(3, 0, 3, 0);
            field.Children.Add(placeholder);
            _search.FontFamily = Ui.Font;
            _search.FontSize = 13;
            _search.Foreground = palette.MenuText;
            _search.CaretBrush = palette.MenuText;
            _search.Background = Brushes.Transparent;
            _search.BorderThickness = new Thickness(0);
            _search.VerticalContentAlignment = VerticalAlignment.Center;
            _search.Padding = new Thickness(1, 0, 1, 0);
            _search.MaxLength = 100;
            AutomationProperties.SetName(_search, UiText.T("languageSearch"));
            _search.TextChanged += delegate {
                placeholder.Visibility = Query.Length == 0 ? Visibility.Visible : Visibility.Hidden;
                Filter();
            };
            field.Children.Add(_search);
            panel.Children.Add(new Border {
                BorderBrush = palette.MenuBorder, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 0, 7, 0),
                Margin = new Thickness(1, 1, 1, 6), Height = 34, Child = field
            });
            _scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _scroll.Focusable = false;
            _scroll.Height = Math.Min(300, Math.Max(128, SystemParameters.WorkArea.Height * 0.4));
            _scroll.Content = _stack;
            panel.Children.Add(_scroll);

            AddRow("auto", UiText.T("targetAuto"), UiText.Target(UiText.Language, null));
            var codes = new List<string>(UiText.Languages);
            codes.Sort(delegate(string a, string b) {
                return UiText.Culture.CompareInfo.Compare(UiText.NativeName(a), UiText.NativeName(b));
            });
            foreach (string code in codes) AddRow(code, UiText.NativeName(code), UiText.Target(code, null));

            _empty = Ui.Text(UiText.T("noResults"), 13, FontWeights.Normal, palette.MenuMuted);
            _empty.Margin = new Thickness(9, 11, 9, 11);
            _empty.TextWrapping = TextWrapping.Wrap;
            _stack.Children.Add(_empty);
            Filter();
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) _dismiss();
                else if (e.Key == Key.Up) Move(-1);
                else if (e.Key == Key.Down) Move(1);
                else if (e.Key == Key.Enter) Accept();
                else return;
                e.Handled = true;
            };
            Loaded += delegate {
                _search.Focus();
                Keyboard.Focus(_search);
                Reveal();
            };
        }

        private void AddRow(string code, string native, string localized)
        {
            bool selected = _choice == code;
            var row = new LanguageButton {
                Template = _template, Code = code, Cursor = Cursors.Hand,
                Focusable = false, Margin = new Thickness(0, 1, 0, 1),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            var content = new DockPanel();
            var fg = selected ? _palette.ChipText : _palette.MenuText;
            if (selected)
            {
                var check = Ui.Text("✓", 13, FontWeights.SemiBold, fg);
                check.Margin = new Thickness(9, 0, 0, 0);
                DockPanel.SetDock(check, Dock.Right);
                content.Children.Add(check);
            }
            var labels = new StackPanel();
            var title = Ui.Text(native, 13, FontWeights.Medium, fg);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            labels.Children.Add(title);
            string secondary = code == "auto" ? localized :
                (native == localized ? code : localized + " · " + code);
            var detail = Ui.Text(secondary, 11.5, FontWeights.Normal, _palette.MenuMuted);
            detail.TextTrimming = TextTrimming.CharacterEllipsis;
            labels.Children.Add(detail);
            content.Children.Add(labels);
            row.Content = content;
            row.ToolTip = native + " · " + secondary;
            AutomationProperties.SetName(row, (string)row.ToolTip);
            row.SearchText = code + " " + native;
            if (code != "auto")
                row.SearchText += " " + localized + " " + UiText.EnglishName(code) + " " + UiText.SearchAliases(code);
            row.Click += delegate { _select(code); };
            row.MouseEnter += delegate { Paint(row); };
            row.MouseLeave += delegate { Paint(row); };
            _rows.Add(row);
            _stack.Children.Add(row);
        }

        private void Paint(LanguageButton row)
        {
            row.Background = row.IsMouseOver || CurrentCode == row.Code
                ? _palette.MenuHover : (_choice == row.Code ? _palette.AccentSoft : Brushes.Transparent);
        }

        private void Filter()
        {
            string term = Query.Trim().Replace('_', '-');
            string preferred = UiText.TargetCode(term.ToLowerInvariant()) ?? term;
            _matches.Clear();
            _index = 0;
            foreach (var row in _rows)
            {
                string code = row.Code;
                bool match = row.SearchText.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
                row.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                if (!match) continue;
                if ((term.Length == 0 && code == _choice) || code.Equals(preferred, StringComparison.OrdinalIgnoreCase))
                    _index = _matches.Count;
                _matches.Add(row);
            }
            _empty.Visibility = MatchCount == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var row in _matches) Paint(row);
            _scroll.ScrollToTop();
            if (IsLoaded) Dispatcher.BeginInvoke(new Action(Reveal), DispatcherPriority.Loaded);
        }

        internal void Move(int delta)
        {
            if (MatchCount == 0) return;
            var before = _matches[_index];
            _index = (_index + MatchCount + delta) % MatchCount;
            Paint(before);
            Paint(_matches[_index]);
            Reveal();
        }

        private void Reveal()
        {
            if (MatchCount > 0) _matches[_index].BringIntoView();
        }

        internal void Accept()
        {
            if (CurrentCode != null) _select(CurrentCode);
        }

        private static ControlTemplate BuildLanguageRowTemplate()
        {
            ControlTemplate t = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            border.SetValue(Border.PaddingProperty, new Thickness(9, 6, 9, 6));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            presenter.SetBinding(ContentPresenter.ContentProperty, new Binding("Content") { RelativeSource = RelativeSource.TemplatedParent });
            border.AppendChild(presenter);
            t.VisualTree = border;
            return t;
        }
    }
}
