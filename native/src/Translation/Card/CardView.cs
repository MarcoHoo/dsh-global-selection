using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal sealed partial class CardView : UserControl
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

        private readonly Thumb _resizeGrip;
        private readonly Path _resizeGripVisual;

        private readonly Grid _layout;

        private readonly DispatcherTimer _copyTimer;

        private readonly HistorySidebar _sidebar;
        private readonly SidebarHost _sidebarHost;

        private Palette _palette;
        private CardState _state = CardState.Loading;
        private ChipTone _chipTone = ChipTone.Accent;
        private bool _showSource = true;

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
        /// <summary>Raised with the language code ("auto", "zh-CN", "en-US", …) after the user picks one.</summary>
        public event Action<string> TargetLanguageChanged;

        public event Action<HistoryEntry> HistoryEntrySelected
        {
            add { _sidebar.HistoryEntrySelected += value; }
            remove { _sidebar.HistoryEntrySelected -= value; }
        }
        public event Action<string> HistoryEntryDeleted
        {
            add { _sidebar.HistoryEntryDeleted += value; }
            remove { _sidebar.HistoryEntryDeleted -= value; }
        }

        public void RefreshHistory(string id) { _sidebar.RefreshHistory(id); }
        public string SelectedHistoryId { get { return _sidebar.SelectedId; } }
        public ScrollViewer HistoryScrollViewer { get { return _sidebar.Scroller; } }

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

            BuildHeader(layout, palette);
            BuildSource(layout, palette);
            BuildResult(layout, palette);
            BuildFooter(layout, palette);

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
            AutomationProperties.SetName(_resizeGrip, UiText.T("resizeWindow"));
            ToolTipService.SetToolTip(_resizeGrip, UiText.T("resizeWindow"));

            _sidebar = new HistorySidebar(palette, OnHeaderMouseLeftButtonDown);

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

            ApplyTextDirection();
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

        /// <summary>A Thumb template with a transparent hit target (no Aero square).</summary>
        private static ControlTemplate TransparentThumbTemplate()
        {
            ControlTemplate t = new ControlTemplate(typeof(Thumb));
            FrameworkElementFactory transparentHit = new FrameworkElementFactory(typeof(Border));
            transparentHit.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            t.VisualTree = transparentHit;
            return t;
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
    }
}
