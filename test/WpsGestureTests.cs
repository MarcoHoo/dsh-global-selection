// Opt-in on a test desktop only. Use actual WPS screen coordinates and the
// plugin's own mouse handler. Never inject keyboard or mouse input into Windows.
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal static class WpsGestureTests
    {
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private static void Pump(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        private static Native.POINT CellPoint(dynamic window, IntPtr hwnd, int row, int col)
        {
            Native.RECT rect = Native.GetWindowRectSafe(hwnd);
            // These fixtures use the default size and 100% zoom. Check the hit
            // with WPS itself before passing the point to the capture pipeline.
            double scale = Native.DpiForWindowSafe(hwnd) / 72.0;
            int x = window.PointsToScreenPixelsX(0);
            int y = window.PointsToScreenPixelsY(0);
            dynamic cell = window.ActiveSheet.Cells[row, col];
            var point = new Native.POINT(x + (int)(((double)cell.Left + (double)cell.Width / 2) * scale),
                y + (int)(((double)cell.Top + (double)cell.Height / 2) * scale));
            dynamic hit = window.RangeFromPoint(point.X, point.Y);
            Check(rect.Contains(point.X, point.Y) && hit != null && hit.Row == row && hit.Column == col,
                "Could not locate the test cell");
            return point;
        }

        public static void Run(object application, object testWindow, IntPtr document, bool sheet, object textBox = null)
        {
            dynamic app = application, window = testWindow;
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            try
            {
                bool presentation = textBox != null;
                if (!presentation) app.Visible = true;
                var frame = Native.RootWindow(document);
                Native.SetWindowPos(frame, IntPtr.Zero, 0, 0, 1320, 920,
                    Native.SWP_NOMOVE | Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
                Pump(450);
                // Startup can briefly leave the previous application in front. Never force activation.
                for (int i = 0; i < 30 && Native.GetForegroundWindow() != frame; i++) Pump(100);
                Check(Native.GetForegroundWindow() == frame && (presentation || window.Hwnd == document.ToInt32()),
                    "Private WPS window did not receive the foreground");
                WpsCapture target;
                Check(WpsCapture.TryResolve(frame, out target) && target != null && target.IsSheet == sheet &&
                    target.IsPresentation == presentation && target.IsCurrent(), "Could not resolve the focused WPS editor");
                Check(!WpsCapture.IsWebEditor(frame), "Native WPS pane mistaken for a web tab");
                var cfg = new HelperConfig { AutoCapture = true, ToolbarTimeoutSeconds = 0 };
                using (var host = new HostBridge(Stream.Null, Stream.Null, null, null))
                using (var controller = new SelectionController(host, cfg, Theme.Light))
                {
                    var mouse = typeof(SelectionController).GetMethod("OnMouseMessage", BindingFlags.NonPublic | BindingFlags.Instance);
                    uint clock = 10000;
                    Action<int, Native.POINT> send = (msg, pt) =>
                    {
                        Check(target.IsCurrent(), "Test pane lost focus");
                        mouse.Invoke(controller, new object[] { msg, pt, clock++ });
                    };
                    Action<Native.POINT, Native.POINT, int> gesture = (a, b, count) =>
                    {
                        clock += 6000;
                        for (int i = 0; i < Math.Max(1, count); i++)
                        {
                            send(Native.WM_LBUTTONDOWN, a);
                            if (count == 0) send(Native.WM_MOUSEMOVE, b);
                            send(Native.WM_LBUTTONUP, b);
                        }
                    };
                    uint sequence = ClipboardService.Sequence();
                    Action<int, string> verify = (length, name) =>
                    {
                        Pump(220);
                        for (int i = 0; i < 12 && length > 0 && (int)controller.DevState()["selectionLength"] == 0; i++)
                            Pump(90);
                        var bar = controller.Toolbar;
                        Check(bar.IsShown == (length > 0) && bar.View.TranslateButton.IsEnabled == (length > 0)
                            && bar.View.CopyButton.IsEnabled == (length > 0) &&
                            (int)controller.DevState()["selectionLength"] == length, name + " unexpected toolbar state, chars=" +
                            controller.DevState()["selectionLength"] + " skip=" + controller.DevState()["lastCaptureSkip"]);
                        Check(ClipboardService.Sequence() == sequence && target.IsCurrent(), "Clipboard or focus changed");
                        controller.DevClick("outside-click");
                    };
                    Action<Native.POINT, Native.POINT> checkDisabled = (start, end) =>
                    {
                        Action<string> change = action => {
                            Check(controller.Policy.Update(new System.Collections.Generic.Dictionary<string, object> {
                                { "revision", controller.Policy.Snapshot()["revision"] }, { "action", action },
                                { "app", CapturePolicy.WpsGroup }, { "value", "off" }
                            }) == null, "WPS group " + action);
                            controller.RulesChanged();
                        };
                        change("set");
                        gesture(start, end, 0);
                        Check((string)controller.DevState()["lastCaptureSkip"] == "application disabled",
                            "Disabled WPS drag started a read");
                        verify(0, "disabled WPS drag");
                        controller.Shortcut.Pressed();
                        Pump(120);
                        var bar = controller.Toolbar;
                        Check(bar.IsShown && bar.View.HistoryButton.IsEnabled && !bar.View.TranslateButton.IsEnabled &&
                            !bar.View.CopyButton.IsEnabled && (string)controller.DevState()["lastCaptureSkip"] == "application disabled",
                            "Disabled WPS hotkey must show only history");
                        controller.DevClick("outside-click");
                        change("remove");
                        Check(ClipboardService.Sequence() == sequence && target.IsCurrent(), "Disabled WPS changed clipboard or focus");
                        Console.WriteLine("PASS WPS group blocks drag, preserves history and can be removed");
                    };
                    if (presentation)
                    {
                        dynamic box = textBox;
                        dynamic range = window.Selection.TextRange;
                        int y = window.PointsToScreenPixelsY(range.BoundTop + range.BoundHeight / 2);
                        var a = new Native.POINT(window.PointsToScreenPixelsX(range.BoundLeft) + 2, y);
                        var b = new Native.POINT(window.PointsToScreenPixelsX(range.BoundLeft + range.BoundWidth) - 2, y);
                        var c = new Native.POINT(b.X + 100, y);
                        checkDisabled(a, b);
                        controller.Shortcut.Pressed(); verify(6, "Presentation shortcut");
                        gesture(a, b, 0); verify(6, "Presentation drag");
                        gesture(b, a, 0); verify(6, "Presentation reverse drag");
                        gesture(a, a, 2); verify(6, "Presentation double click");
                        gesture(b, b, 3); verify(6, "Presentation triple click");
                        gesture(c, c, 2); verify(0, "Presentation unrelated click");
                        box.Select();
                        gesture(a, b, 0); verify(0, "Presentation shape drag");
                        Console.WriteLine("PASS Presentation shortcut, drag, reverse drag, double/triple click and shape exclusion");
                    }
                    else if (sheet)
                    {
                        dynamic grid = window.ActiveSheet;
                        grid.Range["A1"].Value2 = "A"; grid.Range["B1"].Value2 = "B";
                        grid.Range["A2"].Value2 = 21; grid.Range["B2"].Formula = "=A2*2";
                        grid.Range["A1:B2"].Select();
                        window.Zoom = 100;
                        window.ScrollRow = 1; window.ScrollColumn = 1;
                        Pump(120);
                        Native.POINT a = CellPoint(window, document, 1, 1);
                        Native.POINT b = CellPoint(window, document, 2, 2);
                        Native.POINT c = CellPoint(window, document, 1, 3);
                        checkDisabled(a, b);
                        gesture(a, b, 0); verify(9, "grid drag");
                        gesture(b, a, 0); verify(9, "reverse grid drag");
                        gesture(a, c, 0); verify(0, "unrelated grid drag");
                        gesture(a, a, 2); verify(0, "edit double click");
                        grid.Range["B2"].Select();
                        gesture(b, b, 1); verify(0, "single click");
                        Check(target.IsCurrent(), "Test sheet lost focus");
                        controller.Shortcut.Pressed(); verify(2, "single cell shortcut");
                        Console.WriteLine("PASS foreground grid drag in both directions, stale, edit, single click and shortcut");
                    }
                    else
                    {
                        window.Document.Content.Text = "hello world of test words";
                        window.Selection.SetRange(0, 5);
                        Pump(120);
                        int x, y, width, height;
                        window.GetPoint(out x, out y, out width, out height, window.Selection.Range);
                        var a = new Native.POINT(x + 2, y + height / 2);
                        var b = new Native.POINT(x + width - 2, a.Y);
                        var c = new Native.POINT(x + width + 110, a.Y);
                        checkDisabled(a, b);
                        gesture(a, b, 0); verify(5, "Writer drag");
                        gesture(b, a, 0); verify(5, "reverse Writer drag");
                        gesture(a, a, 2); verify(5, "Writer double click");
                        gesture(a, a, 3); verify(5, "Writer triple click");
                        gesture(c, c, 2); verify(0, "stale Writer selection");
                        window.Selection.SetRange(1, 1);
                        gesture(a, b, 0); verify(0, "Writer caret");
                        Console.WriteLine("PASS foreground Writer drag in both directions, double/triple click, stale and caret");
                    }
                }
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }
    }
}
