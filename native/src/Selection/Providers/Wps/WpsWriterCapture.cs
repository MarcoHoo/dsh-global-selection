// WPS Writer. Read only the target pane's selection, never the active COM application.
using System;

namespace DshScreenKit
{
    internal static class WpsWriterCapture
    {
        private const int NormalTextSelection = 2; // wdSelectionNormal

        internal static IntPtr DocumentOf(IntPtr pane)
        {
            for (int depth = 0; depth < 8; depth++)
            {
                pane = Native.GetAncestor(pane, Native.GA_PARENT);
                if (pane == IntPtr.Zero) break;
                if (Native.ClassNameOf(pane) == "_WwB") return pane;
            }
            return IntPtr.Zero;
        }

        internal static string ReadSelection(IntPtr pane, IntPtr document, CaptureTrigger trigger = CaptureTrigger.Hotkey,
            Native.POINT down = default(Native.POINT), Native.POINT up = default(Native.POINT))
        {
            if (pane == IntPtr.Zero || document == IntPtr.Zero || DocumentOf(pane) != document) return "";
            using (var refs = new WpsCapture.Objects())
            {
                dynamic window = refs.Keep(WpsCapture.GetWindow(pane));
                if (window == null) return null;
                if ((int)window.Hwnd != document.ToInt32()) return "";
                dynamic selection = refs.Keep((object)window.Selection);
                // Selection.Text may give the next character for a caret. Skip
                // whole cells, rows, columns, shapes and block selections too.
                if (selection == null || (int)selection.Type != NormalTextSelection) return "";
                dynamic range = refs.Keep((object)selection.Range);
                int start = range.Start, end = range.End;
                if (end <= start) return "";
                if (trigger != CaptureTrigger.Hotkey)
                {
                    int story = range.StoryType;
                    if (!Hit(refs, (object)window, up, story, start, end)) return "";
                    if (trigger == CaptureTrigger.Drag && !Hit(refs, (object)window, down, story, start, end)) return "";
                }
                string text = (string)range.Text ?? "";
                if ((int)selection.Start != start || (int)selection.End != end) return "";
                if (text.Length > SelectionResult.MaxTextChars) text = text.Substring(0, SelectionResult.MaxTextChars);
                return ClipboardReader.NormalizeText(text.Replace("\a", ""));
            }
        }

        private static bool Hit(WpsCapture.Objects refs, object instance, Native.POINT point, int story, int start, int end)
        {
            dynamic window = instance;
            dynamic hit = refs.Keep((object)window.RangeFromPoint(point.X, point.Y));
            if (hit == null || (int)hit.StoryType != story) return false;
            // RangeFromPoint rounds to a character boundary. The mouse-up
            // position can be on the insertion point immediately after the text.
            int pos = hit.Start;
            return pos >= start - 1 && pos <= end + 1;
        }
    }
}
