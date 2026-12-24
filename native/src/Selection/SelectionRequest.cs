using System;

namespace DshScreenKit
{
    internal sealed class SelectionRequest
    {
        internal IntPtr Frame;
        internal uint Pid;
        internal string ProcessName;
        // Local metadata. The child checks the live class again.
        internal string WindowClass = "";
        internal Native.POINT Anchor, Down;
        internal IntPtr DownWindow;
        internal bool InsideFrame = true;
        internal CaptureTrigger Trigger;
        internal string Pane = "";
        internal int Geometry { get { return Trigger == CaptureTrigger.Hotkey ? 0 : Trigger == CaptureTrigger.Click ? 1 : 2; } }

        internal static SelectionRequest Foreground(Native.POINT anchor, CaptureTrigger trigger,
            Native.POINT down, IntPtr downWindow)
        {
            IntPtr frame = Native.GetForegroundWindow();
            uint pid = frame == IntPtr.Zero ? 0 : Native.PidOfWindow(frame);
            return new SelectionRequest {
                Frame = frame, Pid = pid, ProcessName = pid == 0 ? "" : Native.ProcessNameOfPid(pid),
                WindowClass = frame == IntPtr.Zero ? "" : Native.ClassNameOf(frame),
                Anchor = anchor, Trigger = trigger, DownWindow = downWindow,
                Down = trigger == CaptureTrigger.Drag ? down : anchor,
                InsideFrame = trigger == CaptureTrigger.Hotkey ||
                    (frame != IntPtr.Zero && Native.GetWindowRectSafe(frame).Contains(anchor.X, anchor.Y))
            };
        }

        internal static SelectionResult CheckHit(int hit)
        {
            if (hit == int.MinValue) return SelectionResult.Miss(SelectionStatus.ProviderError, "hit-test-failed");
            if (hit >= 2 && hit <= 21) return SelectionResult.Miss(SelectionStatus.Blocked, "non-client");
            return null;
        }

        internal SelectionResult CheckGesture()
        {
            if (Geometry != 0)
            {
                IntPtr window = Native.WindowFromPoint(Down);
                if (window == IntPtr.Zero || Native.RootWindow(window) != Frame)
                    return SelectionResult.Miss(SelectionStatus.Stale);
                // The render widget is a dedicated, borderless content child.
                // Asking its busy UI thread to hit-test again can time out
                // during a repaint even when UIA has a valid selection.
                bool content = AppRules.IsChromiumFrame(WindowClass) && window != Frame &&
                    Native.ClassNameOf(window) == "Chrome_RenderWidgetHostHWND" &&
                    Native.PidOfWindow(window) == Pid && Native.IsChild(Frame, window) &&
                    Native.GetWindowRectSafe(window).Contains(Down.X, Down.Y);
                if (!content)
                {
                    var rejected = CheckHit(Native.HitTestAt(window, Down));
                    if (rejected != null) return rejected;
                }
            }
            return IsForeground() ? null : SelectionResult.Miss(SelectionStatus.Stale);
        }

        internal bool IsForeground()
        {
            return Frame != IntPtr.Zero && Pid != 0 && Native.GetForegroundWindow() == Frame &&
                Native.PidOfWindow(Frame) == Pid && !string.IsNullOrEmpty(ProcessName) &&
                string.Equals(Native.ProcessNameOfPid(Pid), ProcessName, StringComparison.OrdinalIgnoreCase);
        }
    }
}
