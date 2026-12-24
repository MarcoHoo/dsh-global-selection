using System.Windows.Automation;
using System.Windows.Controls;

namespace DshScreenKit
{
    internal sealed partial class CardView
    {
        private void ApplyTextDirection()
        {
            // Only the chrome changes direction. Keep source, translation and
            // physical drag handles independent of the interface language.
            foreach (TextBlock label in new[] { _title, _langLabel, _chipText, _sourceLabel,
                _sourceCount, _loadingText, _errorText, _stoppedText,
                _historyEmptyMainTitle, _historyEmptyMainHint })
                label.FlowDirection = UiText.Direction;
            _sidebar.ApplyDirection();
            _copyBtn.FlowDirection = _actionBtn.FlowDirection = UiText.Direction;
        }

        public void RefreshLanguage()
        {
            CloseLanguageMenu();
            ApplyTextDirection();
            _title.Text = UiText.T("translate");
            _title.ToolTip = UiText.T("moveWindow");
            _sourceLabel.Text = UiText.T("source");
            _sourceGrip.ToolTip = UiText.T("resizeSource");
            _resizeGrip.ToolTip = UiText.T("resizeWindow");
            _closeBtn.ToolTip = UiText.Shortcut("close", "Esc");
            AutomationProperties.SetName(_langButton, UiText.T("targetLabel"));
            AutomationProperties.SetName(_copyBtn, UiText.T("copyTranslation"));
            AutomationProperties.SetName(_closeBtn, UiText.T("close"));
            AutomationProperties.SetName(_sourceGrip, UiText.T("resizeSource"));
            AutomationProperties.SetHelpText(_sourceGrip, UiText.T("resizeSource"));
            AutomationProperties.SetName(_resizeGrip, UiText.T("resizeWindow"));

            _loadingText.Text = UiText.T("translating");
            _stoppedText.Text = UiText.T("stopped");
            _historyEmptyMainTitle.Text = UiText.T("noHistory");
            _historyEmptyMainHint.Text = UiText.T("historyHint");
            if (_state == CardState.Error)
            {
                SetChip(UiText.T("failed"), ChipTone.Error);
                if (!string.IsNullOrEmpty(_errorKey)) _errorText.Text = UiText.T(_errorKey);
            }
            else if (_state == CardState.Stopped) SetChip(UiText.T("stopped"), ChipTone.Neutral);
            else if (_state == CardState.Empty) SetChip(UiText.T("translationHistory"), ChipTone.Neutral);
            else UpdateActiveChip();
            ResetCopyFeedback();
            UpdateSourceCount();
            UpdateLanguageButton();
            UpdateFooter();

            _sidebar.RefreshLanguage();

        }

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

            _historyEmptyMainIcon.Stroke = p.TextMuted;
            _historyEmptyMainTitle.Foreground = p.TextSecondary;
            _historyEmptyMainHint.Foreground = p.TextMuted;

            ApplyChipVisual();
            Resources["ScrollThumbBrush"] = p.ScrollThumb;
            Resources["ScrollThumbHoverBrush"] = p.ScrollThumbHover;

            _sidebar.ApplyPalette(p);
        }
    }
}
