// Opt-in local WPS integration tests. No real application is ever attached to
// edit it. Only --overwrite-test-clipboard performs a real spreadsheet Copy.
using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace DshScreenKit
{
    internal static class WpsWriterTests
    {
        private static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            if (SelectionWorkerHost.IsWorker(args)) return SelectionWorkerHost.Run(args);
            try
            {
                VerifyWorker();
                if (args.Length == 1 && (args[0] == "--show-test-documents" || args[0] == "--presentation"))
                {
                    var ui = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
                    try
                    {
                        if (args[0] == "--presentation") VerifyPresentation();
                        else { VerifyWriter(false, true); VerifySpreadsheet(true); }
                    }
                    finally { ui.Shutdown(); }
                    return 0;
                }
                if (args.Length == 1 && args[0] == "--spreadsheets") { VerifySpreadsheet(); return 0; }
                VerifyWriter(args.Length == 1 && args[0] == "--overwrite-test-clipboard");
                Console.WriteLine("PASS WPS Writer native capture");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        private static void VerifyPresentation()
        {
            int[] existing = Process.GetProcesses().Select(p => p.Id).ToArray();
            dynamic app = Activator.CreateInstance(Type.GetTypeFromProgID("KWPP.Application", true));
            Check((int)app.Visible == 0 && (int)app.Presentations.Count == 0 && (int)app.Windows.Count == 0,
                "Presentation is in use");
            dynamic deck = null, other = null;
            bool owned = false;
            try
            {
                deck = app.Presentations.Add(-1);
                dynamic window = deck.Windows[1];
                app.Visible = -1;
                Thread.Sleep(450);
                IntPtr frame = Native.GetForegroundWindow();
                Check(Native.ClassNameOf(frame) == "PP12FrameClass" &&
                    !existing.Contains((int)Native.PidOfWindow(frame)) && (int)app.Presentations.Count == 1 &&
                    Object.ReferenceEquals((object)window, (object)app.ActiveWindow), "Could not isolate Presentation");
                owned = true;
                dynamic slide = deck.Slides.Add(1, 12);
                dynamic shape = slide.Shapes.AddTextbox(1, 120f, 140f, 420f, 85f);
                shape.TextFrame.TextRange.Text = "hello native WPS text box";
                window.View.GotoSlide(1);
                shape.TextFrame.TextRange.Characters(7, 6).Select();
                Thread.Sleep(130);
                WpsCapture target;
                Check(WpsCapture.TryResolve(frame, out target) && target != null && target.IsPresentation &&
                    !existing.Contains((int)target.EditorPid) && target.IsCurrent() &&
                    Object.ReferenceEquals(WpsCapture.GetWindow(target.Editor), (object)window),
                    "Could not bind Presentation to the test pane");
                uint before = ClipboardProtection.Sequence();
                WpsGestureTests.Run((object)app, (object)window, target.Editor, false, (object)shape);
                var pt = new Native.POINT();
                Func<string> read = () => target.ReadAsync(CaptureTrigger.Hotkey, pt, pt, () => true).Result;
                shape.TextFrame.TextRange.Text = "abc 选区\r第二行\v末尾 xyz";
                shape.TextFrame.TextRange.Characters(5, 9).Select();
                Check(read() == "选区\n第二行\n末尾", "Presentation Unicode or line breaks");
                shape.TextFrame.TextRange.Characters(1, 1).Select();
                Check(read() == "a", "Presentation single character");
                shape.TextFrame.TextRange.Characters(4, 1).Select();
                Check(read() == "", "Presentation whitespace");
                shape.TextFrame.TextRange.Characters(2, 0).Select();
                Check(read() == "", "Presentation caret");
                shape.Select();
                Check(read() == "", "Presentation shape selection");
                shape.TextFrame.TextRange.Characters(1, 3).Select();
                Check(read() == "abc", "Presentation selection after editing");
                other = app.Presentations.Add(-1);
                other.Slides.Add(1, 12);
                Thread.Sleep(150);
                Check(!target.IsCurrent() && read() == "" &&
                    WpsPresentationCapture.ReadSelection(target.Editor, CaptureTrigger.Hotkey, pt, pt) == "",
                    "Inactive presentation returned stale text");
                Check(ClipboardProtection.Sequence() == before, "Presentation changed clipboard");
                Console.WriteLine("PASS Presentation Unicode, paragraphs, soft breaks, caret, shape and inactive window");
            }
            finally
            {
                if (other != null) { other.Saved = -1; other.Close(); }
                if (deck != null) { deck.Saved = -1; deck.Close(); }
                if (owned && (int)app.Presentations.Count == 0) app.Quit();
            }
        }

        private static void VerifyWorker()
        {
            Check(WpsCapture.OnStaAsync(() => Thread.CurrentThread.GetApartmentState().ToString(), 500).Result == "STA",
                "Reader must run on an STA");
            Check(WpsCapture.OnStaAsync(() => { throw new COMException(); }, 500).Result == null,
                "COM failure must permit only the scoped UIA fallback");
            using (var unblock = new ManualResetEventSlim())
            using (var finished = new ManualResetEventSlim())
            {
                try
                {
                    var slow = WpsCapture.OnStaAsync(delegate {
                        unblock.Wait(3000);
                        finished.Set();
                        return "late";
                    }, 50);
                    try { slow.Wait(1500); throw new Exception("Reader timeout not signalled"); }
                    catch (AggregateException ex) { Check(ex.InnerException is TimeoutException, "Reader timeout"); }
                    bool called = false;
                    Check(WpsCapture.OnStaAsync(() => { called = true; return "extra"; }, 200).Result == "" &&
                        !called, "No second worker while the first is stuck");
                }
                finally { unblock.Set(); finished.Wait(1000); }
            }
            Check(WpsCapture.OnStaAsync(() => "fresh", 500).Result == "fresh", "Reader recovered after timeout");
            Console.WriteLine("PASS STA, error, timeout, bounded concurrency and recovery");
        }

        // Require a new, invisible application with no existing documents and a
        // newly created editor process before writing any synthetic content.
        private static void CheckPrivate(IntPtr hwnd, int[] existing, string process)
        {
            Check(hwnd != IntPtr.Zero && !Native.IsWindowVisible(hwnd)
                && !existing.Contains((int)Native.PidOfWindow(hwnd))
                && Native.ProcessNameOfWindow(hwnd).Equals(process, StringComparison.OrdinalIgnoreCase),
                "Could not isolate the " + process + " test instance");
        }

        private static IntPtr Editor(IntPtr document)
        {
            IntPtr found = IntPtr.Zero;
            int count = 0;
            Native.EnumChildWindows(document, delegate(IntPtr pane, IntPtr unused) {
                if (Native.ClassNameOf(pane) == "_WwG") { found = pane; count++; }
                return true;
            }, IntPtr.Zero);
            Check(count == 1 && WpsWriterCapture.DocumentOf(found) == document, "Expected exactly one Writer editor");
            return found;
        }

        private static void VerifyRead(IntPtr document, string expected)
        {
            var pane = Editor(document);
            uint before = ClipboardProtection.Sequence();
            string text = WpsCapture.OnStaAsync(() => WpsWriterCapture.ReadSelection(pane, document), 500).Result;
            Check(text == expected, "Wrong text or missing result for selection of length " + expected.Length);
            Check(ClipboardProtection.Sequence() == before, "Clipboard changed during Writer query");
        }

        private static void VerifyWriter(bool copyPaste, bool gestures = false)
        {
            int[] existing = Process.GetProcessesByName("wps").Select(p => p.Id).ToArray();
            dynamic app = Activator.CreateInstance(Type.GetTypeFromProgID("KWPS.Application", true));
            Check(!(bool)app.Visible && (int)app.Documents.Count == 0 && (int)app.Windows.Count == 0, "Writer is in use");
            dynamic doc = null, other = null;
            try
            {
                doc = app.Documents.Add();
                dynamic window = doc.Windows[1];
                var hwnd = new IntPtr((int)window.Hwnd);
                CheckPrivate(hwnd, existing, "wps");
                if (gestures) { WpsGestureTests.Run((object)app, (object)window, hwnd, false); return; }
                dynamic sel = window.Selection;
                const string sample = "WPS \u9009\u533a \ud83d\ude00\rsecond paragraph";
                doc.Content.Text = "abc " + sample + " end";
                sel.SetRange(4, 4 + sample.Length);
                VerifyRead(hwnd, sample.Replace('\r', '\n'));
                sel.SetRange(4, 4);
                VerifyRead(hwnd, "");
                sel.SetRange(3, 4);
                VerifyRead(hwnd, "");
                sel.SetRange(0, 1);
                VerifyRead(hwnd, "a");
                string large = new string('\u4E2D', 12000);
                doc.Content.Text = large;
                sel.SetRange(0, large.Length);
                VerifyRead(hwnd, large);
                Console.WriteLine("PASS paragraphs, Unicode, caret, whitespace, single character and long text");

                doc.Content.Text = "";
                dynamic table = doc.Tables.Add(doc.Range(0, 0), 2, 2);
                dynamic cell = table.Cell(1, 1);
                cell.Range.Text = "Cell \u6587\u5b57";
                int start = cell.Range.Start;
                sel.SetRange(start, start + 4);
                VerifyRead(hwnd, "Cell");
                cell.Select();
                VerifyRead(hwnd, "");
                table.Rows[1].Select();
                VerifyRead(hwnd, "");
                Console.WriteLine("PASS text in a table cell, whole cell and row exclusions");

                doc.Content.Text = "alpha test";
                sel.SetRange(0, 5);
                other = app.Documents.Add();
                dynamic second = other.Windows[1];
                var hwnd2 = new IntPtr((int)second.Hwnd);
                CheckPrivate(hwnd2, existing, "wps");
                Check(hwnd2 != hwnd, "Missing second window");
                other.Content.Text = "beta test";
                second.Selection.SetRange(0, 4);
                int active = app.ActiveWindow.Hwnd;
                VerifyRead(hwnd2, "beta");
                VerifyRead(hwnd, "alpha");
                VerifyRead(hwnd2, "beta");
                Check((int)app.ActiveWindow.Hwnd == active, "Query switched documents");
                Check(WpsWriterCapture.ReadSelection(Editor(hwnd), hwnd2) == "", "Wrong document accepted");
                var closed = Editor(hwnd2);
                other.Close(0);
                other = null;
                // WPS can acknowledge Close before its editor HWND is destroyed.
                bool gone = SpinWait.SpinUntil(() => WpsWriterCapture.DocumentOf(closed) != hwnd2, 1500);
                Check(gone && WpsWriterCapture.ReadSelection(closed, hwnd2) == "", "Closed window accepted");
                Console.WriteLine("PASS distinct documents, active window preserved, mismatch and stale handles");
                doc.Protect(3, true, ""); // wdAllowOnlyReading, no password
                sel.SetRange(0, 5);
                VerifyRead(hwnd, "alpha");
                Console.WriteLine("PASS text in a read-only protected document");
                if (copyPaste) VerifyCopyPaste(hwnd);
            }
            finally
            {
                if (other != null) other.Close(0);
                if (doc != null) doc.Close(0);
                if ((gestures || !(bool)app.Visible) && (int)app.Documents.Count == 0) app.Quit(0);
            }
        }

        private static void VerifyGridRead(IntPtr hwnd, string expected)
        {
            uint before = ClipboardProtection.Sequence();
            var p = new Native.POINT();
            var result = WpsCapture.OnStaAsync(() => WpsSpreadsheetCapture.ReadSelection(hwnd,
                CaptureTrigger.Hotkey, p, p, () => true), 2500).Result;
            Check(ClipboardProtection.Sequence() == before, "Clipboard changed during grid query");
            Check(result == expected, "Grid read failed, expected length " + expected.Length +
                ", actual length " + (result == null ? -1 : result.Length));
        }

        private static void VerifyGridValues(dynamic sheet, IntPtr hwnd)
        {
            sheet.Range["A1"].Value2 = "Test \u8868\u683c";
            sheet.Range["B1"].Value2 = 0.4;
            sheet.Range["B1"].NumberFormat = "0%";
            sheet.Range["C1"].Formula = "=21*2";
            sheet.Range["A2"].Value2 = 45232;
            sheet.Range["A2"].NumberFormat = "yyyy-mm-dd";
            sheet.Range["A2"].ColumnWidth = 22;
            sheet.Range["C2"].Value2 = "Line1\nLine2";
            sheet.Range["D2"].Value2 = "x\t\"y\"";
            sheet.Range["A1"].Select();
            VerifyGridRead(hwnd, "Test \u8868\u683c");
            sheet.Range["B1"].Select();
            VerifyGridRead(hwnd, "40%");
            sheet.Range["C1"].Select();
            VerifyGridRead(hwnd, "42");
            sheet.Range["B2"].Select();
            VerifyGridRead(hwnd, "");
            sheet.Range["A1:D2"].Select();
            VerifyGridRead(hwnd, "Test \u8868\u683c\t40%\t42\t\n2023-11-02\t\t\"Line1\nLine2\"\t\"x\t\"\"y\"\"\"");
            sheet.Range["B2:C2"].Select();
            VerifyGridRead(hwnd, "\t\"Line1\nLine2\"");
            sheet.Range["A4:B5"].Merge();
            sheet.Range["A4"].Value2 = "merged";
            sheet.Range["A4"].Select();
            VerifyGridRead(hwnd, "merged");
            Console.WriteLine("PASS sheet cells, formatted ranges, formulas, blank positions, multiline fields and merged cells");

            foreach (string address in new[] { "F3:G5", "A1,B2", "A1:Z200", "A:A", "1:1" })
            {
                sheet.Range[address].Select();
                VerifyGridRead(hwnd, "");
            }
            sheet.Range["F3"].Value2 = " \n";
            sheet.Range["F3:G3"].Select();
            VerifyGridRead(hwnd, "");
            sheet.Range["F1:F1024"].Value2 = "X";
            sheet.Range["F1:F1024"].Select();
            VerifyGridRead(hwnd, string.Join("\n", Enumerable.Repeat("X", 1024)));
            sheet.Range["F1:F1025"].Select();
            VerifyGridRead(hwnd, "");
            sheet.Range["G1:G8"].Value2 = new string('x', 26000);
            sheet.Range["G1:G8"].Select();
            VerifyGridRead(hwnd, "");
            sheet.Range["A1:C1"].Select();
            int checks = 0;
            var p = new Native.POINT();
            string stale = WpsSpreadsheetCapture.ReadSelection(hwnd, CaptureTrigger.Hotkey, p, p, delegate {
                if (++checks == 3) sheet.Range["F1"].Select();
                return true;
            });
            Check(checks >= 3 && stale == "", "Reject a changed grid selection");
            Console.WriteLine("PASS grid length limits, whitespace and selection changed during read");
            sheet.Range["D5"].Value2 = "different";
            sheet.Range["D5"].Select();
            VerifyGridRead(hwnd, "different");
            Console.WriteLine("PASS empty, multi-area, over-limit, whole row and column exclusions and recovery");
        }

        private static void VerifySpreadsheet(bool gestures = false)
        {
            int[] existing = Process.GetProcessesByName("et").Select(p => p.Id).ToArray();
            dynamic app = Activator.CreateInstance(Type.GetTypeFromProgID("KET.Application", true));
            Check(!(bool)app.Visible && (int)app.Workbooks.Count == 0 && (int)app.Windows.Count == 0, "Spreadsheets is in use");
            dynamic book = null, other = null;
            try
            {
                book = app.Workbooks.Add();
                var hwnd = new IntPtr((int)book.Windows[1].Hwnd);
                CheckPrivate(hwnd, existing, "et");
                if (gestures) { WpsGestureTests.Run((object)app, (object)book.Windows[1], hwnd, true); return; }
                VerifyGridValues(book.Worksheets[1], hwnd);
                other = app.Workbooks.Add();
                var hwnd2 = new IntPtr((int)other.Windows[1].Hwnd);
                CheckPrivate(hwnd2, existing, "et");
                Check(hwnd != hwnd2, "Expected two distinct grid windows");
                other.Worksheets[1].Range["A1"].Value2 = "second";
                other.Worksheets[1].Range["A1"].Select();
                int active = app.ActiveWindow.Hwnd;
                VerifyGridRead(hwnd2, "second");
                VerifyGridRead(hwnd, "different");
                VerifyGridRead(hwnd2, "second");
                Check((int)app.ActiveWindow.Hwnd == active, "Grid query activated a different workbook");
                Console.WriteLine("PASS reads target the requested workbook and keep the active window");
            }
            finally
            {
                if (other != null) other.Close(false);
                if (book != null) book.Close(false);
                if ((gestures || !(bool)app.Visible) && (int)app.Workbooks.Count == 0) app.Quit();
            }
        }

        private static void VerifyCopyPaste(IntPtr writer)
        {
            int[] existing = Process.GetProcessesByName("et").Select(p => p.Id).ToArray();
            dynamic app = Activator.CreateInstance(Type.GetTypeFromProgID("KET.Application", true));
            Check(!(bool)app.Visible && (int)app.Workbooks.Count == 0 && (int)app.Windows.Count == 0, "Spreadsheets is in use");
            dynamic book = null;
            try
            {
                book = app.Workbooks.Add();
                var sheetWindow = new IntPtr((int)book.Windows[1].Hwnd);
                CheckPrivate(sheetWindow, existing, "et");
                dynamic sheet = book.Worksheets[1];
                const string marker = "DSH-WPS-\u590d\u5236";
                sheet.Range["A1"].Value2 = marker;
                sheet.Range["B1"].Value2 = "test";
                sheet.Range["A2"].Value2 = 41;
                sheet.Range["B2"].Formula = "=A2+1";
                sheet.Range["A1:B2"].Select();
                sheet.Range["A1:B2"].Copy();
                uint sequence = ClipboardProtection.Sequence();
                IntPtr owner = Native.GetClipboardOwner();
                Console.WriteLine("Clipboard belongs to new ET instance=" + (Native.PidOfWindow(owner) == Native.PidOfWindow(sheetWindow)) +
                    " protected=" + ClipboardProtection.IsProtectedClipboard() + " mode=" + app.CutCopyMode);
                Check(Native.PidOfWindow(owner) == Native.PidOfWindow(sheetWindow) && ClipboardProtection.IsProtectedClipboard(),
                    "Spreadsheet clipboard not owned by test instance");
                int mode = Convert.ToInt32(app.CutCopyMode);
                Check(mode != 0, "Spreadsheet did not enter copy mode");
                Check(!ClipboardSnapshot.Capture().Captured, "WPS clipboard must be excluded from snapshots");
                for (int i = 0; i < 2; i++)
                {
                    string left = i == 0 ? "D" : "G", right = i == 0 ? "E" : "H";
                    VerifyRead(writer, "alpha");
                    VerifyGridRead(sheetWindow, marker + "\ttest\n41\t42");
                    Check(Convert.ToInt32(app.CutCopyMode) == mode && Native.GetClipboardOwner() == owner &&
                        ClipboardProtection.Sequence() == sequence, "Clipboard ownership or copy mode lost");
                    sheet.Range[left + "1"].PasteSpecial(-4104); // xlPasteAll, using the original Copy
                    Check((string)sheet.Range[left + "1"].Value2 == marker && (string)sheet.Range[right + "1"].Value2 == "test"
                        && (double)sheet.Range[left + "2"].Value2 == 41 && (double)sheet.Range[right + "2"].Value2 == 42
                        && (string)sheet.Range[right + "2"].Formula == "=" + left + "2+1", "Values or formula lost");
                    Console.WriteLine("PASS paste " + (i + 1) + " after Writer and grid queries: Unicode, values and relative formula");
                }
            }
            finally
            {
                if (book != null) book.Close(false);
                if (!(bool)app.Visible && (int)app.Workbooks.Count == 0) app.Quit();
            }
        }
    }
}
