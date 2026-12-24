using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DshScreenKit
{
    internal sealed partial class CardView
    {
        private Border _sourceBlock;
        private TextBox _sourceBox;
        private TextBlock _sourceLabel;
        private TextBlock _sourceCount;

        private Thumb _sourceGrip;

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

        private void BuildSource(Grid layout, Palette palette)
        {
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
            _sourceLabel = Ui.Text(UiText.T("source"), 11, FontWeights.SemiBold, palette.SourceLabel);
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
            AutomationProperties.SetName(_sourceGrip, UiText.T("resizeSource"));
            AutomationProperties.SetHelpText(_sourceGrip, UiText.T("resizeSource"));
            ToolTipService.SetToolTip(_sourceGrip, UiText.T("resizeSource"));
            _sourceGrip.DragStarted += OnSourceGripDragStarted;
            _sourceGrip.DragDelta += OnSourceGripDragDelta;
            _sourceGrip.DragCompleted += OnSourceGripDragCompleted;
            _sourceGrip.PreviewMouseLeftButtonDown += OnSourceGripPreviewMouseLeftButtonDown;
            sourceHost.Children.Add(_sourceGrip);
            Grid.SetRow(sourceHost, 1);
            layout.Children.Add(sourceHost);
        }

        public void SetShowSource(bool show)
        {
            _showSource = show;
            UpdateSourceVisibility();
        }

        public void SetSource(string text)
        {
            _sourceText = text ?? "";
            _sourceBox.Text = _sourceText;
            UpdateSourceCount();
            UpdateSourceVisibility();
        }

        private void UpdateSourceCount()
        {
            int n = 0;
            for (int i = 0; i < _sourceText.Length; i++)
            {
                char c = _sourceText[i];
                if (c != '\n' && c != '\r') n++;
            }
            _sourceCount.Text = "· " + n + " " + UiText.T("characters");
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

        private void UpdateSourceVisibility()
        {
            Visibility vis = (_showSource && _sourceText.Length > 0) ? Visibility.Visible : Visibility.Collapsed;
            _sourceBlock.Visibility = vis;
            if (_sourceGrip != null) _sourceGrip.Visibility = vis;
        }
    }
}
