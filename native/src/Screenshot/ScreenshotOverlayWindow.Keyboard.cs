using System.Windows.Input;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow
    {
        private bool _exporting;

        public void SetExporting(bool exporting)
        {
            _exporting = exporting;
            _root.IsHitTestVisible = !exporting;
            if (exporting) Cursor = Cursors.Wait;
            else UpdateHoverCursor(_drag.X, _drag.Y);
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_closing) return;
            if (_exporting)
            {
                e.Handled = true;
                if (e.Key == Key.Escape) RaiseCancel();
                return;
            }
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (_videoMode)
            {
                e.Handled = true;
                if (e.Key == Key.Escape) RaiseCancel();
                else if (!_recordPreparing && _recordPrompt == null && _drag.Kind == Gesture.None &&
                    (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down))
                    NudgeSelection(e.Key, ctrl, shift);
                return;
            }
            if (_textEditing)
            {
                if (ctrl && !shift && e.Key == Key.B) { e.Handled = true; ToggleTextBold(); return; }
                if (ctrl && !shift && e.Key == Key.I) { e.Handled = true; ToggleTextItalic(); return; }
                if (e.Key == Key.Escape) { e.Handled = true; CancelActiveText(); }
                else if (e.Key == Key.Enter && ctrl) { e.Handled = true; CommitActiveText(); }
                return;
            }
            if (e.Key == Key.Delete && ActiveAnnotation != null) { e.Handled = true; DeleteActiveAnnotation(); return; }
            if (e.Key == Key.Escape) { e.Handled = true; RaiseCancel(); return; }
            if (e.Key == Key.Enter) { if (_hasSelection) { e.Handled = true; RaiseCopy(); } return; }
            if (e.Key == Key.C && ctrl) { if (_hasSelection) { e.Handled = true; RaiseCopy(); } return; }
            if (e.Key == Key.S && ctrl) { if (_hasSelection) { e.Handled = true; RaiseSave(); } return; }
            if (e.Key == Key.T && ctrl) { if (_hasSelection) { e.Handled = true; RaisePin(); } return; }
            if (e.Key == Key.Z && ctrl && !shift) { Undo(); e.Handled = true; return; }
            if (e.Key == Key.Z && ctrl && shift) { ClearAllAnnotations(); e.Handled = true; return; }
            if (e.Key == Key.Y && ctrl) { Redo(); e.Handled = true; return; }
            if (e.Key == Key.D1 || e.Key == Key.OemOpenBrackets) { CycleWidth(-1); e.Handled = true; return; }
            if (e.Key == Key.D2 || e.Key == Key.OemCloseBrackets) { CycleWidth(1); e.Handled = true; return; }
            if ((e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down) && _hasSelection)
            {
                NudgeSelection(e.Key, ctrl, shift);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Tab) { if (ToggleVariant()) e.Handled = true; return; }            if (!ctrl && !shift)
            {
                if (e.Key == Key.R) { SetTool(ScreenshotTool.Rectangle); e.Handled = true; }
                else if (e.Key == Key.A) { SetTool(ScreenshotTool.Arrow); e.Handled = true; }
                else if (e.Key == Key.B) { SetTool(ScreenshotTool.Pencil); e.Handled = true; }
                else if (e.Key == Key.T) { SetTool(ScreenshotTool.Text); e.Handled = true; }
                else if (e.Key == Key.M) { ActivateToolGroup("mosaic"); e.Handled = true; }
                else if (e.Key == Key.E) { ActivateToolGroup("eraser"); e.Handled = true; }
            }
        }
    }
}
