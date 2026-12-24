using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Automation;

namespace DshScreenKit
{
    internal sealed class UiaSelectionProvider : ISelectionProvider
    {
        public SelectionResult Read(SelectionRequest request)
        {
            var rejected = request.CheckGesture();
            if (rejected != null) return rejected;
            return UiaCapture.TryCapture(request.Frame, request.Pid, request.ProcessName,
                request.Anchor, request.Down, request.Geometry, chromium: AppRules.IsChromiumFrame(request.WindowClass));
        }
    }

    internal static class UiaCapture
    {
        private const int MaxTextChars = SelectionResult.MaxTextChars;
        private const int SearchBudgetMs = 900;

        // Editors embedded in Chromium can put the Document ten or more
        // parents above the focused control. Only walk the two direct paths.
        internal static int ParentLimit(bool chromium, bool fromPoint)
        {
            return chromium ? 24 : fromPoint ? 6 : 3;
        }

        // Reaching a voluntary traversal limit is a soft miss. An individual
        // provider timeout or an unresponsive worker still trips protection.
        private static SelectionResult SearchLimit()
        {
            return SelectionResult.Miss(SelectionStatus.Busy, "uia-search-limit");
        }

        internal static bool IsTimeout(Exception ex)
        {
            return ex is TimeoutException || ex.HResult == unchecked((int)0x80131505)
                || ex.HResult == unchecked((int)0x800705B4) || ex.HResult == unchecked((int)0x8001011F);
        }

        // One bounded pass. Never enumerate a provider's entire accessibility tree.
        // Geometry 0 = manual, 1 = click, 2 = drag.
        public static SelectionResult TryCapture(IntPtr targetHwnd, uint targetPid, string targetProcName, Native.POINT anchor,
            Native.POINT downPoint, int geometry, bool windowOnly = false, bool chromium = false)
        {
            if (targetHwnd == IntPtr.Zero || targetPid == 0 ||
                (!windowOnly && AppRules.IsWpsProcess(targetProcName))) return SelectionResult.Miss(SelectionStatus.Blocked);
            SelectionResult result;
            var timer = Stopwatch.StartNew();
            try
            {
                var walker = TreeWalker.RawViewWalker;
                if (!windowOnly && Native.GetForegroundWindow() == targetHwnd)
                {
                    if (Probe(AutomationElement.FocusedElement, "focused", targetHwnd, targetPid, targetProcName,
                        geometry, anchor, downPoint, out result, ParentLimit(chromium, false), timer)) return result;
                    // In Chromium the text node under the pointer often has a
                    // Document ancestor while keyboard focus stays on the frame.
                    if (Native.GetForegroundWindow() != targetHwnd) return SelectionResult.Miss(SelectionStatus.Stale);
                    if (timer.ElapsedMilliseconds > SearchBudgetMs) return SearchLimit();
                    if (Native.RootWindowAt(downPoint.X, downPoint.Y) == targetHwnd &&
                        Probe(AutomationElement.FromPoint(new Point(downPoint.X, downPoint.Y)), "point",
                            targetHwnd, targetPid, targetProcName, geometry, anchor, downPoint, out result,
                            ParentLimit(chromium, true), timer)) return result;
                }

                if (timer.ElapsedMilliseconds > SearchBudgetMs) return SearchLimit();
                var root = AutomationElement.FromHandle(targetHwnd);
                if (root == null || (uint)root.Current.ProcessId != targetPid) return SelectionResult.Miss(SelectionStatus.Stale);
                if (Probe(root, "window", targetHwnd, targetPid, targetProcName, geometry, anchor, downPoint, out result, 0, timer))
                    return result;
                // Direct child edit controls only. A result count limit on
                // FindAll would still make the provider visit every descendant.
                var item = walker.GetFirstChild(root);
                for (int i = 0; item != null && i < 6; i++)
                {
                    if (Probe(item, "child", targetHwnd, targetPid, targetProcName, geometry, anchor, downPoint, out result, 0, timer))
                        return result;
                    if (i < 5) item = walker.GetNextSibling(item);
                }
                return SelectionResult.Miss(SelectionStatus.Unsupported);
            }
            catch (Exception ex)
            {
                return SelectionResult.Miss(IsTimeout(ex) ? SelectionStatus.Timeout : SelectionStatus.ProviderError);
            }
        }

        internal static bool Probe(AutomationElement element, string route, IntPtr frame, uint pid, string process,
            int geometry, Native.POINT anchor, Native.POINT down, out SelectionResult result, int parents, Stopwatch timer)
        {
            result = null;
            for (int i = 0; element != null && i <= parents; i++)
            {
                if (timer.ElapsedMilliseconds > SearchBudgetMs)
                {
                    result = SearchLimit();
                    return true;
                }
                int owner = element.Current.ProcessId;
                if (owner <= 0 || ((uint)owner != pid &&
                    !string.Equals(Native.ProcessNameOfPid((uint)owner), process, StringComparison.OrdinalIgnoreCase))) break;
                var handle = new IntPtr(element.Current.NativeWindowHandle);
                if (handle != IntPtr.Zero && handle != frame && !Native.IsChild(frame, handle)) break;
                if (element.Current.IsPassword)
                {
                    result = SelectionResult.Miss(SelectionStatus.Blocked, "password");
                    return true;
                }
                var rects = geometry == 0 ? null : new List<Rect>();
                bool known;
                string text = SelectionFromOne(element, geometry != 0, rects, out known);
                if (text.Length != 0 || known)
                {
                    string path = route + (i == 0 ? "" : "+ancestor" + i);
                    result = IsStaleForGeometry(geometry, anchor, down, rects)
                        ? SelectionResult.Miss(SelectionStatus.Stale, path)
                        : SelectionResult.FromText(text, path);
                    return true;
                }
                if (i == parents || handle == frame) break;
                element = TreeWalker.RawViewWalker.GetParent(element);
            }
            return false;
        }

        // WPS mirrors the in-cell selection in its formula bar. Query exactly
        // this element: a caret or absent TextPattern must never fall through
        // to other text controls, the full formula or the stored cell value.
        internal static string ReadDirectSelection(IntPtr hwnd, uint pid)
        {
            AutomationElement element = AutomationElement.FromHandle(hwnd);
            if (element == null || (uint)element.Current.ProcessId != pid) return "";
            bool known;
            return SelectionFromOne(element, false, null, out known);
        }

        private static string SelectionFromOne(AutomationElement el, bool wantRects, List<Rect> rects, out bool known)
        {
            known = false;
            object patternObj;
            if (!el.TryGetCurrentPattern(TextPattern.Pattern, out patternObj)) return "";
            var tp = patternObj as TextPattern;
            if (tp == null) return "";
            var ranges = tp.GetSelection();
            if (!wantRects && ranges != null && (ranges.Length > 0 || tp.SupportedTextSelection != SupportedTextSelection.None))
                known = true;
            if (ranges == null || ranges.Length == 0) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < Math.Min(ranges.Length, 32) && sb.Length < MaxTextChars; i++)
            {
                var range = ranges[i];
                if (range == null) continue;
                string text = range.GetText(MaxTextChars - sb.Length);
                if (!string.IsNullOrEmpty(text)) sb.Append(text, 0, Math.Min(text.Length, MaxTextChars - sb.Length));
                if (!wantRects || rects == null || rects.Count >= 512) continue;
                var bounds = range.GetBoundingRectangles();
                if (bounds == null) continue;
                for (int k = 0; k < Math.Min(bounds.Length, 512) && rects.Count < 512; k++)
                {
                    Rect r = bounds[k];
                    if (r.IsEmpty || r.Width <= 0 || r.Height <= 0) continue;
                    if (double.IsNaN(r.X) || double.IsNaN(r.Y) || double.IsInfinity(r.X) || double.IsInfinity(r.Y)) continue;
                    rects.Add(r);
                }
            }
            return sb.Length == 0 ? "" : ClipboardReader.NormalizeText(sb.ToString());
        }

        private static bool NearAny(Native.POINT pt, List<Rect> rects, double margin)
        {
            for (int i = 0; i < rects.Count; i++)
            {
                Rect r = rects[i];
                if (pt.X >= r.Left - margin && pt.X <= r.Right + margin
                    && pt.Y >= r.Top - margin && pt.Y <= r.Bottom + margin)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsStaleForGeometry(int geometry, Native.POINT anchor, Native.POINT downPoint, List<Rect> rects)
        {
            if (geometry == 0) return false;
            if (rects == null || rects.Count == 0) return false; // provider gave no geometry; trust the text
            if (geometry == 1) return !NearAny(anchor, rects, 44.0); // physical px (~29 DIP at 150%)
            if (geometry == 2)
            {
                // Real-input finding: starting a drag a little past the end of a line (or before
                // its first glyph) still selects the line, so the mouse-down X may be far from
                // the glyph rectangles. Window chrome (title bar, scrollbar, borders) is already
                // rejected via WM_NCHITTEST, so require only vertical proximity to a selected line.
                // A drag that starts on an unrelated blank area far above/below the selection
                // (e.g. an old selection left in the control) is still rejected.
                for (int i = 0; i < rects.Count; i++)
                {
                    Rect r = rects[i];
                    if (downPoint.Y >= r.Top - 36.0 && downPoint.Y <= r.Bottom + 36.0) return false;
                }
                return true;
            }
            return false;
        }
    }
}
