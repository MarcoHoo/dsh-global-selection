// Capture.cs - UI Automation TextPattern selection capture + app classification rules.
// All production UIA calls run in the supervised selection process.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace DshScreenKit
{
    internal sealed class UiaCaptureResult
    {
        public string Text = "";
        // A supported TextPattern can positively report an empty selection.
        // In that case asking the app to copy can produce unrelated text.
        public bool SelectionKnown;
        public bool Stale;
        public string Path = "";
        public long ElapsedMs;
    }

    internal static class AppRules
    {
        public static string DshExeName = "";

        // Ctrl+C fallback is never sent to these processes / window classes: Ctrl+C means
        // SIGINT or another destructive action there. (UIA capture is still allowed.)
        private static readonly HashSet<string> TerminalProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "windowsterminal", "wt", "conhost", "openconsole", "cmd", "powershell", "pwsh",
            "mintty", "bash", "wsl", "wslhost", "wslrelay", "alacritty", "wezterm", "wezterm-gui",
            "tabby", "hyper", "terminus", "kitty", "putty", "mobaxterm", "securecrt", "finalshell",
            "xshell", "conemu", "conemuc", "cmder", "fluentterminal", "rio", "ghostty", "warp",
            "code", "cursor", "windsurf", "kiro", "positron"
        };

        private static readonly HashSet<string> TerminalClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS", "mintty", "VirtualConsoleClass",
            "org.wezfurlong.wezterm", "Alacritty", "PuTTY", "PuTTYConfigBox", "VcXsrv"
        };

        // WPS Spreadsheets can use either the shared wps frame or its own et window.
        // Replacing its clipboard cancels copy mode even if the text is restored.
        private static readonly HashSet<string> WpsProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wps", "et", "wpp", "wpspdf", "wpsoffice", "kwps", "ket", "kwpp"
        };

        // Clicks on these shell surfaces must never be treated as double/triple-click text
        // selections (tray icon, taskbar, desktop, start menu, lock screen).
        private static readonly HashSet<string> ShellProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "lockapp", "logonui", "startmenuexperiencehost", "searchhost", "searchapp",
            "shellexperiencehost", "textinputhost"
        };

        private static readonly HashSet<string> ShellClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "MultitaskingViewFrame",
            "TaskListThumbnailWnd", "ForegroundStaging",
            "NativeHWNDHost", "Xaml_WindowedPopupClass", "NotifyIconOverflowWindow",
            "TopLevelWindowForOverflowXamlIsland"
        };

        public static bool IsLockOrLogon(string procName)
        {
            return string.Equals(procName, "LockApp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "LogonUI", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "Winlogon", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsWpsProcess(string procName)
        {
            return WpsProcs.Contains(procName);
        }

        internal static string[] WpsMembers()
        {
            var names = new string[WpsProcs.Count];
            WpsProcs.CopyTo(names);
            Array.Sort(names, StringComparer.Ordinal);
            return names;
        }

        public static bool IsWpsWriter(string procName)
        {
            return string.Equals(procName, "wps", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "kwps", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "wpsoffice", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsWpsSpreadsheet(string procName)
        {
            return string.Equals(procName, "et", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "ket", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "wps", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "wpsoffice", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsWpsPresentation(string procName)
        {
            return string.Equals(procName, "wpp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "kwpp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "wps", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "wpsoffice", StringComparison.OrdinalIgnoreCase);
        }

        public static bool CanUseClipboardFallback(CaptureTrigger trigger, string procName, string className)
        {
            return trigger == CaptureTrigger.Hotkey
                && !string.IsNullOrEmpty(procName) && !IsWpsProcess(procName)
                && !TerminalProcs.Contains(procName) && !TerminalClasses.Contains(className)
                && !string.Equals(procName, PluginIdentity.Id, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsShellSurfaceForClicks(string procName, string className)
        {
            if (!string.IsNullOrEmpty(className) && ShellClasses.Contains(className)) return true;
            if (!string.IsNullOrEmpty(procName) && ShellProcs.Contains(procName)) return true;
            return IsLockOrLogon(procName);
        }

        public static bool IsDshProcess(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return false;
            if (string.Equals(procName, "DeepSeek Harness", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(procName, "DeepSeekHarness", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(procName, "deepseek-harness", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(procName, "dsh", StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(DshExeName) && string.Equals(procName, DshExeName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool IsChromiumLike(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return false;
            string p = procName.ToLowerInvariant();
            if (p == "chrome" || p == "msedge" || p == "brave" || p == "chromium" || p == "vivaldi" || p == "opera"
                || p == "opera_gx" || p == "arc" || p == "360chromex" || p == "360chrome" || p == "360se" || p == "360ee"
                || p == "qqbrowser" || p == "quark") return true;
            return false;
        }
    }

    internal static class UiaCapture
    {
        internal const int MaxTextChars = 200000;

        internal static bool IsTimeout(Exception ex)
        {
            return ex is TimeoutException || ex.HResult == unchecked((int)0x80131505)
                || ex.HResult == unchecked((int)0x800705B4) || ex.HResult == unchecked((int)0x8001011F);
        }

        // One bounded pass. Never enumerate a provider's entire accessibility tree.
        // Geometry 0 = manual, 1 = click, 2 = drag.
        public static UiaCaptureResult TryCapture(IntPtr targetHwnd, uint targetPid, string targetProcName, Native.POINT anchor,
            Native.POINT downPoint, int geometry, bool windowOnly = false)
        {
            if (targetHwnd == IntPtr.Zero || targetPid == 0 ||
                (!windowOnly && AppRules.IsWpsProcess(targetProcName))) return SelectionWorker.Miss("excluded");
            var result = new UiaCaptureResult { Path = "no-selection" };
            var timer = Stopwatch.StartNew();
            try
            {
                var walker = TreeWalker.RawViewWalker;
                if (!windowOnly && Native.GetForegroundWindow() == targetHwnd)
                {
                    if (Probe(AutomationElement.FocusedElement, "focused", targetHwnd, targetPid, targetProcName,
                        geometry, anchor, downPoint, result, 3)) return result;
                    // In Chromium the text node under the pointer often has a
                    // Document ancestor while keyboard focus stays on the frame.
                    if (Native.GetForegroundWindow() != targetHwnd) return SelectionWorker.Miss("stale");
                    if (Native.RootWindowAt(downPoint.X, downPoint.Y) == targetHwnd &&
                        Probe(AutomationElement.FromPoint(new Point(downPoint.X, downPoint.Y)), "point",
                            targetHwnd, targetPid, targetProcName, geometry, anchor, downPoint, result, 6)) return result;
                }

                var root = AutomationElement.FromHandle(targetHwnd);
                if (root == null || (uint)root.Current.ProcessId != targetPid) return SelectionWorker.Miss("stale");
                if (Probe(root, "window", targetHwnd, targetPid, targetProcName, geometry, anchor, downPoint, result, 0))
                    return result;
                // Direct child edit controls only. A result count limit on
                // FindAll would still make the provider visit every descendant.
                var item = walker.GetFirstChild(root);
                for (int i = 0; item != null && i < 6; i++)
                {
                    if (timer.ElapsedMilliseconds > 900) return SelectionWorker.Miss("timeout");
                    if (Probe(item, "child", targetHwnd, targetPid, targetProcName, geometry, anchor, downPoint, result, 0))
                        return result;
                    if (i < 5) item = walker.GetNextSibling(item);
                }
            }
            catch (Exception ex)
            {
                return SelectionWorker.Miss(IsTimeout(ex) ? "timeout" : "provider-error");
            }
            finally { result.ElapsedMs = timer.ElapsedMilliseconds; }
            return result;
        }

        private static bool Probe(AutomationElement element, string route, IntPtr frame, uint pid, string process,
            int geometry, Native.POINT anchor, Native.POINT down, UiaCaptureResult result, int parents)
        {
            for (int i = 0; element != null && i <= parents; i++)
            {
                int owner = element.Current.ProcessId;
                if (owner <= 0 || ((uint)owner != pid &&
                    !string.Equals(Native.ProcessNameOfPid((uint)owner), process, StringComparison.OrdinalIgnoreCase))) break;
                var handle = new IntPtr(element.Current.NativeWindowHandle);
                if (handle != IntPtr.Zero && handle != frame && !Native.IsChild(frame, handle)) break;
                if (element.Current.IsPassword)
                {
                    result.SelectionKnown = true;
                    result.Path = "password";
                    return true;
                }
                var rects = geometry == 0 ? null : new List<Rect>();
                string text = SelectionFromOne(element, geometry != 0, rects, result);
                if (text.Length != 0 || result.SelectionKnown)
                {
                    result.Text = text;
                    result.Path = route + (i == 0 ? "" : "+ancestor" + i);
                    result.Stale = IsStaleForGeometry(geometry, anchor, down, rects);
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
            return SelectionFromOne(element, false, null, new UiaCaptureResult());
        }

        private static string SelectionFromOne(AutomationElement el, bool wantRects, List<Rect> rects, UiaCaptureResult result)
        {
            object patternObj;
            if (!el.TryGetCurrentPattern(TextPattern.Pattern, out patternObj)) return "";
            var tp = patternObj as TextPattern;
            if (tp == null) return "";
            var ranges = tp.GetSelection();
            if (!wantRects && ranges != null && (ranges.Length > 0 || tp.SupportedTextSelection != SupportedTextSelection.None))
                result.SelectionKnown = true;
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
            return sb.Length == 0 ? "" : ClipboardService.NormalizeText(sb.ToString());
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
