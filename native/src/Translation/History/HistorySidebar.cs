using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal sealed partial class HistorySidebar : Border
    {
        private TextBlock _sidebarTitle;
        private TextBlock _sidebarCount;
        private ScrollViewer _historyScroll;
        private StackPanel _historyList;
        private StackPanel _historyEmpty;
        private TextBlock _historyEmptyTitle;
        private TextBlock _historyEmptyHint;
        private string _selectedHistoryId = "";

        /// <summary>Raised when a row in the history sidebar is clicked.</summary>
        public event Action<HistoryEntry> HistoryEntrySelected;
        /// <summary>Raised after the trash button removes one history entry (with its id).</summary>
        public event Action<string> HistoryEntryDeleted;

        private Palette _palette;
        public string SelectedId { get { return _selectedHistoryId; } }
        public ScrollViewer Scroller { get { return _historyScroll; } }

        public HistorySidebar(Palette palette, MouseButtonEventHandler drag)
        {
            _palette = palette;
            Border side = this;

            side.Width = CardView.SidebarWidth;
            side.CornerRadius = new CornerRadius(17, 0, 0, 17);
            side.BorderThickness = new Thickness(0, 0, 1, 0);
            side.Background = palette.SurfaceBg;
            side.BorderBrush = palette.SurfaceBorder;
            side.SnapsToDevicePixels = true;

            Grid grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid head = new Grid();
            head.Background = Brushes.Transparent;
            head.Cursor = Cursors.SizeAll;
            head.Margin = new Thickness(14, 15, 8, 8);
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel titles = new StackPanel();
            titles.Orientation = Orientation.Horizontal;
            titles.VerticalAlignment = VerticalAlignment.Center;
            _sidebarTitle = Ui.Text(UiText.T("translationHistory"), 13, FontWeights.SemiBold, palette.TextSecondary);
            _sidebarTitle.TextTrimming = TextTrimming.CharacterEllipsis;
            _sidebarTitle.ToolTip = _sidebarTitle.Text;
            _sidebarCount = Ui.Text("", 10.5, FontWeights.Normal, palette.TextMuted);
            _sidebarCount.Margin = new Thickness(6, 1, 0, 0);
            _sidebarCount.VerticalAlignment = VerticalAlignment.Center;
            titles.Children.Add(_sidebarTitle);
            titles.Children.Add(_sidebarCount);
            Grid.SetColumn(titles, 0);
            head.Children.Add(titles);
            head.MouseLeftButtonDown += drag;
            Grid.SetRow(head, 0);
            grid.Children.Add(head);

            _historyList = new StackPanel();
            _historyList.Orientation = Orientation.Vertical;
            _historyList.Margin = new Thickness(0);
            _historyScroll = new ScrollViewer();
            _historyScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _historyScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _historyScroll.CanContentScroll = false;
            _historyScroll.Margin = new Thickness(0, 0, 0, 8);
            _historyScroll.Content = _historyList;
            Grid.SetRow(_historyScroll, 1);
            grid.Children.Add(_historyScroll);

            _historyEmpty = new StackPanel();
            _historyEmpty.Margin = new Thickness(14, 22, 14, 0);
            _historyEmpty.VerticalAlignment = VerticalAlignment.Top;
            _historyEmptyTitle = Ui.Text(UiText.T("noHistory"), 12, FontWeights.Medium, palette.TextSecondary);
            _historyEmptyHint = Ui.Text(UiText.T("historyHint"), 11, FontWeights.Normal, palette.TextMuted);
            _historyEmptyHint.Margin = new Thickness(0, 5, 0, 0);
            _historyEmptyHint.TextWrapping = TextWrapping.Wrap;
            _historyEmptyHint.Opacity = 0.8;
            _historyEmpty.Children.Add(_historyEmptyTitle);
            _historyEmpty.Children.Add(_historyEmptyHint);
            Grid.SetRow(_historyEmpty, 1);
            grid.Children.Add(_historyEmpty);

            side.Child = grid;

        }

        public void RefreshLanguage()
        {
            _sidebarTitle.Text = UiText.T("translationHistory");
            _sidebarTitle.ToolTip = _sidebarTitle.Text;
            _historyEmptyTitle.Text = UiText.T("noHistory");
            _historyEmptyHint.Text = UiText.T("historyHint");
            ApplyDirection();
            RebuildHistoryList(false);
        }

        public void ApplyDirection()
        {
            _sidebarTitle.FlowDirection = _historyEmptyTitle.FlowDirection = _historyEmptyHint.FlowDirection = UiText.Direction;
        }

        public void ApplyPalette(Palette p)
        {
            _palette = p;
            Background = p.SurfaceBg;
            BorderBrush = p.SurfaceBorder;
            _sidebarTitle.Foreground = p.TextSecondary;
            _sidebarCount.Foreground = p.TextMuted;
            _historyEmptyTitle.Foreground = p.TextSecondary;
            _historyEmptyHint.Foreground = p.TextMuted;
            RebuildHistoryList();
        }

        private static ControlTemplate BuildSidebarRowTemplate()
        {
            ControlTemplate t = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.PaddingProperty, new Thickness(8, 7, 4, 7));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            presenter.SetBinding(ContentPresenter.ContentProperty, new Binding("Content") { RelativeSource = RelativeSource.TemplatedParent });
            border.AppendChild(presenter);
            t.VisualTree = border;
            return t;
        }

        /// <summary>Small transparent button template used by the per-row delete (trash) button.</summary>
        private static ControlTemplate BuildHistoryDeleteTemplate()
        {
            ControlTemplate t = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            border.SetValue(Border.PaddingProperty, new Thickness(2));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            presenter.SetBinding(ContentPresenter.ContentProperty, new Binding("Content") { RelativeSource = RelativeSource.TemplatedParent });
            border.AppendChild(presenter);
            t.VisualTree = border;
            return t;
        }

        public void RefreshHistory(string selectedId)
        {
            _selectedHistoryId = selectedId ?? "";
            RebuildHistoryList();
        }

        private void RebuildHistoryList(bool bringSelectedIntoView = true)
        {
            if (_historyList == null || _palette == null) return;
            Palette p = _palette;
            double keepOffset = 0;
            if (!bringSelectedIntoView && _historyScroll != null) keepOffset = _historyScroll.VerticalOffset;
            List<HistoryEntry> entries = HistoryStore.All();
            bool selectionExists = false;
            if (_selectedHistoryId.Length > 0)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].Id == _selectedHistoryId) { selectionExists = true; break; }
                }
                if (!selectionExists) _selectedHistoryId = "";
            }
            _historyList.Children.Clear();
            Button selectedRow = null;
            for (int i = 0; i < entries.Count; i++)
            {
                HistoryEntry e = entries[i];
                bool selected = e.Id == _selectedHistoryId;
                Button row = new Button();
                row.Template = BuildSidebarRowTemplate();
                row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                row.Padding = new Thickness(0);
                row.BorderThickness = new Thickness(0);
                row.Margin = new Thickness(5, 1, 5, 1);
                row.Cursor = Cursors.Hand;
                row.Focusable = true;
                row.IsTabStop = false;
                row.Background = selected ? p.AccentSoft : Brushes.Transparent;

                Grid content = new Grid();
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                // Build the title from the source text each time so existing entries
                // also benefit from the longer TitleChars budget (the TextBlock trims
                // visually only when the available width is actually exhausted).
                string titleText = HistoryStore.MakeTitle(e.Source);
                if (titleText.Length == 0) titleText = e.Title;
                TextBlock title = Ui.Text(titleText, 12.5, selected ? FontWeights.SemiBold : FontWeights.Normal,
                    selected ? p.ChipText : p.TextPrimary);
                title.TextTrimming = TextTrimming.CharacterEllipsis;
                title.TextWrapping = TextWrapping.NoWrap;
                title.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetRow(title, 0);
                Grid.SetColumn(title, 0);
                content.Children.Add(title);

                // Per-row trash button: hidden until the pointer hovers the row, shown
                // to the right of the title. Clicking deletes only this history entry.
                Button trash = new Button();
                trash.Template = BuildHistoryDeleteTemplate();
                trash.Background = Brushes.Transparent;
                trash.BorderThickness = new Thickness(0);
                trash.Padding = new Thickness(0);
                trash.Width = 16;
                trash.Height = 16;
                trash.Focusable = true;
                trash.IsTabStop = false;
                trash.Cursor = Cursors.Hand;
                trash.VerticalAlignment = VerticalAlignment.Center;
                trash.HorizontalAlignment = HorizontalAlignment.Right;
                trash.Margin = new Thickness(2, 0, 0, 0);
                trash.Visibility = Visibility.Hidden;
                trash.Tag = e.Id;
                Path trashPath;
                Brush trashIdle = selected ? p.ChipText : p.TextMuted;
                Viewbox trashIcon = Ui.Icon(Ui.IconTrash, 13, false, trashIdle, 1.25, out trashPath);
                trash.Content = trashIcon;
                AutomationProperties.SetName(trash, UiText.T("deleteHistory") + " · " + titleText);
                ToolTipService.SetToolTip(trash, UiText.T("deleteHistory"));
                string entryId = e.Id;
                trash.Click += delegate(object s, RoutedEventArgs args)
                {
                    args.Handled = true;
                    DeleteHistory(entryId);
                };
                trash.MouseEnter += delegate
                {
                    trash.Background = p.ButtonHover;
                    trashPath.Stroke = p.DangerText;
                };
                trash.MouseLeave += delegate
                {
                    trash.Background = Brushes.Transparent;
                    trashPath.Stroke = trashIdle;
                };
                Grid.SetRow(trash, 0);
                Grid.SetColumn(trash, 1);
                content.Children.Add(trash);

                string when = HistoryStore.FormatWhen(e.UpdatedAt);
                string targetLabel = UiText.Target(e.ResolvedTarget, e.TargetLabel);
                if (string.IsNullOrEmpty(targetLabel)) targetLabel = e.TargetChoice == "auto" ? UiText.T("targetAuto") : UiText.Target(e.TargetChoice, null);
                string meta = targetLabel ?? "";
                if (when.Length > 0) meta = meta.Length > 0 ? meta + " · " + when : when;
                if (meta.Length > 0)
                {
                    TextBlock metaText = Ui.Text(meta, 10.5, FontWeights.Normal, selected ? p.ChipText : p.TextMuted);
                    metaText.Margin = new Thickness(0, 3, 0, 0);
                    metaText.TextTrimming = TextTrimming.CharacterEllipsis;
                    metaText.TextWrapping = TextWrapping.NoWrap;
                    metaText.Opacity = selected ? 0.82 : 1.0;
                    Grid.SetRow(metaText, 1);
                    Grid.SetColumnSpan(metaText, 2);
                    content.Children.Add(metaText);
                }
                row.Content = content;
                if (!string.IsNullOrEmpty(e.Source)) ToolTipService.SetToolTip(row, e.Source);
                AutomationProperties.SetName(row, UiText.T("openHistory") + " · " + titleText);
                row.Click += delegate { SelectHistory(entryId); };
                row.MouseEnter += delegate
                {
                    if (!selected) row.Background = p.ButtonHover;
                    trash.Visibility = Visibility.Visible;
                };
                row.MouseLeave += delegate
                {
                    if (!selected) row.Background = Brushes.Transparent;
                    trash.Visibility = Visibility.Hidden;
                    trash.Background = Brushes.Transparent;
                    trashPath.Stroke = trashIdle;
                };
                _historyList.Children.Add(row);
                if (selected) selectedRow = row;
            }
            bool has = entries.Count > 0;
            _historyScroll.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            _historyEmpty.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            _sidebarCount.Text = has ? entries.Count.ToString() : "";
            if (!bringSelectedIntoView)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    try { if (_historyScroll != null) _historyScroll.ScrollToVerticalOffset(keepOffset); } catch { }
                }), DispatcherPriority.Loaded);
            }
            else if (selectedRow != null)
            {
                Button rowRef = selectedRow;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    try { rowRef.BringIntoView(); } catch { }
                }), DispatcherPriority.Loaded);
            }
        }

        private void SelectHistory(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            HistoryEntry entry = HistoryStore.Find(id);
            if (entry == null) { _selectedHistoryId = ""; RebuildHistoryList(); return; }
            _selectedHistoryId = id;
            RebuildHistoryList();
            Action<HistoryEntry> h = HistoryEntrySelected;
            if (h != null) h(entry);
        }

        private void DeleteHistory(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            bool wasSelected = _selectedHistoryId == id;
            if (!HistoryStore.Delete(id))
            {
                RebuildHistoryList();
                return;
            }
            if (wasSelected) _selectedHistoryId = "";
            // Keep the list's scroll position when deleting a non-selected row.
            RebuildHistoryList(wasSelected);
            Log.Info("history entry deleted by user id=" + (id.Length > 8 ? id.Substring(0, 8) : id) + " remaining=" + HistoryStore.All().Count);
            Action<string> h = HistoryEntryDeleted;
            if (h != null) h(id);
        }
    }
}
