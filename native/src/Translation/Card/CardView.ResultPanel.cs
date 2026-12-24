using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal sealed partial class CardView
    {
        private Grid _body;

        private StackPanel _loadingPanel;
        private Path _spinnerPath;
        private RotateTransform _spinnerRotate;
        private Border _skeleton1;
        private Border _skeleton2;
        private TextBlock _loadingText;
        private Border _errorPanel;
        private Path _errorIcon;
        private TextBlock _errorText;
        private Border _stoppedPanel;
        private Path _stoppedIcon;
        private TextBlock _stoppedText;
        private Border _historyEmptyPanel;
        private Path _historyEmptyMainIcon;
        private TextBlock _historyEmptyMainTitle;
        private TextBlock _historyEmptyMainHint;
        private TextBox _translationBox;

        private string _translationText = "";

        private void BuildResult(Grid layout, Palette palette)
        {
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

            _loadingText = Ui.Text(UiText.T("translating"), 13.5, FontWeights.Normal, palette.TextSecondary);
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
            _stoppedText = Ui.Text(UiText.T("stopped"), 13, FontWeights.Normal, palette.TextSecondary);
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
            _historyEmptyMainTitle = Ui.Text(UiText.T("noHistory"), 15, FontWeights.Medium, palette.TextSecondary);
            _historyEmptyMainTitle.HorizontalAlignment = HorizontalAlignment.Center;
            _historyEmptyMainTitle.Margin = new Thickness(0, 10, 0, 0);
            _historyEmptyMainHint = Ui.Text(UiText.T("historyHint"), 12, FontWeights.Normal, palette.TextMuted);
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
        }

        /// <summary>Show an already-completed history entry in the right pane.</summary>
        public void ShowHistory(HistoryEntry entry, string targetChoice)
        {
            if (entry == null) return;
            ResetCopyFeedback();
            StopLoadingAnimations();
            _state = CardState.Done;
            _targetChoice = UiText.TargetCode(targetChoice) ?? "auto";
            _target = entry.ResolvedTarget;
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
            SetChip(UiText.T("translationHistory"), ChipTone.Neutral);
            UpdateLanguageButton();
            UpdateRoute();
            UpdateFooter();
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
            SetChip(UiText.T("translating"), ChipTone.Accent);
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

        private bool RenderResult(string text)
        {
            if (string.Equals(_translationText, text, StringComparison.Ordinal)) return false;
            string previous = _translationText;
            double top = _translationBox.VerticalOffset;
            _suppressScrollTracking = true;
            try
            {
                if (previous.Length > 0 && text.StartsWith(previous, StringComparison.Ordinal))
                    _translationBox.AppendText(text.Substring(previous.Length));
                else
                    _translationBox.Text = text;
                _translationText = text;
                if (!_stick && top > 0) _translationBox.ScrollToVerticalOffset(top);
            }
            finally { _suppressScrollTracking = false; }
            return true;
        }

        public void ApplyDelta(string accumulated)
        {
            if (_state != CardState.Loading && _state != CardState.Streaming) return;
            if (string.IsNullOrEmpty(accumulated)) return;
            bool first = _state == CardState.Loading;
            _state = CardState.Streaming;
            if (first)
            {
                StopLoadingAnimations();
                _loadingPanel.Visibility = Visibility.Collapsed;
                _errorPanel.Visibility = Visibility.Collapsed;
                _stoppedPanel.Visibility = Visibility.Collapsed;
                _historyEmptyPanel.Visibility = Visibility.Collapsed;
                _translationBox.Visibility = Visibility.Visible;
            }
            if (RenderResult(accumulated) && _stick) ScheduleScrollToEnd();
            if (first)
            {
                UpdateActiveChip();
                UpdateRoute();
                UpdateFooter();
                AttachScrollHooks();
            }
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
                ApplyError(null, "emptyResult");
                return;
            }
            ResetCopyFeedback();
            _state = CardState.Done;
            bool stick = _stick;
            bool changed = RenderResult(t);
            StopLoadingAnimations();
            _loadingPanel.Visibility = Visibility.Collapsed;
            _errorPanel.Visibility = Visibility.Collapsed;
            _stoppedPanel.Visibility = Visibility.Collapsed;
            _translationBox.Visibility = Visibility.Visible;
            UpdateActiveChip();
            UpdateRoute();
            UpdateFooter();
            if (stick && changed) ScheduleScrollToEnd();
        }

        private string _errorKey;

        public void ApplyError(string message, string key = null)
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
            _errorKey = key;
            string m = string.IsNullOrEmpty(key) ? (message ?? "").Trim() : UiText.T(key);
            if (m.Length == 0) m = UiText.T("failed");
            if (m.Length > 600) m = m.Substring(0, 600) + "…";
            _errorText.Text = m;
            _chip.Visibility = Visibility.Visible;
            SetChip(UiText.T("failed"), ChipTone.Error);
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
            SetChip(UiText.T("stopped"), ChipTone.Neutral);
            UpdateLanguageButton();
            UpdateFooter();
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
            if (_targetLabel.Length == 0) SetChip(UiText.T("translating"), ChipTone.Accent);
            else SetChip(TargetChipText(_targetLabel), ChipTone.Accent);
            _chip.Visibility = Visibility.Collapsed;
            UpdateLanguageButton();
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
    }
}
