using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace DshScreenKit
{
    internal sealed partial class CardView
    {
        private Grid _footer;
        private Path _routeIcon;
        private TextBlock _routeText;
        private DshButton _copyBtn;
        private DshButton _actionBtn;

        private string _route = "";

        private bool _copyFeedbackActive;
        private ButtonVariant _copyBaseVariant = ButtonVariant.Primary;

        private void BuildFooter(Grid layout, Palette palette)
        {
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

            _copyBtn = new DshButton(palette, ButtonVariant.Primary, UiText.T("copyTranslation"), Ui.IconCopy, false, 14, 32, 9,
                new Thickness(13, 0, 13, 0), IconTone.MatchText, true);
            AutomationProperties.SetName(_copyBtn, UiText.T("copyTranslation"));
            _copyBtn.Click += delegate
            {
                EventHandler h = CopyRequested;
                if (h != null) h(this, EventArgs.Empty);
            };
            buttons.Children.Add(_copyBtn);

            _actionBtn = new DshButton(palette, ButtonVariant.Secondary, UiText.T("stop"), Ui.IconStop, true, 11, 32, 9,
                new Thickness(13, 0, 13, 0), IconTone.MatchText, true);
            _actionBtn.Margin = new Thickness(8, 0, 0, 0);
            AutomationProperties.SetName(_actionBtn, UiText.T("stop"));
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
        }

        public void ShowCopyFeedback(bool ok)
        {
            _copyTimer.Stop();
            _copyFeedbackActive = true;
            _copyBtn.SetVariant(ButtonVariant.Primary);
            _copyBtn.SetTone(ok ? ButtonTone.Success : ButtonTone.Error);
            if (ok) _copyBtn.SetLabel(UiText.T("copied"), Ui.IconCheck, false);
            else _copyBtn.SetLabel(UiText.T("copyFailed"), Ui.IconError, false);
            _copyTimer.Interval = ok ? TimeSpan.FromMilliseconds(1500) : TimeSpan.FromMilliseconds(1900);
            _copyTimer.Start();
        }

        public void ResetCopyFeedback()
        {
            try { _copyTimer.Stop(); } catch { }
            _copyFeedbackActive = false;
            _copyBtn.SetTone(ButtonTone.None);
            _copyBtn.SetLabel(UiText.T("copyTranslation"), Ui.IconCopy, false);
        }

        private void UpdateRoute()
        {
            _routeText.Text = _route.Length > 0 ? _route : "DeepSeek Harness";
            _routeText.ToolTip = _route.Length > 0 ? _route : null;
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
                    _copyBtn.SetLabel(UiText.T("copyTranslation"), Ui.IconCopy, false);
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
                _actionBtn.SetLabel(UiText.T("stop"), Ui.IconStop, true);
                AutomationProperties.SetName(_actionBtn, UiText.T("stop"));
            }
            else if (stopped || error)
            {
                _actionBtn.Visibility = Visibility.Visible;
                _actionBtn.IsEnabled = true;
                _actionBtn.SetVariant(ButtonVariant.Primary);
                _actionBtn.SetTone(ButtonTone.None);
                _actionBtn.SetLabel(UiText.T("retry"), Ui.IconRetry, false);
                AutomationProperties.SetName(_actionBtn, UiText.T("retry"));
            }
            else
            {
                _actionBtn.Visibility = Visibility.Collapsed;
            }
        }
    }
}
