// Local WPS Presentation exposes a DocumentWindow on the slide's mdiClass.
// A previous window can retain a text selection even while it is inactive.
using System;

namespace DshScreenKit
{
    internal static class WpsPresentationCapture
    {
        private const int SlidePane = 1; // ppViewSlide
        private const int TextSelection = 3; // ppSelectionText

        internal static string ReadSelection(IntPtr editor, CaptureTrigger trigger, Native.POINT down, Native.POINT up)
        {
            if (Native.ClassNameOf(editor) != "mdiClass" || !Native.IsWindowVisible(editor)) return "";
            using (var refs = new WpsCapture.Objects())
            {
                dynamic window = refs.Keep(WpsCapture.GetWindow(editor));
                if (window == null || (int)window.Active == 0) return "";
                int slide = CurrentSlide(refs, (object)window);
                if (slide <= 0) return "";
                dynamic range = SelectedRange(refs, (object)window);
                if (range == null) return "";
                int start = range.Start, length = range.Length;
                if (start < 1 || length <= 0 || length > SelectionResult.MaxTextChars) return "";
                int shape = ShapeId(refs, (object)range);
                if (trigger != CaptureTrigger.Hotkey &&
                    !MatchesGesture(refs, (object)window, (object)range, shape, trigger, down, up, editor)) return "";

                string text = (string)range.Text;
                if (string.IsNullOrEmpty(text) || text.Length > SelectionResult.MaxTextChars) return "";
                if ((int)window.Active == 0 || CurrentSlide(refs, (object)window) != slide) return "";
                dynamic current = SelectedRange(refs, (object)window);
                if (current == null || (int)current.Start != start || (int)current.Length != length ||
                    ShapeId(refs, (object)current) != shape) return "";
                // WPS separates paragraphs with CR and soft line breaks with VT.
                return ClipboardReader.NormalizeText(text.Replace('\v', '\n'));
            }
        }

        private static int CurrentSlide(WpsCapture.Objects refs, dynamic window)
        {
            dynamic pane = refs.Keep((object)window.ActivePane);
            if (pane == null || (int)pane.ViewType != SlidePane) return 0;
            dynamic view = refs.Keep((object)window.View);
            dynamic slide = refs.Keep((object)view.Slide);
            return (int)slide.SlideID;
        }

        private static object SelectedRange(WpsCapture.Objects refs, dynamic window)
        {
            dynamic selection = refs.Keep((object)window.Selection);
            if (selection == null || (int)selection.Type != TextSelection) return null;
            return refs.Keep((object)selection.TextRange);
        }

        private static int ShapeId(WpsCapture.Objects refs, dynamic range)
        {
            dynamic frame = refs.Keep((object)range.Parent);
            dynamic shape = refs.Keep((object)frame.Parent);
            return (int)shape.Id;
        }

        private static bool MatchesGesture(WpsCapture.Objects refs, dynamic window, dynamic range, int shape,
            CaptureTrigger trigger, Native.POINT down, Native.POINT up, IntPtr editor)
        {
            // A mouse gesture can target another shape or the slide sorter in
            // the same HWND. Compare the hit and the selected glyphs in pixels.
            Native.POINT origin = trigger == CaptureTrigger.Drag ? down : up;
            dynamic hit = refs.Keep((object)window.RangeFromPoint(origin.X, origin.Y));
            if (hit == null || (int)hit.Id != shape) return false;
            float x = range.BoundLeft, y = range.BoundTop;
            int left = window.PointsToScreenPixelsX(x), top = window.PointsToScreenPixelsY(y);
            int right = window.PointsToScreenPixelsX(x + (float)range.BoundWidth);
            int bottom = window.PointsToScreenPixelsY(y + (float)range.BoundHeight);
            int pad = (int)Native.DpiForWindowSafe(editor) / 12;
            var bounds = new Native.RECT { Left = left - pad, Top = top - pad, Right = right + pad, Bottom = bottom + pad };
            return bounds.Contains(origin.X, origin.Y) && bounds.Contains(up.X, up.Y);
        }
    }
}
