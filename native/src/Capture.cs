// Capture.cs - UI Automation TextPattern selection capture + app classification rules.
// Runs on a short-lived worker thread with a hard timeout from SelectionController.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace DshScreenKit
{
    internal sealed class UiaCaptureResult
    {
        public string Text = "";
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
            "wps", "et", "wpp", "wpspdf", "wpsoffice"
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

        /// <summary>Chromium browsers lazily enable renderer accessibility; UIA needs a short retry window.</summary>
        public static bool IsChromiumLike(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return false;
            string p = procName.ToLowerInvariant();
            if (p == "chrome" || p == "msedge" || p == "brave" || p == "chromium" || p == "vivaldi" || p == "opera"
                || p == "opera_gx" || p == "arc" || p == "360chromex" || p == "360chrome" || p == "360se" || p == "360ee"
                || p == "qqbrowser" || p == "quark") return true;
            return p.Contains("chrome") || p.Contains("msedge") || p.Contains("chromium") || p.Contains("brave")
                || p.Contains("vivaldi") || p.Contains("opera") || p.Contains("360") || p.Contains("qqbrowser");
        }
    }

    internal static class UiaCapture
    {
        private const int MaxTextChars = 200000;

        /// <summary>Warm up the UIA client on a background thread so the first real selection is fast.</summary>
        public static void Prewarm()
        {
            try
            {
                Thread th = new Thread(delegate()
                {
                    try
                    {
                        AutomationElement fe = AutomationElement.FocusedElement;
                        if (fe != null) { try { object p; fe.TryGetCurrentPattern(TextPattern.Pattern, out p); } catch { } }
                    }
                    catch { }
                });
                th.IsBackground = true;
                th.Name = "uia-prewarm";
                th.Start();
            }
            catch { }
        }

        /// <summary>
        /// Read the current selection of targetHwnd using UI Automation TextPattern.
        /// Never joins the full document: only TextPatternRange.GetText(-1) for selected ranges.
        /// geometry: 0 = no mouse sanity check (hotkey), 1 = click trigger (anchor must be near
        /// the selected glyphs), 2 = drag trigger (the mouse-down point must be on the same
        /// visual line(s) as the selected glyphs, i.e. its Y is within the line band expanded
        /// by 36px; X is intentionally not constrained because dragging from whitespace before
        /// or after the glyphs on a line is a legitimate way to select that text).
        /// </summary>
        public static UiaCaptureResult TryCapture(IntPtr targetHwnd, uint targetPid, string targetProcName, Native.POINT anchor,
            Native.POINT downPoint, int geometry)
        {
            UiaCaptureResult res = new UiaCaptureResult();
            Stopwatch sw = Stopwatch.StartNew();
            bool wantRects = geometry != 0;
            try
            {
                // ---- route 1: focused element, accepted only when it belongs to the target app ----
                AutomationElement focused = null;
                try { focused = AutomationElement.FocusedElement; } catch { }
                if (focused != null)
                {
                    int fpid = -1;
                    try { fpid = focused.Current.ProcessId; } catch { }
                    bool sameApp = fpid > 0 && (uint)fpid == targetPid;
                    if (!sameApp && fpid > 0)
                    {
                        string fp = Native.ProcessNameOfPid((uint)fpid);
                        if (!string.IsNullOrEmpty(fp) && string.Equals(fp, targetProcName, StringComparison.OrdinalIgnoreCase)) sameApp = true;
                    }
                    if (sameApp)
                    {
                        List<Rect> rects = wantRects ? new List<Rect>() : null;
                        string path;
                        string t = SelectionFrom(focused, wantRects, 2, rects, sw, out path);
                        if (t.Length > 0)
                        {
                            res.Text = t;
                            res.Path = "focused" + path;
                            res.Stale = IsStaleForGeometry(geometry, anchor, downPoint, rects);
                            res.ElapsedMs = sw.ElapsedMilliseconds;
                            return res;
                        }
                    }
                }

                // ---- route 2: target window and its TextPattern descendants ----
                AutomationElement root = null;
                try { root = AutomationElement.FromHandle(targetHwnd); } catch { }
                if (root != null)
                {
                    List<Rect> rects = wantRects ? new List<Rect>() : null;
                    string path;
                    string t = SelectionFrom(root, wantRects, 0, rects, sw, out path);
                    if (t.Length > 0)
                    {
                        res.Text = t;
                        res.Path = "window" + path;
                        res.Stale = IsStaleForGeometry(geometry, anchor, downPoint, rects);
                        res.ElapsedMs = sw.ElapsedMilliseconds;
                        return res;
                    }

                    // Explicit Document route: Chrome's page is AutomationId RootWebArea / ControlType
                    // Document, NOT the first TextPattern descendant (that is the omnibox, whose
                    // selection is empty). This also covers classic Notepad's Edit / WinForms /
                    // WPF documents. On a cold Chrome the first UIA query lazily enables renderer
                    // accessibility; this FindFirst usually answers within the same call.
                    try
                    {
                        AutomationElement doc = root.FindFirst(TreeScope.Descendants,
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document));
                        if (doc != null)
                        {
                            List<Rect> rdoc = wantRects ? new List<Rect>() : null;
                            string tdoc = SelectionFromOne(doc, wantRects, rdoc);
                            if (tdoc.Length > 0)
                            {
                                res.Text = tdoc;
                                res.Path = "document";
                                res.Stale = IsStaleForGeometry(geometry, anchor, downPoint, rdoc);
                                res.ElapsedMs = sw.ElapsedMilliseconds;
                                return res;
                            }
                        }
                    }
                    catch { }

                    AutomationElementCollection all = null;
                    try
                    {
                        all = root.FindAll(TreeScope.Descendants,
                            new PropertyCondition(AutomationElement.IsTextPatternAvailableProperty, true));
                    }
                    catch { }
                    if (all != null)
                    {
                        int count = Math.Min(all.Count, 24);
                        for (int i = 0; i < count; i++)
                        {
                            if (sw.ElapsedMilliseconds > 1100) break;
                            AutomationElement el = null;
                            try { el = all[i]; } catch { continue; }
                            if (el == null) continue;
                            List<Rect> r2 = wantRects ? new List<Rect>() : null;
                            t = SelectionFrom(el, wantRects, 0, r2, sw, out path);
                            if (t.Length > 0)
                            {
                                res.Text = t;
                                res.Path = "descendant" + path;
                                res.Stale = IsStaleForGeometry(geometry, anchor, downPoint, r2);
                                res.ElapsedMs = sw.ElapsedMilliseconds;
                                return res;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                res.Path = "error:" + ex.GetType().Name;
            }
            if (string.IsNullOrEmpty(res.Path)) res.Path = "no-selection";
            res.ElapsedMs = sw.ElapsedMilliseconds;
            return res;
        }

        private static string SelectionFrom(AutomationElement el, bool wantRects, int ancestorHops, List<Rect> rects,
            Stopwatch sw, out string path)
        {
            path = "";
            AutomationElement cur = el;
            for (int hop = 0; hop <= ancestorHops && cur != null; hop++)
            {
                if (sw.ElapsedMilliseconds > 1200) break;
                string text = SelectionFromOne(cur, wantRects, rects);
                if (text.Length > 0)
                {
                    path = hop == 0 ? "" : "+ancestor" + hop;
                    return text;
                }
                if (hop == ancestorHops) break;
                try { cur = TreeWalker.ControlViewWalker.GetParent(cur); } catch { break; }
            }
            return "";
        }

        private static string SelectionFromOne(AutomationElement el, bool wantRects, List<Rect> rects)
        {
            try
            {
                object patternObj;
                if (!el.TryGetCurrentPattern(TextPattern.Pattern, out patternObj)) return "";
                TextPattern tp = patternObj as TextPattern;
                if (tp == null) return "";
                TextPatternRange[] ranges = tp.GetSelection();
                if (ranges == null || ranges.Length == 0) return "";
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < ranges.Length; i++)
                {
                    TextPatternRange range = ranges[i];
                    if (range == null) continue;
                    try
                    {
                        string s = range.GetText(-1);
                        if (!string.IsNullOrEmpty(s)) sb.Append(s);
                    }
                    catch { }
                    if (wantRects && rects != null)
                    {
                        try
                        {
                            Rect[] rr = range.GetBoundingRectangles();
                            if (rr != null)
                            {
                                for (int k = 0; k < rr.Length; k++)
                                {
                                    Rect r = rr[k];
                                    if (r.IsEmpty || r.Width <= 0 || r.Height <= 0) continue;
                                    if (double.IsNaN(r.X) || double.IsNaN(r.Y) || double.IsInfinity(r.X) || double.IsInfinity(r.Y)) continue;
                                    rects.Add(r);
                                }
                            }
                        }
                        catch { }
                    }
                }
                if (sb.Length == 0) return "";
                string raw = sb.ToString();
                if (raw.Length > MaxTextChars) raw = raw.Substring(0, MaxTextChars);
                return ClipboardService.NormalizeText(raw);
            }
            catch
            {
                return "";
            }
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
