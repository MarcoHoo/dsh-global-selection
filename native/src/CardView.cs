// CardView.cs - the translation result card UI (loading / streaming / done / stopped / error).
// The view owns presentation state only; CardWindow owns protocol ids and timers.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DshGlobalSelection
{
    internal sealed class CardView : UserControl
    {
        public const double ShadowMargin = 24;
        public const double CardWidth = 448;
        public const double SidebarWidth = 196;
        public const double WindowWidth = CardWidth + SidebarWidth + ShadowMargin * 2; // 692 DIP
        public const double MinWindowWidth = 600; // sidebar + ~356 DIP main pane + shadow
        public const double MinWindowHeight = 280; // card 232 DIP plus shadow
        public const double MaxTranslationHeight = 248;
        public const double MaxSourceHeight = 78;
        // User-resizable source quote: the text box can be dragged between these
        // bounds with the grip at the bottom of the source block. The translation
        // body keeps at least MinBodyHeight of room whenever the window is tall
        // enough (a one-line translation may naturally be shorter).
        public const double MinSourceHeight = 40;
        public const double MinBodyHeight = 72;
        public const double HardMaxSourceHeight = 520;
        // Height of the bottom fade-out zone applied to overflowing source /
        // translation text (capped to a fraction of short viewports).
        public const double FadeHeight = 44;

        public enum CardState
        {
            Loading,
            Streaming,
            Done,
            Stopped,
            Error,
            Empty
        }

        private enum ChipTone
        {
            Accent,
            Error,
            Neutral
        }

        private readonly Border _shadow;
        private readonly Border _badge;
        private readonly TextBlock _title;
        private readonly Button _langButton;
        private readonly TextBlock _langLabel;
        private readonly Path _langChevron;
        private readonly Border _chip;
        private readonly TextBlock _chipText;
        private readonly Path _dragGripVisual;
        private readonly DshButton _closeBtn;
        private readonly Thumb _resizeGrip;
        private readonly Path _resizeGripVisual;
        private readonly Border _sourceBlock;
        private readonly TextBox _sourceBox;
        private readonly TextBlock _sourceLabel;
        private readonly TextBlock _sourceCount;
        private readonly Grid _layout;
        private readonly Grid _body;
        private readonly Thumb _sourceGrip;
        private readonly StackPanel _loadingPanel;
        private readonly Path _spinnerPath;
        private readonly RotateTransform _spinnerRotate;
        private readonly Border _skeleton1;
        private readonly Border _skeleton2;
        private readonly TextBlock _loadingText;
        private readonly Border _errorPanel;
        private readonly Path _errorIcon;
        private readonly TextBlock _errorText;
        private readonly Border _stoppedPanel;
        private readonly Path _stoppedIcon;
        private readonly TextBlock _stoppedText;
        private readonly Border _historyEmptyPanel;
        private readonly Path _historyEmptyMainIcon;
        private readonly TextBlock _historyEmptyMainTitle;
        private readonly TextBlock _historyEmptyMainHint;
        private readonly TextBox _translationBox;
        private readonly Grid _footer;
        private readonly Path _routeIcon;
        private readonly TextBlock _routeText;
        private readonly DshButton _copyBtn;
        private readonly DshButton _actionBtn;
        private readonly DispatcherTimer _copyTimer;
        private Border _sidebar;
        private SidebarHost _sidebarHost;
        private TextBlock _sidebarTitle;
        private TextBlock _sidebarCount;
        private ScrollViewer _historyScroll;
        private StackPanel _historyList;
        private StackPanel _historyEmpty;
        private TextBlock _historyEmptyTitle;
        private TextBlock _historyEmptyHint;
        private string _selectedHistoryId = "";

        private Palette _palette;
        private CardState _state = CardState.Loading;
        private ChipTone _chipTone = ChipTone.Accent;
        private bool _showSource = true;
        private string _sourceText = "";
        // NaN means automatic source height (content, capped at MaxSourceHeight).
        // After the user drags the grip it holds the chosen text-box height in DIP.
        private double _sourceHeight = double.NaN;
        private double _sourceDragStartHeight;
        private double _sourceDragMinHeight = MinSourceHeight;
        private double _sourceDragStartCursorY = double.NaN;
        private double _sourceDragScale = 1.0;
        private bool _sourceDragging;
        private bool _sourceDragChanged;
        private bool _inSourceClampCheck;
        private ScrollContentPresenter _sourceContentPresenter;
        private ScrollContentPresenter _translationContentPresenter;
        private bool _sourceFadeActive;
        private bool _translationFadeActive;
        private string _target = "";
        private string _targetLabel = "";
        private string _targetChoice = "auto";
        private Popup _langPopup;
        private string _route = "";
        private string _translationText = "";
        private bool _copyFeedbackActive;
        private ButtonVariant _copyBaseVariant = ButtonVariant.Primary;

        // auto-scroll state
        private ScrollViewer _resultScroll;
        private ScrollViewer _sourceScroll;
        private bool _stick = true;
        private bool _suppressScrollTracking;

        public event EventHandler CloseRequested;
        public event EventHandler StopRequested;
        public event EventHandler RetryRequested;
        public event EventHandler CopyRequested;
        public event EventHandler DragRequested;
        public event EventHandler ResetLayoutRequested;
        /// <summary>Raised when the user starts dragging the source-height grip.</summary>
        public event EventHandler SourceResizeStarted;
        /// <summary>Raised when the user finishes dragging the source-height grip.</summary>
        public event EventHandler SourceResizeCompleted;
        /// <summary>Raised when double-clicking the grip (or ResetSourceHeight) restores the automatic source height.</summary>
        public event EventHandler SourceHeightReset;
        /// <summary>Raised with the language code ("auto", "zh", "en", …) after the user picks one.</summary>
        public event Action<string> TargetLanguageChanged;
        /// <summary>Raised when a row in the history sidebar is clicked.</summary>
        public event Action<HistoryEntry> HistoryEntrySelected;
        /// <summary>Raised after the trash button removes one history entry (with its id).</summary>
        public event Action<string> HistoryEntryDeleted;

        // The dropdown and Host share these codes. Labels stay in Chinese to match
        // the plugin UI/settings; the resolved target shown in the button comes
        // from the Host's targetLabel (e.g. 自动 · 中文).
        private static readonly string[] TargetLanguageCodes = { "auto", "zh", "en", "ja", "ko", "fr", "de", "es", "ru", "pt" };
        private static readonly string[] TargetLanguageLabels = { "自动判断", "中文", "英文", "日文", "韩文", "法文", "德文", "西班牙文", "俄文", "葡萄牙文" };

        public static bool IsTargetLanguage(string code)
        {
            return !string.IsNullOrEmpty(code) && Array.IndexOf(TargetLanguageCodes, code) >= 0;
        }

        public static string TargetLanguageLabel(string code)
        {
            int i = Array.IndexOf(TargetLanguageCodes, code ?? "");
            return i >= 0 ? TargetLanguageLabels[i] : "";
        }

        public string TargetLanguageChoice { get { return _targetChoice; } }
        public string LanguageButtonText { get { return _langLabel != null ? _langLabel.Text : ""; } }

        public CardView(Palette palette, bool showSource)
        {
            _palette = palette;
            _showSource = showSource;
            Focusable = false;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            _shadow = new Border();
            _shadow.Margin = new Thickness(ShadowMargin);
            _shadow.CornerRadius = new CornerRadius(18);
            _shadow.BorderThickness = new Thickness(1);
            _shadow.Effect = Ui.Shadow(palette);
            _shadow.SnapsToDevicePixels = true;

            // The root is a Grid rather than a StackPanel so the body row can absorb
            // extra height when the user stretches the card: the translation area
            // expands/scrolls while the header stays at the top and the action row
            // stays at the bottom. In auto-height mode (SizeToContent=Height) the
            // star row simply measures its content, preserving the original look.
            _layout = new Grid();
            Grid layout = _layout;
            layout.Margin = new Thickness(20, 17, 20, 14);
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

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

            _title = Ui.Text("翻译", 15.5, FontWeights.SemiBold, palette.TextPrimary);
            _title.Margin = new Thickness(10, 0, 10, 0);
            _title.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_title, 1);
            header.Children.Add(_title);

            // Target-language dropdown. Looks like the old target chip but opens a
            // neutral list of languages; selecting one re-translates the current
            // card immediately and becomes the session default for later cards.
            _langLabel = Ui.Text("自动", 11.5, FontWeights.Medium, palette.ChipText);
            _langLabel.LineHeight = 15;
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
            AutomationProperties.SetName(_langButton, "翻译目标语言");
            ToolTipService.SetToolTip(_langButton, "选择翻译目标语言（当前：自动，中文→英文、其他→中文）");
            Grid.SetColumn(_langButton, 2);
            header.Children.Add(_langButton);

            _chip = new Border();
            _chip.CornerRadius = new CornerRadius(8);
            _chip.Padding = new Thickness(8, 4, 8, 4);
            _chip.VerticalAlignment = VerticalAlignment.Center;
            _chip.Margin = new Thickness(0, 0, 6, 0);
            _chip.Visibility = Visibility.Collapsed;
            _chipText = Ui.Text("正在翻译…", 11.5, FontWeights.Medium, palette.ChipText);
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
            _closeBtn.SetOnlyIcon(Ui.IconClose, false, "关闭 (Esc)");
            _closeBtn.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(_closeBtn, "关闭");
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
            ToolTipService.SetToolTip(_title, "拖动移动窗口 · 双击恢复自动位置");

            Grid.SetRow(header, 0);
            layout.Children.Add(header);

            // ---------------- source quote ----------------
            _sourceBlock = new Border();
            _sourceBlock.CornerRadius = new CornerRadius(10);
            _sourceBlock.BorderThickness = new Thickness(1);
            // The bottom padding is intentionally small (6 DIP) so the source text
            // sits close to the lower edge; the invisible resize strip is an overlay
            // and therefore does not reserve any vertical space.
            _sourceBlock.Padding = new Thickness(12, 8, 8, 6);
            _sourceBlock.Margin = new Thickness(0, 14, 0, 0);
            _sourceBlock.SnapsToDevicePixels = true;

            StackPanel sourceStack = new StackPanel();
            StackPanel sourceHead = new StackPanel();
            sourceHead.Orientation = Orientation.Horizontal;
            _sourceLabel = Ui.Text("原文", 11, FontWeights.SemiBold, palette.SourceLabel);
            _sourceCount = Ui.Text("", 11, FontWeights.Normal, palette.TextMuted);
            _sourceCount.Margin = new Thickness(6, 0, 0, 0);
            sourceHead.Children.Add(_sourceLabel);
            sourceHead.Children.Add(_sourceCount);
            sourceStack.Children.Add(sourceHead);

            _sourceBox = new TextBox();
            _sourceBox.IsReadOnly = true;
            _sourceBox.IsUndoEnabled = false;
            _sourceBox.BorderThickness = new Thickness(0);
            _sourceBox.Background = Brushes.Transparent;
            _sourceBox.Padding = new Thickness(0);
            _sourceBox.Margin = new Thickness(0, 5, 0, 0);
            _sourceBox.FontFamily = Ui.Font;
            _sourceBox.FontSize = 12.5;
            _sourceBox.TextWrapping = TextWrapping.Wrap;
            _sourceBox.AcceptsReturn = true;
            _sourceBox.MaxHeight = MaxSourceHeight;
            _sourceBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _sourceBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _sourceBox.Focusable = true;
            _sourceBox.IsTabStop = false;
            _sourceBox.SelectionOpacity = 0.32;
            _sourceBox.Foreground = palette.SourceText;
            sourceStack.Children.Add(_sourceBox);
            _sourceBlock.Child = sourceStack;

            // The source block and its resize hit strip live in one host Grid. The
            // strip is an invisible overlay aligned to the bottom edge of the frame
            // (covering its bottom 16 DIP: padding + bottom border + a sliver of the
            // text viewport), so it adds no layout height and the visible bottom
            // whitespace stays small. Hovering it shows the SizeNS cursor; drag
            // up/down changes how many lines are visible; double-click restores auto.
            Grid sourceHost = new Grid();
            sourceHost.Children.Add(_sourceBlock);
            _sourceGrip = new Thumb();
            _sourceGrip.Background = Brushes.Transparent;
            _sourceGrip.Cursor = Cursors.SizeNS;
            _sourceGrip.Focusable = false;
            _sourceGrip.IsTabStop = false;
            _sourceGrip.Template = TransparentThumbTemplate();
            _sourceGrip.HorizontalAlignment = HorizontalAlignment.Stretch;
            _sourceGrip.VerticalAlignment = VerticalAlignment.Bottom;
            _sourceGrip.Height = 16;
            _sourceGrip.Margin = new Thickness(0);
            AutomationProperties.SetName(_sourceGrip, "调整原文高度");
            AutomationProperties.SetHelpText(_sourceGrip, "上下拖动调整原文高度，双击恢复默认高度");
            ToolTipService.SetToolTip(_sourceGrip, "上下拖动调整原文高度 · 双击恢复默认");
            _sourceGrip.DragStarted += OnSourceGripDragStarted;
            _sourceGrip.DragDelta += OnSourceGripDragDelta;
            _sourceGrip.DragCompleted += OnSourceGripDragCompleted;
            _sourceGrip.PreviewMouseLeftButtonDown += OnSourceGripPreviewMouseLeftButtonDown;
            sourceHost.Children.Add(_sourceGrip);
            Grid.SetRow(sourceHost, 1);
            layout.Children.Add(sourceHost);

            // Middle row: exactly one of loading / error / stopped / translation is
            // visible in normal use. The row takes all spare height in a resized card.
            Grid body = new Grid();
            body.VerticalAlignment = VerticalAlignment.Stretch;
            _body = body;
            Grid.SetRow(body, 2);
            layout.Children.Add(body);

            // ---------------- loading ----------------
            _loadingPanel = new StackPanel();
            _loadingPanel.Margin = new Thickness(0, 16, 0, 0);
            _loadingPanel.VerticalAlignment = VerticalAlignment.Top;
            StackPanel loadingRow = new StackPanel();
            loadingRow.Orientation = Orientation.Horizontal;
            loadingRow.VerticalAlignment = VerticalAlignment.Center;

            Grid spinHost = new Grid();
            spinHost.Width = 16;
            spinHost.Height = 16;
            Canvas spinCanvas = new Canvas();
            spinCanvas.Width = 16;
            spinCanvas.Height = 16;
            _spinnerPath = new Path();
            _spinnerPath.Data = Geometry.Parse(Ui.IconSpinner);
            _spinnerPath.StrokeThickness = 2.1;
            _spinnerPath.StrokeStartLineCap = PenLineCap.Round;
            _spinnerPath.StrokeEndLineCap = PenLineCap.Round;
            _spinnerPath.Stroke = palette.Accent;
            spinCanvas.Children.Add(_spinnerPath);
            spinHost.Children.Add(spinCanvas);
            _spinnerRotate = new RotateTransform(0, 8, 8);
            spinHost.RenderTransform = _spinnerRotate;
            loadingRow.Children.Add(spinHost);

            _loadingText = Ui.Text("正在翻译…", 13.5, FontWeights.Normal, palette.TextSecondary);
            _loadingText.Margin = new Thickness(9, 0, 0, 0);
            loadingRow.Children.Add(_loadingText);
            _loadingPanel.Children.Add(loadingRow);

            _skeleton1 = new Border();
            _skeleton1.Height = 9;
            _skeleton1.CornerRadius = new CornerRadius(4.5);
            _skeleton1.Margin = new Thickness(0, 16, 0, 0);
            _skeleton1.Background = palette.Skeleton;
            _skeleton1.HorizontalAlignment = HorizontalAlignment.Stretch;
            _loadingPanel.Children.Add(_skeleton1);

            _skeleton2 = new Border();
            _skeleton2.Height = 9;
            _skeleton2.CornerRadius = new CornerRadius(4.5);
            _skeleton2.Margin = new Thickness(0, 9, 0, 0);
            _skeleton2.Width = 214;
            _skeleton2.HorizontalAlignment = HorizontalAlignment.Left;
            _skeleton2.Background = palette.Skeleton;
            _loadingPanel.Children.Add(_skeleton2);
            body.Children.Add(_loadingPanel);

            // ---------------- error ----------------
            _errorPanel = new Border();
            _errorPanel.CornerRadius = new CornerRadius(10);
            _errorPanel.BorderThickness = new Thickness(1);
            _errorPanel.Padding = new Thickness(12, 10, 12, 10);
            _errorPanel.Margin = new Thickness(0, 14, 0, 0);
            _errorPanel.Visibility = Visibility.Collapsed;
            _errorPanel.VerticalAlignment = VerticalAlignment.Top;
            Grid errorGrid = new Grid();
            errorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            errorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Viewbox errIcon = Ui.Icon(Ui.IconError, 17, false, palette.DangerText, 1.9, out _errorIcon);
            errIcon.VerticalAlignment = VerticalAlignment.Top;
            errIcon.Margin = new Thickness(0, 1, 0, 0);
            Grid.SetColumn(errIcon, 0);
            errorGrid.Children.Add(errIcon);
            _errorText = Ui.Text("", 13, FontWeights.Normal, palette.DangerText);
            _errorText.TextWrapping = TextWrapping.Wrap;
            _errorText.LineHeight = 20;
            _errorText.Margin = new Thickness(8, 0, 0, 0);
            _errorText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_errorText, 1);
            errorGrid.Children.Add(_errorText);
            _errorPanel.Child = errorGrid;
            body.Children.Add(_errorPanel);

            // ---------------- stopped (no partial text) ----------------
            _stoppedPanel = new Border();
            _stoppedPanel.CornerRadius = new CornerRadius(10);
            _stoppedPanel.BorderThickness = new Thickness(1);
            _stoppedPanel.Padding = new Thickness(12, 10, 12, 10);
            _stoppedPanel.Margin = new Thickness(0, 14, 0, 0);
            _stoppedPanel.Visibility = Visibility.Collapsed;
            _stoppedPanel.VerticalAlignment = VerticalAlignment.Top;
            StackPanel stoppedStack = new StackPanel();
            stoppedStack.Orientation = Orientation.Horizontal;
            Viewbox stopIcon = Ui.Icon(Ui.IconStop, 12, true, palette.TextMuted, 0, out _stoppedIcon);
            stoppedStack.Children.Add(stopIcon);
            _stoppedText = Ui.Text("已停止翻译", 13, FontWeights.Normal, palette.TextSecondary);
            _stoppedText.Margin = new Thickness(8, 0, 0, 0);
            stoppedStack.Children.Add(_stoppedText);
            _stoppedPanel.Child = stoppedStack;
            body.Children.Add(_stoppedPanel);

            // Shown when the History toolbar button opens the card and there are
            // no saved translations yet. Fills the body with a calm hint instead
            // of a loading spinner or an error.
            _historyEmptyPanel = new Border();
            _historyEmptyPanel.Margin = new Thickness(0, 20, 0, 20);
            _historyEmptyPanel.Visibility = Visibility.Collapsed;
            _historyEmptyPanel.VerticalAlignment = VerticalAlignment.Center;
            _historyEmptyPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
            StackPanel emptyMainStack = new StackPanel();
            emptyMainStack.Orientation = Orientation.Vertical;
            emptyMainStack.HorizontalAlignment = HorizontalAlignment.Center;
            Viewbox emptyHistoryIcon = Ui.Icon(Ui.IconHistory, 26, false, palette.TextMuted, 1.3, out _historyEmptyMainIcon);
            emptyHistoryIcon.HorizontalAlignment = HorizontalAlignment.Center;
            _historyEmptyMainTitle = Ui.Text("暂无翻译历史", 15, FontWeights.Medium, palette.TextSecondary);
            _historyEmptyMainTitle.HorizontalAlignment = HorizontalAlignment.Center;
            _historyEmptyMainTitle.Margin = new Thickness(0, 10, 0, 0);
            _historyEmptyMainHint = Ui.Text("划选文字并点击「翻译」，记录会出现在左侧；\n也可以从侧栏选择一条历史翻译。", 12, FontWeights.Normal, palette.TextMuted);
            _historyEmptyMainHint.TextWrapping = TextWrapping.Wrap;
            _historyEmptyMainHint.TextAlignment = TextAlignment.Center;
            _historyEmptyMainHint.HorizontalAlignment = HorizontalAlignment.Center;
            _historyEmptyMainHint.Margin = new Thickness(0, 6, 0, 0);
            _historyEmptyMainHint.LineHeight = 18;
            emptyMainStack.Children.Add(emptyHistoryIcon);
            emptyMainStack.Children.Add(_historyEmptyMainTitle);
            emptyMainStack.Children.Add(_historyEmptyMainHint);
            _historyEmptyPanel.Child = emptyMainStack;
            body.Children.Add(_historyEmptyPanel);

            // ---------------- translation text ----------------
            _translationBox = new TextBox();
            _translationBox.IsReadOnly = true;
            _translationBox.IsUndoEnabled = false;
            _translationBox.IsReadOnlyCaretVisible = false;
            _translationBox.BorderThickness = new Thickness(0);
            _translationBox.Background = Brushes.Transparent;
            _translationBox.Padding = new Thickness(0);
            _translationBox.Margin = new Thickness(0, 14, 0, 0);
            _translationBox.FontFamily = Ui.Font;
            _translationBox.FontSize = 15;
            _translationBox.Foreground = palette.TextPrimary;
            _translationBox.TextWrapping = TextWrapping.Wrap;
            _translationBox.AcceptsReturn = true;
            _translationBox.MaxHeight = double.PositiveInfinity;
            _translationBox.VerticalAlignment = VerticalAlignment.Stretch;
            _translationBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _translationBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _translationBox.Focusable = true;
            _translationBox.IsTabStop = false;
            _translationBox.SelectionOpacity = 0.32;
            _translationBox.Visibility = Visibility.Collapsed;
            TextOptions.SetTextFormattingMode(_translationBox, TextFormattingMode.Ideal);
            _translationBox.Loaded += delegate { AttachScrollHooks(); };
            body.Children.Add(_translationBox);

            // ---------------- footer ----------------
            _footer = new Grid();
            _footer.Margin = new Thickness(0, 16, 0, 0);
            _footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel routePanel = new StackPanel();
            routePanel.Orientation = Orientation.Horizontal;
            routePanel.VerticalAlignment = VerticalAlignment.Center;
            Viewbox routeIcon = Ui.Icon(Ui.IconSparkle, 11, true, palette.Accent, 0, out _routeIcon);
            routePanel.Children.Add(routeIcon);
            _routeText = Ui.Text("DeepSeek Harness", 11.5, FontWeights.Normal, palette.TextMuted);
            _routeText.Margin = new Thickness(5, 0, 0, 0);
            _routeText.TextTrimming = TextTrimming.CharacterEllipsis;
            _routeText.MaxWidth = 190;
            routePanel.Children.Add(_routeText);
            Grid.SetColumn(routePanel, 0);
            _footer.Children.Add(routePanel);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.VerticalAlignment = VerticalAlignment.Center;

            _copyBtn = new DshButton(palette, ButtonVariant.Primary, "复制译文", Ui.IconCopy, false, 14, 32, 9,
                new Thickness(13, 0, 13, 0), IconTone.MatchText, true);
            AutomationProperties.SetName(_copyBtn, "复制译文");
            _copyBtn.Click += delegate
            {
                EventHandler h = CopyRequested;
                if (h != null) h(this, EventArgs.Empty);
            };
            buttons.Children.Add(_copyBtn);

            _actionBtn = new DshButton(palette, ButtonVariant.Secondary, "停止", Ui.IconStop, true, 11, 32, 9,
                new Thickness(13, 0, 13, 0), IconTone.MatchText, true);
            _actionBtn.Margin = new Thickness(8, 0, 0, 0);
            AutomationProperties.SetName(_actionBtn, "停止");
            _actionBtn.Click += delegate
            {
                if (_state == CardState.Loading || _state == CardState.Streaming)
                {
                    EventHandler h = StopRequested;
                    if (h != null) h(this, EventArgs.Empty);
                }
                else if (_state == CardState.Stopped || _state == CardState.Error)
                {
                    EventHandler h = RetryRequested;
                    if (h != null) h(this, EventArgs.Empty);
                }
            };
            buttons.Children.Add(_actionBtn);
            Grid.SetColumn(buttons, 1);
            _footer.Children.Add(buttons);
            Grid.SetRow(_footer, 3);
            layout.Children.Add(_footer);

            // Bottom-right resize grip. A transparent Thumb handles drags; the
            // diagonal marks are a visual hint only and never intercept input.
            _resizeGripVisual = new Path();
            _resizeGripVisual.Data = Geometry.Parse("M 4,15 L 15,4 M 8,15 L 15,8 M 12,15 L 15,12");
            _resizeGripVisual.StrokeThickness = 1.35;
            _resizeGripVisual.StrokeStartLineCap = PenLineCap.Round;
            _resizeGripVisual.StrokeEndLineCap = PenLineCap.Round;
            _resizeGripVisual.Width = 16;
            _resizeGripVisual.Height = 16;
            _resizeGripVisual.Stretch = Stretch.None;
            _resizeGripVisual.HorizontalAlignment = HorizontalAlignment.Right;
            _resizeGripVisual.VerticalAlignment = VerticalAlignment.Bottom;
            _resizeGripVisual.Margin = new Thickness(0, 0, 5, 5);
            _resizeGripVisual.IsHitTestVisible = false;
            _resizeGripVisual.Opacity = 0.72;

            _resizeGrip = new Thumb();
            _resizeGrip.Width = 18;
            _resizeGrip.Height = 18;
            _resizeGrip.Background = Brushes.Transparent;
            _resizeGrip.Cursor = Cursors.SizeNWSE;
            _resizeGrip.Focusable = false;
            _resizeGrip.IsTabStop = false;
            // The default Aero Thumb template paints its own button square.
            // Replace it with a transparent hit target so only our diagonal
            // marks are visible and the background stays neutral.
            _resizeGrip.Template = TransparentThumbTemplate();
            _resizeGrip.HorizontalAlignment = HorizontalAlignment.Right;
            _resizeGrip.VerticalAlignment = VerticalAlignment.Bottom;
            _resizeGrip.Margin = new Thickness(0, 0, 4, 4);
            AutomationProperties.SetName(_resizeGrip, "调整翻译窗口大小");
            ToolTipService.SetToolTip(_resizeGrip, "拖动调整翻译窗口大小");

            _sidebar = BuildSidebar(palette);

            Grid cardRoot = new Grid();
            cardRoot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SidebarWidth) });
            cardRoot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // SidebarHost measures the sidebar but reports zero height, so a long
            // history list never stretches an auto-height card. The sidebar is then
            // arranged at the height of the main pane and scrolls internally.
            _sidebarHost = new SidebarHost();
            _sidebarHost.Child = _sidebar;
            Grid.SetColumn(_sidebarHost, 0);
            cardRoot.Children.Add(_sidebarHost);
            Grid.SetColumn(layout, 1);
            cardRoot.Children.Add(layout);
            Grid.SetColumn(_resizeGripVisual, 1);
            cardRoot.Children.Add(_resizeGripVisual);
            Grid.SetColumn(_resizeGrip, 1);
            cardRoot.Children.Add(_resizeGrip);
            _shadow.Child = cardRoot;
            Content = _shadow;

            _copyTimer = new DispatcherTimer();
            _copyTimer.Tick += delegate
            {
                _copyTimer.Stop();
                ResetCopyFeedback();
                UpdateFooter();
            };

            TryInstallThinScrollBars();
            ApplyPalette(palette);
            SetSource("");
            SetStateLoadingVisual();
            // Re-clamp a user-chosen source height whenever layout changes (manual
            // window resize, state changes such as loading→done, open/restore). The
            // check is cheap and only does anything when the translation body would
            // be squeezed below its natural/minimum height.
            LayoutUpdated += delegate
            {
                if (!_inSourceClampCheck && !double.IsNaN(_sourceHeight))
                {
                    _inSourceClampCheck = true;
                    try { ClampSourceHeight(); }
                    finally { _inSourceClampCheck = false; }
                }
                UpdateFadeMasks();
            };
        }

        // ------------------------------------------------------------------
        // history sidebar
        // ------------------------------------------------------------------
        private Border BuildSidebar(Palette palette)
        {
            Border side = new Border();
            side.Width = SidebarWidth;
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
            _sidebarTitle = Ui.Text("翻译历史", 13, FontWeights.SemiBold, palette.TextSecondary);
            _sidebarCount = Ui.Text("", 10.5, FontWeights.Normal, palette.TextMuted);
            _sidebarCount.Margin = new Thickness(6, 1, 0, 0);
            _sidebarCount.VerticalAlignment = VerticalAlignment.Center;
            titles.Children.Add(_sidebarTitle);
            titles.Children.Add(_sidebarCount);
            Grid.SetColumn(titles, 0);
            head.Children.Add(titles);
            head.MouseLeftButtonDown += OnHeaderMouseLeftButtonDown;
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
            _historyEmptyTitle = Ui.Text("暂无翻译历史", 12, FontWeights.Medium, palette.TextSecondary);
            _historyEmptyHint = Ui.Text("完成一次翻译后会显示在这里", 11, FontWeights.Normal, palette.TextMuted);
            _historyEmptyHint.Margin = new Thickness(0, 5, 0, 0);
            _historyEmptyHint.TextWrapping = TextWrapping.Wrap;
            _historyEmptyHint.Opacity = 0.8;
            _historyEmpty.Children.Add(_historyEmptyTitle);
            _historyEmpty.Children.Add(_historyEmptyHint);
            Grid.SetRow(_historyEmpty, 1);
            grid.Children.Add(_historyEmpty);

            side.Child = grid;
            return side;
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

        /// <summary>A Thumb template with a transparent hit target (no Aero square).</summary>
        private static ControlTemplate TransparentThumbTemplate()
        {
            ControlTemplate t = new ControlTemplate(typeof(Thumb));
            FrameworkElementFactory transparentHit = new FrameworkElementFactory(typeof(Border));
            transparentHit.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            t.VisualTree = transparentHit;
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
                AutomationProperties.SetName(trash, "删除历史翻译：" + titleText);
                ToolTipService.SetToolTip(trash, "删除这条历史翻译");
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
                string targetLabel = e.TargetLabel;
                if (string.IsNullOrEmpty(targetLabel)) targetLabel = e.TargetChoice == "auto" ? "自动" : TargetLanguageLabel(e.TargetChoice);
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
                AutomationProperties.SetName(row, "打开历史翻译：" + titleText);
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

        /// <summary>Dev/test helper: click the trash button built for a history entry.</summary>
        public bool DevClickHistoryTrash(string id)
        {
            Button trash = FindHistoryTrash(id);
            if (trash == null) return false;
            trash.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, trash));
            return true;
        }

        private Button FindHistoryTrash(string id)
        {
            if (_historyList == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _historyList.Children.Count; i++)
            {
                Button row = _historyList.Children[i] as Button;
                if (row == null) continue;
                Grid content = row.Content as Grid;
                if (content == null) continue;
                for (int j = 0; j < content.Children.Count; j++)
                {
                    Button trash = content.Children[j] as Button;
                    if (trash != null && string.Equals(trash.Tag as string, id, StringComparison.Ordinal)) return trash;
                }
            }
            return null;
        }

        /// <summary>Dev/test helper: raise the row's hover enter/leave handlers for a history row.</summary>
        public bool DevSetHistoryHover(string id, bool hover)
        {
            if (_historyList == null || string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < _historyList.Children.Count; i++)
            {
                Button row = _historyList.Children[i] as Button;
                if (row == null) continue;
                Grid content = row.Content as Grid;
                if (content == null) continue;
                bool match = false;
                for (int j = 0; j < content.Children.Count; j++)
                {
                    Button trash = content.Children[j] as Button;
                    if (trash != null && string.Equals(trash.Tag as string, id, StringComparison.Ordinal)) { match = true; break; }
                }
                if (!match) continue;
                MouseEventArgs args = new MouseEventArgs(Mouse.PrimaryDevice, 0);
                args.RoutedEvent = hover ? UIElement.MouseEnterEvent : UIElement.MouseLeaveEvent;
                row.RaiseEvent(args);
                return true;
            }
            return false;
        }

        public int HistoryTrashVisibleCount
        {
            get
            {
                int n = 0;
                if (_historyList == null) return 0;
                for (int i = 0; i < _historyList.Children.Count; i++)
                {
                    Button row = _historyList.Children[i] as Button;
                    Grid content = row != null ? row.Content as Grid : null;
                    if (content == null) continue;
                    for (int j = 0; j < content.Children.Count; j++)
                    {
                        Button trash = content.Children[j] as Button;
                        if (trash != null && trash.Tag != null && trash.Visibility == Visibility.Visible) n++;
                    }
                }
                return n;
            }
        }

        /// <summary>Show an already-completed history entry in the right pane.</summary>
        public void ShowHistory(HistoryEntry entry, string targetChoice)
        {
            if (entry == null) return;
            ResetCopyFeedback();
            StopLoadingAnimations();
            _state = CardState.Done;
            _targetChoice = IsTargetLanguage(targetChoice) ? targetChoice : "auto";
            _target = entry.TargetChoice ?? "";
            _targetLabel = string.IsNullOrEmpty(entry.TargetLabel) ? FallbackLabel(_target) : entry.TargetLabel;
            _route = entry.Route ?? "";
            _translationText = entry.Translation ?? "";
            _stick = false;
            _suppressScrollTracking = true;
            try { _translationBox.Text = _translationText; } catch { }
            _suppressScrollTracking = false;
            _loadingPanel.Visibility = Visibility.Collapsed;
            _errorPanel.Visibility = Visibility.Collapsed;
            _stoppedPanel.Visibility = Visibility.Collapsed;
            _historyEmptyPanel.Visibility = Visibility.Collapsed;
            _translationBox.Visibility = Visibility.Visible;
            _chip.Visibility = Visibility.Collapsed;
            SetChip(TargetChipText(_targetLabel), ChipTone.Accent);
            UpdateLanguageButton();
            UpdateRoute();
            UpdateFooter();
            Dispatcher.BeginInvoke(new Action(delegate
            {
                try
                {
                    AttachScrollHooks();
                    if (_resultScroll != null) _resultScroll.ScrollToTop();
                }
                catch { }
            }), DispatcherPriority.Loaded);
        }

        /// <summary>Shown when the History toolbar action opens the card but no history exists yet.</summary>
        public void ShowHistoryEmpty()
        {
            ResetCopyFeedback();
            StopLoadingAnimations();
            _state = CardState.Empty;
            _translationText = "";
            _target = "";
            _targetLabel = "";
            _route = "";
            _routeText.Text = "DeepSeek Harness";
            _stick = false;
            _suppressScrollTracking = true;
            try { _translationBox.Text = ""; } catch { }
            _suppressScrollTracking = false;
            _loadingPanel.Visibility = Visibility.Collapsed;
            _errorPanel.Visibility = Visibility.Collapsed;
            _stoppedPanel.Visibility = Visibility.Collapsed;
            _translationBox.Visibility = Visibility.Collapsed;
            _historyEmptyPanel.Visibility = Visibility.Visible;
            _chip.Visibility = Visibility.Collapsed;
            SetChip("翻译历史", ChipTone.Neutral);
            UpdateLanguageButton();
            UpdateRoute();
            UpdateFooter();
        }

        // ------------------------------------------------------------------
        // public surface
        // ------------------------------------------------------------------
        public Thumb ResizeGrip { get { return _resizeGrip; } }
        public Thumb SourceResizeGrip { get { return _sourceGrip; } }
        public TextBox SourceTextBox { get { return _sourceBox; } }
        public FrameworkElement SourceBlock { get { return _sourceBlock; } }
        /// <summary>Chosen text-box height in DIP, or NaN when automatic.</summary>
        public double SourceHeight { get { return _sourceHeight; } }
        public double SourceBoxHeight { get { return _sourceBox != null ? _sourceBox.ActualHeight : 0; } }
        public double BodyHeight { get { return _body != null ? _body.ActualHeight : 0; } }
        public double BodyNaturalHeight { get { return NaturalBodyHeight(); } }
        public double TranslationExtentHeight { get { return _translationBox != null ? _translationBox.ExtentHeight : 0; } }
        public double TranslationViewportHeight { get { return _translationBox != null ? _translationBox.ViewportHeight : 0; } }
        public double TranslationVerticalOffset { get { return _translationBox != null ? _translationBox.VerticalOffset : 0; } }
        public double SourceExtentHeight { get { return _sourceBox != null ? _sourceBox.ExtentHeight : 0; } }
        public double SourceViewportHeight { get { return _sourceBox != null ? _sourceBox.ViewportHeight : 0; } }
        public double SourceVerticalOffset { get { return _sourceBox != null ? _sourceBox.VerticalOffset : 0; } }
        public bool SourceFadeActive { get { return _sourceFadeActive; } }
        public bool TranslationFadeActive { get { return _translationFadeActive; } }
        /// <summary>Dev/test helper: true when the visual hit at a normalized point of the source grip is the grip itself.</summary>
        public bool SourceGripHitAt(double normalizedX, double normalizedY)
        {
            try
            {
                if (_sourceGrip == null || _sourceGrip.ActualWidth <= 0 || _sourceGrip.ActualHeight <= 0) return false;
                Point p = _sourceGrip.TranslatePoint(new Point(normalizedX * _sourceGrip.ActualWidth, normalizedY * _sourceGrip.ActualHeight), this);
                DependencyObject d = this.InputHitTest(p) as DependencyObject;
                while (d != null)
                {
                    if (ReferenceEquals(d, _sourceGrip)) return true;
                    d = VisualTreeHelper.GetParent(d);
                }
                return false;
            }
            catch { return false; }
        }
        public Button CopyButton { get { return _copyBtn; } }
        public Button ActionButton { get { return _actionBtn; } }
        public Button CloseButton { get { return _closeBtn; } }
        public CardState State { get { return _state; } }
        public string ResultText { get { return _translationText; } }
        public string SourceText { get { return _sourceText; } }
        public string ChipText { get { return _chipText.Text; } }
        public string TargetLabel { get { return _targetLabel; } }
        public string SelectedHistoryId { get { return _selectedHistoryId; } }
        public ScrollViewer HistoryScrollViewer { get { return _historyScroll; } }
        public double HistoryScrollViewportHeight { get { return _historyScroll != null ? _historyScroll.ViewportHeight : 0; } }
        public double HistoryScrollExtentHeight { get { return _historyScroll != null ? _historyScroll.ExtentHeight : 0; } }
        public double HistoryScrollableHeight { get { return _historyScroll != null ? _historyScroll.ScrollableHeight : 0; } }
        public double HistoryScrollVerticalOffset { get { return _historyScroll != null ? _historyScroll.VerticalOffset : 0; } }
        public double HistoryScrollActualHeight { get { return _historyScroll != null ? _historyScroll.ActualHeight : 0; } }
        public double HistoryScrollDesiredHeight { get { return _historyScroll != null ? _historyScroll.DesiredSize.Height : 0; } }
        public string HistoryScrollBarVisibility { get { return _historyScroll != null ? _historyScroll.ComputedVerticalScrollBarVisibility.ToString() : ""; } }
        public double SidebarActualHeight { get { return _sidebar != null ? _sidebar.ActualHeight : 0; } }
        public double SidebarHostActualHeight { get { return _sidebarHost != null ? _sidebarHost.ActualHeight : 0; } }
        public double SidebarHostDesiredHeight { get { return _sidebarHost != null ? _sidebarHost.DesiredSize.Height : 0; } }
        public double SidebarDesiredHeight { get { return _sidebar != null ? _sidebar.DesiredSize.Height : 0; } }
        public double CardActualHeight { get { return ActualHeight; } }
        public double LayoutActualHeight { get { return _layout != null ? _layout.ActualHeight : 0; } }
        public string RouteText { get { return _routeText.Text; } }
        public string CopyLabel { get { return _copyBtn.Label; } }
        public string ActionLabel { get { return _actionBtn.Label; } }
        public bool ActionVisible { get { return _actionBtn.Visibility == Visibility.Visible; } }
        public bool CopyVisible { get { return _copyBtn.Visibility == Visibility.Visible; } }
        public bool SourceVisible { get { return _sourceBlock.Visibility == Visibility.Visible; } }
        public bool ErrorVisible { get { return _errorPanel.Visibility == Visibility.Visible; } }
        public bool LoadingVisible { get { return _loadingPanel.Visibility == Visibility.Visible; } }
        public bool HistoryEmptyVisible { get { return _historyEmptyPanel.Visibility == Visibility.Visible; } }
        public string ErrorMessage { get { return _errorText.Text; } }

        public void ApplyPalette(Palette p)
        {
            _palette = p;
            _shadow.Background = p.CardBg;
            _shadow.BorderBrush = p.CardBorder;
            Ui.SetShadow(_shadow, p);
            _badge.Background = MakeBadgeBrush(p);
            _title.Foreground = p.TextPrimary;
            try { if (_langPopup != null && _langPopup.IsOpen) _langPopup.IsOpen = false; } catch { }
            _langButton.Background = p.AccentSoft;
            _langButton.Foreground = p.ChipText;
            _langLabel.Foreground = p.ChipText;
            _langChevron.Stroke = p.ChipText;
            _dragGripVisual.Fill = p.TextMuted;
            _resizeGripVisual.Stroke = p.TextMuted;
            _sourceBlock.Background = p.SurfaceBg;
            _sourceBlock.BorderBrush = p.SurfaceBorder;
            _sourceLabel.Foreground = p.SourceLabel;
            _sourceCount.Foreground = p.TextMuted;
            _sourceBox.Foreground = p.SourceText;
            _sourceBox.SelectionBrush = p.AccentStrong;
            _sourceBox.CaretBrush = p.Accent;
            _translationBox.Foreground = p.TextPrimary;
            _translationBox.SelectionBrush = p.AccentStrong;
            _translationBox.CaretBrush = p.Accent;
            _spinnerPath.Stroke = p.Accent;
            _loadingText.Foreground = p.TextSecondary;
            _skeleton1.Background = p.Skeleton;
            _skeleton2.Background = p.Skeleton;
            _errorPanel.Background = p.DangerSoft;
            _errorPanel.BorderBrush = p.DangerBorder;
            _errorIcon.Stroke = p.DangerText;
            _errorText.Foreground = p.DangerText;
            _stoppedPanel.Background = p.ChipNeutralBg;
            _stoppedPanel.BorderBrush = p.SurfaceBorder;
            _stoppedIcon.Fill = p.TextMuted;
            _stoppedText.Foreground = p.TextSecondary;
            _routeIcon.Fill = p.Accent;
            _routeText.Foreground = p.TextMuted;
            _closeBtn.ApplyPalette(p);
            _copyBtn.ApplyPalette(p);
            _actionBtn.ApplyPalette(p);
            if (_sidebar != null)
            {
                _sidebar.Background = p.SurfaceBg;
                _sidebar.BorderBrush = p.SurfaceBorder;
                _sidebarTitle.Foreground = p.TextSecondary;
                _sidebarCount.Foreground = p.TextMuted;
                _historyEmptyTitle.Foreground = p.TextSecondary;
                _historyEmptyHint.Foreground = p.TextMuted;
                _historyEmptyMainIcon.Stroke = p.TextMuted;
                _historyEmptyMainTitle.Foreground = p.TextSecondary;
                _historyEmptyMainHint.Foreground = p.TextMuted;
            }
            ApplyChipVisual();
            Resources["ScrollThumbBrush"] = p.ScrollThumb;
            Resources["ScrollThumbHoverBrush"] = p.ScrollThumbHover;
            RebuildHistoryList();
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

        public void SetShowSource(bool show)
        {
            _showSource = show;
            UpdateSourceVisibility();
        }

        /// <summary>Set the selected language for the current card (does not raise an event).</summary>
        public void SetTargetChoice(string code)
        {
            _targetChoice = IsTargetLanguage(code) ? code : "auto";
            UpdateLanguageButton();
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
                UIElement menu = BuildLanguageMenu();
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
            if (!changed) return;
            Action<string> h = TargetLanguageChanged;
            if (h != null) h(code);
        }

        private void UpdateLanguageButton()
        {
            if (_langLabel == null) return;
            string text;
            if (_targetChoice == "auto")
            {
                text = _targetLabel.Length > 0 ? "自动 · " + _targetLabel : "自动";
            }
            else
            {
                text = "译为" + TargetLanguageLabel(_targetChoice);
            }
            _langLabel.Text = text;
            if (_langButton != null)
            {
                string tip = _targetChoice == "auto"
                    ? "选择翻译目标语言（当前：自动，中文→英文、其他→中文）"
                    : "选择翻译目标语言（当前：" + TargetLanguageLabel(_targetChoice) + "）";
                ToolTipService.SetToolTip(_langButton, tip);
            }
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

        private UIElement BuildLanguageMenu()
        {
            Palette p = _palette;
            Grid wrap = new Grid();
            wrap.Margin = new Thickness(16);
            Border shell = new Border();
            shell.Width = 230;
            shell.CornerRadius = new CornerRadius(12);
            shell.BorderThickness = new Thickness(1);
            shell.Background = p.MenuBg;
            shell.BorderBrush = p.MenuBorder;
            shell.Padding = new Thickness(5);
            shell.Effect = Ui.Shadow(p);
            wrap.Children.Add(shell);

            StackPanel stack = new StackPanel();
            stack.Orientation = Orientation.Vertical;
            shell.Child = stack;
            ControlTemplate rowTemplate = BuildLanguageRowTemplate();
            for (int i = 0; i < TargetLanguageCodes.Length; i++)
            {
                string code = TargetLanguageCodes[i];
                string label = TargetLanguageLabels[i];
                bool selected = string.Equals(code, _targetChoice, StringComparison.Ordinal);
                Button row = new Button();
                row.Template = rowTemplate;
                row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                row.Background = selected ? p.AccentSoft : Brushes.Transparent;
                row.Foreground = selected ? p.ChipText : p.MenuText;
                row.BorderThickness = new Thickness(0);
                row.Padding = new Thickness(0);
                row.Margin = new Thickness(0, 1, 0, 1);
                row.Cursor = Cursors.Hand;
                row.Focusable = true;
                row.IsTabStop = true;
                Grid content = new Grid();
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                TextBlock text = Ui.Text(label, 12.5, selected ? FontWeights.SemiBold : FontWeights.Normal,
                    selected ? p.ChipText : p.MenuText);
                text.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(text, 0);
                content.Children.Add(text);
                if (selected)
                {
                    TextBlock check = Ui.Text("✓", 12.5, FontWeights.SemiBold, p.ChipText);
                    check.Margin = new Thickness(10, 0, 2, 0);
                    check.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(check, 1);
                    content.Children.Add(check);
                }
                row.Content = content;
                row.Click += delegate
                {
                    CloseLanguageMenu();
                    SelectTargetLanguage(code);
                };
                row.MouseEnter += delegate { if (!selected) row.Background = p.MenuHover; };
                row.MouseLeave += delegate { if (!selected) row.Background = Brushes.Transparent; };
                stack.Children.Add(row);
            }
            return wrap;
        }

        public void SetSource(string text)
        {
            _sourceText = text ?? "";
            _sourceBox.Text = _sourceText;
            int n = 0;
            for (int i = 0; i < _sourceText.Length; i++)
            {
                char c = _sourceText[i];
                if (c != '\n' && c != '\r') n++;
            }
            _sourceCount.Text = "· " + n + " 字符";
            UpdateSourceVisibility();
        }

        // ------------------------------------------------------------------
        // source quote height: draggable bottom edge, session memory, clamping
        // ------------------------------------------------------------------

        /// <summary>
        /// Set the source text-box height. NaN restores the automatic content-height
        /// mode (capped at MaxSourceHeight). Programmatic: raises no events.
        /// </summary>
        public void SetSourceHeight(double height)
        {
            if (_sourceBox == null) return;
            if (double.IsNaN(height) || height <= 0)
            {
                _sourceHeight = double.NaN;
                _sourceBox.Height = double.NaN;
                _sourceBox.MaxHeight = MaxSourceHeight;
                return;
            }
            double h = Math.Round(Math.Min(Math.Max(height, MinSourceHeight), HardMaxSourceHeight));
            _sourceHeight = h;
            _sourceBox.MaxHeight = h;
            _sourceBox.Height = h;
        }

        /// <summary>Restore automatic source height and notify listeners (double-click near the bottom edge).</summary>
        public void ResetSourceHeight()
        {
            SetSourceHeight(double.NaN);
            EventHandler h = SourceHeightReset;
            if (h != null) h(this, EventArgs.Empty);
        }

        public bool IsSourceHeightAutomatic { get { return double.IsNaN(_sourceHeight); } }

        private double CurrentSourceBoxHeight()
        {
            if (_sourceBox != null && _sourceBox.ActualHeight > 0) return _sourceBox.ActualHeight;
            return double.IsNaN(_sourceHeight) ? MaxSourceHeight : _sourceHeight;
        }

        /// <summary>
        /// Largest source box height that still leaves the translation body its
        /// minimum usable height (MinBodyHeight, or its shorter natural content
        /// height for a one-line result). In an auto-height window the card may
        /// first grow up to its MaxHeight; in a user-resized (manual) card the
        /// space is shared with the translation area at the current window height.
        /// </summary>
        private double ComputeMaxSourceHeight()
        {
            double current = CurrentSourceBoxHeight();
            double body = _body != null ? _body.ActualHeight : 0;
            // A short translation has less than MinBodyHeight of natural content:
            // its own content height is then the floor, not MinBodyHeight. When the
            // body is currently squeezed below that floor (bodyDelta < 0) the source
            // must give space back; when it has spare room, the source may take it.
            double natural = NaturalBodyHeight();
            double effectiveMin = Math.Min(MinBodyHeight, natural);
            double max = current + body - effectiveMin;
            Window win = Window.GetWindow(this);
            if (win != null && win.SizeToContent == SizeToContent.Height)
            {
                double cap = win.MaxHeight;
                if (!double.IsInfinity(cap) && cap > 0 && ActualHeight > 0)
                {
                    max += Math.Max(0, cap - ActualHeight);
                }
            }
            if (max < MinSourceHeight) max = MinSourceHeight;
            if (max > HardMaxSourceHeight) max = HardMaxSourceHeight;
            return max;
        }

        /// <summary>
        /// Height the body content naturally wants (without the window-height
        /// constraint). Used only to tell a genuinely short translation apart from
        /// one that a tall source box or shrunken window has squeezed.
        /// </summary>
        private double NaturalBodyHeight()
        {
            double bodyActual = _body != null ? _body.ActualHeight : 0;
            double natural = bodyActual;
            bool translationVisible = _translationBox != null && _translationBox.Visibility == Visibility.Visible;
            try
            {
                if (translationVisible)
                {
                    // TextBox margin top is 14 DIP; ExtentHeight is the wrapped text height.
                    natural = 14.0 + _translationBox.ExtentHeight;
                }
                else if (_loadingPanel != null && _loadingPanel.Visibility == Visibility.Visible)
                {
                    natural = 16.0 + _loadingPanel.ActualHeight;
                }
                else if (_errorPanel != null && _errorPanel.Visibility == Visibility.Visible)
                {
                    natural = 14.0 + _errorPanel.ActualHeight;
                }
                else if (_stoppedPanel != null && _stoppedPanel.Visibility == Visibility.Visible)
                {
                    natural = 14.0 + _stoppedPanel.ActualHeight;
                }
                else if (_historyEmptyPanel != null && _historyEmptyPanel.Visibility == Visibility.Visible)
                {
                    natural = 40.0 + _historyEmptyPanel.ActualHeight;
                }
            }
            catch { }
            // Loading / error / stopped placeholders are short; not knowing their
            // exact content height is fine because they should always get at least
            // MinBodyHeight of room when space is tight. Only the translation text
            // can legitimately be shorter than the minimum (a one-line result).
            if (!translationVisible && natural < MinBodyHeight + 1.0) natural = MinBodyHeight + 1.0;
            if (natural < bodyActual) natural = bodyActual;
            return natural;
        }

        /// <summary>
        /// Shrink a user-chosen source height when the layout no longer has room for
        /// it (for example after shrinking the card with the bottom-right grip).
        /// Returns true when the height changed.
        /// </summary>
        public bool ClampSourceHeight()
        {
            if (double.IsNaN(_sourceHeight) || _sourceBox == null || _layout == null) return false;
            if (_layout.ActualHeight <= 0 || _sourceBox.ActualHeight <= 0) return false;
            double max = ComputeMaxSourceHeight();
            if (_sourceHeight <= max + 0.25) return false;
            double next = Math.Max(MinSourceHeight, Math.Round(max));
            if (next >= _sourceHeight) return false;
            _sourceHeight = next;
            _sourceBox.MaxHeight = next;
            _sourceBox.Height = next;
            return true;
        }

        private void ApplySourceHeight(double target, double minHeight)
        {
            if (_sourceBox == null) return;
            double min = Math.Max(1, Math.Min(MinSourceHeight, minHeight));
            double max = ComputeMaxSourceHeight();
            if (max < min) max = min;
            double next = Math.Round(Math.Min(Math.Max(target, min), max));
            if (!double.IsNaN(_sourceHeight) && Math.Abs(_sourceHeight - next) < 0.5) return;
            _sourceHeight = next;
            _sourceBox.MaxHeight = next;
            _sourceBox.Height = next;
        }

        private void OnSourceGripPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                e.Handled = true;
                ResetSourceHeight();
            }
        }

        private void OnSourceGripDragStarted(object sender, DragStartedEventArgs e)
        {
            // Capture the absolute cursor Y: in auto-height mode the window itself
            // grows/repositions while dragging, so Thumb-relative deltas could jump.
            _sourceDragStartHeight = CurrentSourceBoxHeight();
            _sourceDragMinHeight = Math.Min(MinSourceHeight, _sourceDragStartHeight);
            _sourceDragStartCursorY = double.NaN;
            Native.POINT cur;
            if (Native.GetCursorPos(out cur)) _sourceDragStartCursorY = cur.Y;
            double dpi = 96.0;
            try { dpi = VisualTreeHelper.GetDpi(this).DpiScaleY * 96.0; } catch { }
            if (dpi < 48.0) dpi = 96.0;
            _sourceDragScale = dpi / 96.0;
            _sourceDragging = true;
            _sourceDragChanged = false;
            EventHandler h = SourceResizeStarted;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void OnSourceGripDragDelta(object sender, DragDeltaEventArgs e)
        {
            if (!_sourceDragging) return;
            try
            {
                double delta = e.VerticalChange;
                if (!double.IsNaN(_sourceDragStartCursorY))
                {
                    Native.POINT cur;
                    if (Native.GetCursorPos(out cur))
                    {
                        delta = (cur.Y - _sourceDragStartCursorY) / _sourceDragScale;
                    }
                }
                double before = _sourceHeight;
                ApplySourceHeight(_sourceDragStartHeight + delta, _sourceDragMinHeight);
                if (!double.IsNaN(_sourceHeight) && (double.IsNaN(before) || Math.Abs(_sourceHeight - before) >= 0.5))
                {
                    _sourceDragChanged = true;
                }
            }
            catch (Exception ex) { Log.Exception("source height drag", ex); }
        }

        private void OnSourceGripDragCompleted(object sender, DragCompletedEventArgs e)
        {
            if (!_sourceDragging) return;
            _sourceDragging = false;
            // A plain click (including the first click of a double-click reset)
            // sometimes raises DragStarted/DragCompleted without moving; only
            // report a real height change to the window/persistence layer.
            if (!_sourceDragChanged) return;
            EventHandler h = SourceResizeCompleted;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Reset to the loading placeholder for a fresh translation request.</summary>
        public void ShowLoading()
        {
            ResetCopyFeedback();
            _state = CardState.Loading;
            _translationText = "";
            _target = "";
            _targetLabel = "";
            _route = "";
            _routeText.Text = "DeepSeek Harness";
            _stick = true;
            _suppressScrollTracking = true;
            try { _translationBox.Text = ""; } catch { }
            _suppressScrollTracking = false;
            _chip.Visibility = Visibility.Collapsed;
            SetChip("正在翻译…", ChipTone.Accent);
            UpdateLanguageButton();
            SetStateLoadingVisual();
            UpdateFooter();
            StartLoadingAnimations();
        }

        /// <summary>Host resolved the target language / route. Ignored once the request finished.</summary>
        public void ApplyStatus(string phase, string target, string targetLabel, string route)
        {
            if (_state != CardState.Loading && _state != CardState.Streaming) return;
            if (!string.IsNullOrEmpty(target)) _target = target;
            if (!string.IsNullOrEmpty(targetLabel)) _targetLabel = targetLabel;
            else if (_targetLabel.Length == 0 && _target.Length > 0) _targetLabel = FallbackLabel(_target);
            if (!string.IsNullOrEmpty(route)) _route = route;
            UpdateActiveChip();
            UpdateRoute();
        }

        public void ApplyDelta(string accumulated)
        {
            if (_state != CardState.Loading && _state != CardState.Streaming) return;
            string t = accumulated ?? "";
            if (t.Length == 0) return;
            bool first = _state == CardState.Loading;
            _state = CardState.Streaming;
            bool stick = _stick;
            _translationText = t;
            StopLoadingAnimations();
            _loadingPanel.Visibility = Visibility.Collapsed;
            _errorPanel.Visibility = Visibility.Collapsed;
            _stoppedPanel.Visibility = Visibility.Collapsed;
            _historyEmptyPanel.Visibility = Visibility.Collapsed;
            _translationBox.Visibility = Visibility.Visible;
            if (!string.Equals(_translationBox.Text, t, StringComparison.Ordinal))
            {
                _suppressScrollTracking = true;
                _translationBox.Text = t;
                _suppressScrollTracking = false;
            }
            UpdateActiveChip();
            UpdateRoute();
            UpdateFooter();
            if (stick) ScheduleScrollToEnd();
            if (first) AttachScrollHooks();
        }

        public void ApplyDone(string finalText, string route, string targetLabel)
        {
            if (_state != CardState.Loading && _state != CardState.Streaming) return;
            string t = finalText ?? "";
            if (t.Length == 0) t = _translationText;
            if (!string.IsNullOrEmpty(route)) _route = route;
            if (!string.IsNullOrEmpty(targetLabel)) _targetLabel = targetLabel;
            else if (_targetLabel.Length == 0 && _target.Length > 0) _targetLabel = FallbackLabel(_target);
            if (t.Length == 0)
            {
                ApplyError("翻译结果为空，请重试。");
                return;
            }
            ResetCopyFeedback();
            _state = CardState.Done;
            bool stick = _stick;
            bool changed = !string.Equals(_translationText, t, StringComparison.Ordinal);
            _translationText = t;
            StopLoadingAnimations();
            _loadingPanel.Visibility = Visibility.Collapsed;
            _errorPanel.Visibility = Visibility.Collapsed;
            _stoppedPanel.Visibility = Visibility.Collapsed;
            _translationBox.Visibility = Visibility.Visible;
            if (changed)
            {
                _suppressScrollTracking = true;
                _translationBox.Text = t;
                _suppressScrollTracking = false;
            }
            UpdateActiveChip();
            UpdateRoute();
            UpdateFooter();
            if (stick && changed) ScheduleScrollToEnd();
        }

        public void ApplyError(string message)
        {
            if (_state != CardState.Loading && _state != CardState.Streaming) return;
            ResetCopyFeedback();
            _state = CardState.Error;
            StopLoadingAnimations();
            _loadingPanel.Visibility = Visibility.Collapsed;
            _translationBox.Visibility = Visibility.Collapsed;
            _stoppedPanel.Visibility = Visibility.Collapsed;
            _historyEmptyPanel.Visibility = Visibility.Collapsed;
            _errorPanel.Visibility = Visibility.Visible;
            string m = (message ?? "").Trim();
            if (m.Length == 0) m = "翻译失败，请稍后重试。";
            if (m.Length > 600) m = m.Substring(0, 600) + "…";
            _errorText.Text = m;
            _chip.Visibility = Visibility.Visible;
            SetChip("翻译失败", ChipTone.Error);
            UpdateLanguageButton();
            UpdateFooter();
        }

        /// <summary>User pressed 停止. Keeps partial text visible when there is any.</summary>
        public void ShowStopped()
        {
            if (_state != CardState.Loading && _state != CardState.Streaming) return;
            ResetCopyFeedback();
            _state = CardState.Stopped;
            StopLoadingAnimations();
            _loadingPanel.Visibility = Visibility.Collapsed;
            _errorPanel.Visibility = Visibility.Collapsed;
            _historyEmptyPanel.Visibility = Visibility.Collapsed;
            if (_translationText.Length > 0)
            {
                _translationBox.Visibility = Visibility.Visible;
                _stoppedPanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                _translationBox.Visibility = Visibility.Collapsed;
                _stoppedPanel.Visibility = Visibility.Visible;
            }
            _chip.Visibility = Visibility.Visible;
            SetChip("已停止", ChipTone.Neutral);
            UpdateLanguageButton();
            UpdateFooter();
        }

        public void ShowCopyFeedback(bool ok)
        {
            _copyTimer.Stop();
            _copyFeedbackActive = true;
            _copyBtn.SetVariant(ButtonVariant.Primary);
            _copyBtn.SetTone(ok ? ButtonTone.Success : ButtonTone.Error);
            if (ok) _copyBtn.SetLabel("已复制", Ui.IconCheck, false);
            else _copyBtn.SetLabel("复制失败", Ui.IconError, false);
            _copyTimer.Interval = ok ? TimeSpan.FromMilliseconds(1500) : TimeSpan.FromMilliseconds(1900);
            _copyTimer.Start();
        }

        public void ResetCopyFeedback()
        {
            try { _copyTimer.Stop(); } catch { }
            _copyFeedbackActive = false;
            _copyBtn.SetTone(ButtonTone.None);
            _copyBtn.SetLabel("复制译文", Ui.IconCopy, false);
        }

        // ------------------------------------------------------------------
        // internal state rendering
        // ------------------------------------------------------------------
        private void SetStateLoadingVisual()
        {
            _loadingPanel.Visibility = Visibility.Visible;
            _errorPanel.Visibility = Visibility.Collapsed;
            _stoppedPanel.Visibility = Visibility.Collapsed;
            _historyEmptyPanel.Visibility = Visibility.Collapsed;
            _translationBox.Visibility = Visibility.Collapsed;
        }

        private void UpdateActiveChip()
        {
            if (_targetLabel.Length == 0) SetChip("正在翻译…", ChipTone.Accent);
            else SetChip(TargetChipText(_targetLabel), ChipTone.Accent);
            _chip.Visibility = Visibility.Collapsed;
            UpdateLanguageButton();
        }

        private void UpdateRoute()
        {
            _routeText.Text = _route.Length > 0 ? _route : "DeepSeek Harness";
            _routeText.ToolTip = _route.Length > 0 ? _route : null;
        }

        private void UpdateSourceVisibility()
        {
            Visibility vis = (_showSource && _sourceText.Length > 0) ? Visibility.Visible : Visibility.Collapsed;
            _sourceBlock.Visibility = vis;
            if (_sourceGrip != null) _sourceGrip.Visibility = vis;
        }

        // ------------------------------------------------------------------
        // bottom fade for overflowing source / translation text
        // ------------------------------------------------------------------

        /// <summary>
        /// Fade the bottom lines of a text box when its content overflows vertically.
        /// The mask is applied to the inner ScrollContentPresenter, so the thin
        /// scrollbar stays fully visible and the fade reveals the real card/source
        /// background underneath instead of matching a solid colour.
        /// Returns true while the box overflows and a fade mask is active.
        /// </summary>
        private static bool ApplyBottomFade(TextBox box, ScrollContentPresenter presenter)
        {
            if (box == null || presenter == null) return false;
            bool overflow = box.Visibility == Visibility.Visible
                && box.ActualHeight > 1
                && box.ExtentHeight > box.ViewportHeight + 0.5;
            if (!overflow)
            {
                if (presenter.OpacityMask != null) presenter.OpacityMask = null;
                return false;
            }
            // Once the scrollbar is at the bottom (the last line is fully visible),
            // remove the mask so the final line is not dimmed. The fade returns when
            // the user scrolls back up. A small tolerance avoids flicker near the end.
            double scrollable = box.ExtentHeight - box.ViewportHeight;
            if (scrollable <= 0.5 || box.VerticalOffset >= scrollable - 1.0)
            {
                if (presenter.OpacityMask != null) presenter.OpacityMask = null;
                return false;
            }
            double h = presenter.ActualHeight > 1 ? presenter.ActualHeight : box.ActualHeight;
            if (h <= 1) return false;
            double fade = Math.Min(FadeHeight, h * 0.55);
            if (fade < 10) fade = Math.Min(10, h * 0.6);
            double start = Math.Max(0.0, 1.0 - fade / h);
            double tail = 1.0 - start;
            LinearGradientBrush mask = new LinearGradientBrush();
            mask.StartPoint = new Point(0, 0);
            mask.EndPoint = new Point(0, 1);
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.0));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), start));
            // Deeper-than-linear ease-out: the text is already quite faint by the
            // time the viewport clips its last line, avoiding a visible cut edge.
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(190, 0, 0, 0), Math.Min(1.0, start + tail * 0.22)));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(105, 0, 0, 0), Math.Min(1.0, start + tail * 0.47)));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(32, 0, 0, 0), Math.Min(1.0, start + tail * 0.72)));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(8, 0, 0, 0), Math.Min(1.0, start + tail * 0.88)));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0));
            mask.Freeze();
            presenter.OpacityMask = mask;
            return true;
        }

        private static ScrollContentPresenter FindContentPresenter(TextBox box)
        {
            if (box == null) return null;
            try
            {
                box.ApplyTemplate();
                return FindVisualChild<ScrollContentPresenter>(box);
            }
            catch { return null; }
        }

        private void UpdateFadeMasks()
        {
            try
            {
                AttachScrollHooks();
                AttachSourceScrollHooks();
                if (_sourceContentPresenter == null && _sourceBox != null) _sourceContentPresenter = FindContentPresenter(_sourceBox);
                if (_translationContentPresenter == null && _translationBox != null) _translationContentPresenter = FindContentPresenter(_translationBox);
                _sourceFadeActive = ApplyBottomFade(_sourceBox, _sourceContentPresenter);
                _translationFadeActive = ApplyBottomFade(_translationBox, _translationContentPresenter);
            }
            catch (Exception ex) { Log.Exception("bottom fade", ex); }
        }

        /// <summary>Dev/test helper: scroll the source or translation text to an offset.</summary>
        public void DevScrollText(string target, double offset)
        {
            try
            {
                if (string.Equals(target, "source", StringComparison.Ordinal))
                {
                    AttachSourceScrollHooks();
                    if (_sourceScroll != null) _sourceScroll.ScrollToVerticalOffset(offset);
                    else if (_sourceBox != null) _sourceBox.ScrollToVerticalOffset(offset);
                }
                else
                {
                    AttachScrollHooks();
                    if (_resultScroll != null) _resultScroll.ScrollToVerticalOffset(offset);
                    else if (_translationBox != null) _translationBox.ScrollToVerticalOffset(offset);
                }
            }
            catch { }
        }

        private void UpdateFooter()
        {
            bool loading = _state == CardState.Loading;
            bool streaming = _state == CardState.Streaming;
            bool done = _state == CardState.Done;
            bool stopped = _state == CardState.Stopped;
            bool error = _state == CardState.Error;
            bool hasText = _translationText.Length > 0;

            bool copyAllowed = done || streaming || stopped;
            bool copyVisible = copyAllowed && (hasText || done);
            if (!copyVisible && _copyFeedbackActive) ResetCopyFeedback();

            if (copyVisible)
            {
                _copyBaseVariant = (done || streaming) ? ButtonVariant.Primary : ButtonVariant.Secondary;
                _copyBtn.Visibility = Visibility.Visible;
                _copyBtn.IsEnabled = hasText;
                if (!_copyFeedbackActive)
                {
                    _copyBtn.SetVariant(_copyBaseVariant);
                    _copyBtn.SetTone(ButtonTone.None);
                    _copyBtn.SetLabel("复制译文", Ui.IconCopy, false);
                }
            }
            else
            {
                _copyBtn.Visibility = Visibility.Collapsed;
            }

            if (loading || streaming)
            {
                _actionBtn.Visibility = Visibility.Visible;
                _actionBtn.IsEnabled = true;
                _actionBtn.SetVariant(ButtonVariant.Secondary);
                _actionBtn.SetTone(ButtonTone.None);
                _actionBtn.SetLabel("停止", Ui.IconStop, true);
                AutomationProperties.SetName(_actionBtn, "停止翻译");
            }
            else if (stopped || error)
            {
                _actionBtn.Visibility = Visibility.Visible;
                _actionBtn.IsEnabled = true;
                _actionBtn.SetVariant(ButtonVariant.Primary);
                _actionBtn.SetTone(ButtonTone.None);
                _actionBtn.SetLabel("重试", Ui.IconRetry, false);
                AutomationProperties.SetName(_actionBtn, "重试翻译");
            }
            else
            {
                _actionBtn.Visibility = Visibility.Collapsed;
            }
        }

        private static string FallbackLabel(string target)
        {
            string t = (target ?? "").Trim().ToLowerInvariant();
            if (t == "zh" || t == "zh-cn" || t == "zh-hans" || t == "chinese") return "中文";
            if (t == "zh-tw" || t == "zh-hant") return "繁體中文";
            if (t == "en" || t == "english") return "English";
            if (t == "ja" || t == "japanese") return "日本語";
            if (t == "ko" || t == "korean") return "한국어";
            return target ?? "";
        }

        private static bool ContainsCjk(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] >= 0x2E80) return true;
            }
            return false;
        }

        private static string TargetChipText(string label)
        {
            string l = (label ?? "").Trim();
            if (l.Length == 0) return "正在翻译…";
            if (ContainsCjk(l)) return "译为" + l;
            return "Translate to " + l;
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

        // ------------------------------------------------------------------
        // animations
        // ------------------------------------------------------------------
        private void StartLoadingAnimations()
        {
            try
            {
                DoubleAnimation spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9));
                spin.RepeatBehavior = RepeatBehavior.Forever;
                _spinnerRotate.BeginAnimation(RotateTransform.AngleProperty, spin);
                DoubleAnimation pulse = new DoubleAnimation(0.32, 0.95, TimeSpan.FromMilliseconds(1050));
                pulse.AutoReverse = true;
                pulse.RepeatBehavior = RepeatBehavior.Forever;
                SineEase ease = new SineEase();
                ease.EasingMode = EasingMode.EaseInOut;
                pulse.EasingFunction = ease;
                _skeleton1.BeginAnimation(UIElement.OpacityProperty, pulse);
                _skeleton2.BeginAnimation(UIElement.OpacityProperty, pulse);
            }
            catch { }
        }

        private void StopLoadingAnimations()
        {
            try
            {
                _spinnerRotate.BeginAnimation(RotateTransform.AngleProperty, null);
                _skeleton1.BeginAnimation(UIElement.OpacityProperty, null);
                _skeleton2.BeginAnimation(UIElement.OpacityProperty, null);
                _skeleton1.Opacity = 0.6;
                _skeleton2.Opacity = 0.5;
            }
            catch { }
        }

        // ------------------------------------------------------------------
        // auto-scroll while streaming
        // ------------------------------------------------------------------
        private void AttachScrollHooks()
        {
            if (_resultScroll != null) return;
            try
            {
                _translationBox.ApplyTemplate();
                ScrollViewer sv = _translationBox.Template.FindName("PART_ContentHost", _translationBox) as ScrollViewer;
                if (sv == null)
                {
                    sv = FindVisualChild<ScrollViewer>(_translationBox);
                }
                if (sv != null)
                {
                    _resultScroll = sv;
                    sv.ScrollChanged += OnResultScrollChanged;
                }
            }
            catch { }
        }

        private void AttachSourceScrollHooks()
        {
            if (_sourceScroll != null) return;
            try
            {
                _sourceBox.ApplyTemplate();
                ScrollViewer sv = _sourceBox.Template.FindName("PART_ContentHost", _sourceBox) as ScrollViewer;
                if (sv == null) sv = FindVisualChild<ScrollViewer>(_sourceBox);
                if (sv != null)
                {
                    _sourceScroll = sv;
                    sv.ScrollChanged += delegate { UpdateFadeMasks(); };
                }
            }
            catch { }
        }

        private void OnResultScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            UpdateFadeMasks();
            if (_suppressScrollTracking) return;
            // Content growth alone must not cancel stickiness; an explicit offset change
            // (user wheel/drag or our own ScrollToEnd) decides whether we follow the end.
            if (e.ExtentHeightChange != 0) return;
            if (Math.Abs(e.VerticalChange) > 0.01)
            {
                ScrollViewer sv = _resultScroll;
                if (sv != null)
                {
                    double gap = sv.ExtentHeight - sv.VerticalOffset - sv.ViewportHeight;
                    _stick = gap <= 14;
                }
            }
        }

        private void ScheduleScrollToEnd()
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                try
                {
                    if (!_stick) return;
                    AttachScrollHooks();
                    if (_resultScroll != null)
                    {
                        _resultScroll.ScrollToEnd();
                    }
                    else
                    {
                        _translationBox.ScrollToEnd();
                    }
                    _stick = true;
                }
                catch { }
            }), DispatcherPriority.Loaded);
        }

        private static T FindVisualChild<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) return null;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                DependencyObject c = VisualTreeHelper.GetChild(root, i);
                T t = c as T;
                if (t != null) return t;
                T deeper = FindVisualChild<T>(c);
                if (deeper != null) return deeper;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // thin themed scrollbars (XAML only for the ScrollBar template)
        // ------------------------------------------------------------------
        private void TryInstallThinScrollBars()
        {
            try
            {
                Resources["ScrollThumbBrush"] = _palette.ScrollThumb;
                Resources["ScrollThumbHoverBrush"] = _palette.ScrollThumbHover;
                string xaml =
                    "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ScrollBar}'>"
                    + "<Setter Property='OverridesDefaultStyle' Value='True'/>"
                    + "<Setter Property='Background' Value='Transparent'/>"
                    + "<Setter Property='Width' Value='10'/>"
                    + "<Setter Property='MinWidth' Value='10'/>"
                    + "<Setter Property='Template'><Setter.Value>"
                    + "<ControlTemplate TargetType='{x:Type ScrollBar}'><Grid Background='Transparent'>"
                    + "<Track x:Name='PART_Track' IsDirectionReversed='True' Focusable='False'>"
                    + "<Track.DecreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageUpCommand}' Focusable='False' IsTabStop='False'><RepeatButton.Template><ControlTemplate TargetType='{x:Type RepeatButton}'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>"
                    + "<Track.Thumb><Thumb Focusable='False' IsTabStop='False'><Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'><Border x:Name='thumb' Background='{DynamicResource ScrollThumbBrush}' CornerRadius='3' Margin='4,2,2,2'/><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='thumb' Property='Background' Value='{DynamicResource ScrollThumbHoverBrush}'/></Trigger><Trigger Property='IsDragging' Value='True'><Setter TargetName='thumb' Property='Background' Value='{DynamicResource ScrollThumbHoverBrush}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>"
                    + "<Track.IncreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageDownCommand}' Focusable='False' IsTabStop='False'><RepeatButton.Template><ControlTemplate TargetType='{x:Type RepeatButton}'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>"
                    + "</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>";
                Style style = XamlReader.Parse(xaml) as Style;
                if (style != null) Resources[typeof(ScrollBar)] = style;
            }
            catch (Exception ex)
            {
                Log.Exception("thin scrollbar style (falling back to default)", ex);
            }
        }

        /// <summary>
        /// Hosts the sidebar in the card Grid without letting the sidebar's measured
        /// height determine the card height. It is arranged at the main pane's height.
        /// </summary>
        private sealed class SidebarHost : Decorator
        {
            protected override Size MeasureOverride(Size constraint)
            {
                if (Child != null) Child.Measure(new Size(constraint.Width, double.PositiveInfinity));
                return new Size(0, 0);
            }

            protected override Size ArrangeOverride(Size arrangeSize)
            {
                FrameworkElement child = Child as FrameworkElement;
                if (child != null)
                {
                    // The sidebar is measured with infinite height so history length
                    // never inflates the auto-height window (SidebarHost reports zero
                    // desired height). Give the child the final slot height explicitly
                    // before arranging it; otherwise WPF would arrange the Border at
                    // its huge DesiredSize and the ScrollViewer could not scroll.
                    child.Height = arrangeSize.Height;
                    child.Arrange(new Rect(0, 0, arrangeSize.Width, arrangeSize.Height));
                }
                return arrangeSize;
            }
        }
    }
}
