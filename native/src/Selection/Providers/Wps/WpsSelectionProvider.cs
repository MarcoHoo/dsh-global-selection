namespace DshScreenKit
{
    internal sealed class WpsSelectionProvider : ISelectionProvider
    {
        public SelectionResult Read(SelectionRequest request)
        {
            WpsCapture pane;
            // Recheck the tab in the child before even a WM_NCHITTEST.
            if (!WpsCapture.TryResolve(request.Frame, out pane) || pane == null || pane.Identity != request.Pane)
                return SelectionResult.Miss(SelectionStatus.Stale);
            var rejected = request.CheckGesture();
            if (rejected != null) return rejected;

            // ReadAsync validates the editor again on the COM or UIA thread.
            string value = pane.ReadAsync(request.Trigger, request.Down, request.Anchor,
                () => Native.GetForegroundWindow() == request.Frame).GetAwaiter().GetResult();
            if (!pane.IsCurrent()) return SelectionResult.Miss(SelectionStatus.Stale);
            if (value == null && pane.IsWriter && request.Trigger == CaptureTrigger.Hotkey)
                return UiaCapture.TryCapture(pane.Editor, pane.EditorPid, request.ProcessName, request.Anchor, request.Down, 0, true);
            return SelectionResult.FromText(value, "wps");
        }
    }
}
