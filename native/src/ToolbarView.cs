// ToolbarView.cs - selection actions and history, also available via the hotkey.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DshScreenKit
{
    internal enum ToolbarFeedback
    {
        None,
        Copied,
        CopyFailed
    }

    internal sealed class ToolbarView : UserControl
    {
        public const double ShadowMargin = 18;

        private readonly Border _pill;
        private readonly Border _divider;
        private readonly Border _divider2;
        private readonly DshButton _translateBtn;
        private readonly DshButton _copyBtn;
        private readonly DshButton _historyBtn;
        private Palette _palette;
        private ToolbarFeedback _feedback = ToolbarFeedback.None;

        public event EventHandler TranslateClicked;
        public event EventHandler CopyClicked;
        public event EventHandler HistoryClicked;

        public ToolbarView(Palette palette)
        {
            _palette = palette;
            FlowDirection = UiText.Direction;
            Focusable = false;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            _pill = new Border();
            _pill.Margin = new Thickness(ShadowMargin);
            _pill.CornerRadius = new CornerRadius(14);
            _pill.BorderThickness = new Thickness(1);
            _pill.Padding = new Thickness(6, 5, 6, 5);
            _pill.Effect = Ui.Shadow(palette);
            _pill.SnapsToDevicePixels = true;

            StackPanel sp = new StackPanel();
            sp.Orientation = Orientation.Horizontal;
            sp.VerticalAlignment = VerticalAlignment.Center;

            _translateBtn = new DshButton(palette, ButtonVariant.ToolbarAccent, UiText.T("translate"), Ui.IconSparkle, true, 15, 30, 9,
                new Thickness(9, 0, 10, 0), IconTone.Accent, false);
            System.Windows.Automation.AutomationProperties.SetName(_translateBtn, UiText.T("translate"));

            _divider = new Border();
            _divider.Width = 1;
            _divider.Height = 16;
            _divider.Margin = new Thickness(2, 0, 2, 0);
            _divider.VerticalAlignment = VerticalAlignment.Center;

            _copyBtn = new DshButton(palette, ButtonVariant.Toolbar, UiText.T("copy"), Ui.IconCopy, false, 15, 30, 9,
                new Thickness(9, 0, 11, 0), IconTone.MatchText, false);
            System.Windows.Automation.AutomationProperties.SetName(_copyBtn, UiText.T("copy"));

            _divider2 = new Border();
            _divider2.Width = 1;
            _divider2.Height = 16;
            _divider2.Margin = new Thickness(2, 0, 2, 0);
            _divider2.VerticalAlignment = VerticalAlignment.Center;

            _historyBtn = new DshButton(palette, ButtonVariant.Toolbar, UiText.T("history"), Ui.IconHistory, false, 15, 30, 9,
                new Thickness(9, 0, 11, 0), IconTone.MatchText, false);
            System.Windows.Automation.AutomationProperties.SetName(_historyBtn, UiText.T("history"));
            ToolTipService.SetToolTip(_historyBtn, UiText.T("viewLast"));

            _translateBtn.Click += delegate
            {
                EventHandler h = TranslateClicked;
                if (h != null) h(this, EventArgs.Empty);
            };
            _copyBtn.Click += delegate
            {
                EventHandler h = CopyClicked;
                if (h != null) h(this, EventArgs.Empty);
            };
            _historyBtn.Click += delegate
            {
                EventHandler h = HistoryClicked;
                if (h != null) h(this, EventArgs.Empty);
            };

            sp.Children.Add(_translateBtn);
            sp.Children.Add(_divider);
            sp.Children.Add(_copyBtn);
            sp.Children.Add(_divider2);
            sp.Children.Add(_historyBtn);
            _pill.Child = sp;
            Content = _pill;
            ApplyPalette(palette);
        }

        public Button TranslateButton { get { return _translateBtn; } }
        public Button CopyButton { get { return _copyBtn; } }
        public Button HistoryButton { get { return _historyBtn; } }
        public ToolbarFeedback Feedback { get { return _feedback; } }

        public void SetSelectionAvailable(bool available)
        {
            _translateBtn.IsEnabled = available;
            _copyBtn.IsEnabled = available;
        }

        public void ApplyPalette(Palette p)
        {
            _palette = p;
            _pill.Background = p.ToolbarBg;
            _pill.BorderBrush = p.ToolbarBorder;
            Ui.SetShadow(_pill, p);
            _divider.Background = p.ToolbarDivider;
            _divider2.Background = p.ToolbarDivider;
            _translateBtn.ApplyPalette(p);
            _copyBtn.ApplyPalette(p);
            _historyBtn.ApplyPalette(p);
            ApplyFeedbackVisual();
        }

        public void RefreshLanguage()
        {
            FlowDirection = UiText.Direction;
            _translateBtn.SetLabel(UiText.T("translate"), Ui.IconSparkle, true);
            _historyBtn.SetLabel(UiText.T("history"), Ui.IconHistory, false);
            System.Windows.Automation.AutomationProperties.SetName(_translateBtn, UiText.T("translate"));
            System.Windows.Automation.AutomationProperties.SetName(_copyBtn, UiText.T("copy"));
            System.Windows.Automation.AutomationProperties.SetName(_historyBtn, UiText.T("history"));
            ToolTipService.SetToolTip(_historyBtn, UiText.T("viewLast"));
            ApplyFeedbackVisual();
        }

        public void SetFeedback(ToolbarFeedback f)
        {
            _feedback = f;
            ApplyFeedbackVisual();
        }

        private void ApplyFeedbackVisual()
        {
            Palette p = _palette;
            if (_feedback == ToolbarFeedback.Copied)
            {
                _copyBtn.SetVariant(ButtonVariant.Toolbar);
                _copyBtn.SetTone(ButtonTone.Success);
                _copyBtn.SetLabel(UiText.T("copied"), Ui.IconCheck, false);
            }
            else if (_feedback == ToolbarFeedback.CopyFailed)
            {
                _copyBtn.SetVariant(ButtonVariant.Toolbar);
                _copyBtn.SetTone(ButtonTone.Error);
                _copyBtn.SetLabel(UiText.T("copyFailed"), Ui.IconError, false);
            }
            else
            {
                _copyBtn.SetVariant(ButtonVariant.Toolbar);
                _copyBtn.SetTone(ButtonTone.None);
                _copyBtn.SetLabel(UiText.T("copy"), Ui.IconCopy, false);
            }
        }
    }
}
