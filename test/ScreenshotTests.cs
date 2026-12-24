// Compiled alongside native/src by native/build.ps1 -TestScreenshots.
// Uses synthetic pixels only. Set DSH_TEST_PIN_UI=1 on a test desktop to
// exercise real pin windows. The default suite does not show any windows.
using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UIA = System.Windows.Automation;
using Documents = System.Windows.Documents;

namespace DshScreenKit
{
    internal sealed partial class PinManager
    {
        internal System.Collections.Generic.List<PinHistoryEntry> InspectRecall()
        {
            ConfigureHistory();
            return _history.Candidates().GetAwaiter().GetResult();
        }

        internal void ReserveForTest(string path)
        {
            ConfigureHistory();
            _history.Reserve(path).GetAwaiter().GetResult();
        }
    }

    internal static class ScreenshotTests
    {
        private const int Width = 1200, Height = 780;

        [STAThread]
        public static int Main(string[] args)
        {
            if (SelectionWorkerHost.IsWorker(args)) return SelectionWorkerHost.Run(args);
            if (args.Length == 2 && args[0] == SelectionSafetyTests.Fixture) return SelectionSafetyTests.FakeWorker();
            try
            {
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                if (Environment.GetEnvironmentVariable("DSH_TEST_TOOLBAR_UI") == "1")
                {
                    TestToolbarTextPattern();
                    TestNestedDocument(10);
                    TestNestedDocument(22);
                    TestSingleControlSelection();
                    TestToolbarHotkey();
                    app.Shutdown();
                    return 0;
                }
                if (Environment.GetEnvironmentVariable("DSH_TEST_PIN_UI") == "1")
                {
                    TestPinRecallWindows();
                    app.Shutdown();
                    return 0;
                }
                SelectionSafetyTests.Run();
                TestClipboardFallbackPolicy();
                TestWpsGrid();
                TestToolbarButtons();
                TestToolbarTimeout();
                TestLanguages();
                TestPinZoom();
                TestPinPlacement();
                TestOversizedPin();
                TestPinRecallOrder();
                TestPinRecallAfterDeletedHistoryFile();
                TestPinRecallAfterHistoryDirectoryChange();
                ScreenshotModuleTests.Run();
                PinHistoryTests.Run();
                TestMask(1);
                TestMask(1.5);
                TestMask(2);
                TestDetachedCrop();
                TestOutsideSelection();
                TestOverlay();
                TestRedaction();
                TestRecordingToolbar();
                TestSwitchGeometry();
                app.Shutdown();
                Console.WriteLine("PASS screenshot mask, selection, crop, cache, annotation editing and export");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        private static void Require(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
        }

        private static BitmapSource Pattern()
        {
            var data = new byte[Width * Height * 4];
            for (int i = 0; i < data.Length; i += 4)
            {
                data[i] = 100;
                data[i + 1] = 200;
                data[i + 2] = (byte)((i / 4) % Width < 600 ? 0 : 255);
            }
            BitmapSource src = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, data, Width * 4);
            src.Freeze();
            return src;
        }

        private static Color Pixel(BitmapSource src, int x, int y)
        {
            var bytes = new byte[4];
            src.CopyPixels(new Int32Rect(x, y, 1, 1), bytes, 4, 0);
            return Color.FromRgb(bytes[2], bytes[1], bytes[0]);
        }

        private static BitmapSource Render(FrameworkElement element, int width, int height, double scale)
        {
            Size size = new Size(width / scale, height / scale);
            element.Measure(size);
            element.Arrange(new Rect(size));
            element.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(element);
            return bitmap;
        }

        private static void TestMask(double scale)
        {
            var mask = new SelectionMask();
            const int w = 180, h = 120;
            foreach (Int32Rect r in new[] { Int32Rect.Empty, new Int32Rect(13, 17, 97, 72),
                new Int32Rect(0, 0, w, h), new Int32Rect(w - 1, h - 1, 1, 1) })
            {
                mask.SetCutout(w / scale, h / scale, r.IsEmpty ? Rect.Empty :
                    new Rect(r.X / scale, r.Y / scale, r.Width / scale, r.Height / scale));
                var data = new byte[w * h * 4];
                Render(mask, w, h, scale).CopyPixels(data, w * 4, 0);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool inside = x >= r.X && y >= r.Y && x < r.X + r.Width && y < r.Y + r.Height;
                    if (data[(y * w + x) * 4 + 3] != (inside ? 0 : 117))
                        throw new InvalidOperationException("Mask gap/overlap at " + x + "," + y + " scale " + scale);
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static BitmapSource MakePin(out WeakReference source)
        {
            var frame = Pattern();
            source = new WeakReference(frame);
            return ScreenCaptureService.Crop(frame, new Int32Rect(599, 23, 2, 1), true);
        }

        private static void TestDetachedCrop()
        {
            WeakReference source;
            BitmapSource pin = MakePin(out source);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Require(!source.IsAlive, "pin retains the full desktop");
            Require(pin.IsFrozen && pin.PixelWidth == 2 && pin.PixelHeight == 1 &&
                Pixel(pin, 0, 0).R == 0 && Pixel(pin, 1, 0).R == 255, "pin pixel mismatch");
        }

        private static ScreenshotOverlayWindow Editor(BitmapSource image)
        {
            var bounds = new Native.RECT { Left = -600, Right = 600, Bottom = Height };
            var w = new ScreenshotOverlayWindow(image, bounds, Theme.Light, true, 6, 30, "Segoe UI");
            var root = (FrameworkElement)w.Content;
            root.Measure(new Size(Width, Height));
            root.Arrange(new Rect(0, 0, Width, Height));
            root.UpdateLayout();
            return w;
        }

        private static void Drag(ScreenshotOverlayWindow w, int x, int y, int x2, int y2)
        {
            w.DevPointerDown(x, y);
            w.DevPointerMove(x2, y2);
            w.DevPointerUp(x2, y2);
        }

        private static void PumpFor(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            delay.Tick += delegate { delay.Stop(); frame.Continue = false; };
            delay.Start();
            Dispatcher.PushFrame(frame);
        }

        private static void TestClipboardFallbackPolicy()
        {
            foreach (CaptureTrigger trigger in new[] { CaptureTrigger.Drag, CaptureTrigger.Click, CaptureTrigger.Dev })
            {
                Require(!AppRules.CanUseClipboardFallback(trigger, "notepad", "Notepad"), "UIA only for " + trigger);
                Require(!AppRules.CanUseClipboardFallback(trigger, "chrome", "Chrome_WidgetWin_1"), "UIA only on retry for " + trigger);
            }
            const CaptureTrigger hotkey = CaptureTrigger.Hotkey;
            foreach (string proc in new[] { "wps", "et", "WPS", "ET", "wpp", "wpspdf", "wpsoffice", "kwps", "ket", "kwpp" })
            {
                Require(AppRules.IsWpsProcess(proc), "protect WPS clipboard owner " + proc);
                Require(!AppRules.CanUseClipboardFallback(hotkey, proc, ""), "no synthetic copy in " + proc);
            }
            Require(AppRules.IsWpsWriter("WPS") && AppRules.IsWpsWriter("kwps") &&
                !AppRules.IsWpsWriter("et") && !AppRules.IsWpsWriter("wpp") &&
                !AppRules.IsWpsWriter("wpspdf") && !AppRules.IsWpsWriter("winword"), "Writer native routing");
            Require(!AppRules.CanUseClipboardFallback(hotkey, "", ""), "unidentified foreground");
            Require(!AppRules.CanUseClipboardFallback(hotkey, "pwsh", ""), "terminal process");
            Require(!AppRules.CanUseClipboardFallback(hotkey, "other", "ConsoleWindowClass"), "terminal class");
            Require(!AppRules.CanUseClipboardFallback(hotkey, PluginIdentity.Id, ""), "helper process");
            Require(AppRules.CanUseClipboardFallback(hotkey, "notepad", "Notepad"), "ordinary hotkey fallback");
            Require(AppRules.CanUseClipboardFallback(hotkey, "chrome", "Chrome_WidgetWin_1"), "browser hotkey retry");
            Console.WriteLine("PASS hotkey-only clipboard fallback and WPS exclusions");
        }

        private static void TestWpsGrid()
        {
            foreach (string cls in new[] { "KCefContainerWindow", "CefBrowserWindow", "Chrome_WidgetWin_0", "Chrome_RenderWidgetHostHWND" })
                Require(WpsCapture.IsWebHostClass(cls), "embedded WPS browser " + cls);
            foreach (string cls in new[] { null, "", "OpusApp", "XLMAIN", "_WwG", "EXCEL7", "EXCEL6", "EXCEL<", "mdiClass", "PP12FrameClass" })
                Require(!WpsCapture.IsWebHostClass(cls), "native WPS pane " + cls);
            Require(AppRules.IsWpsPresentation("WPP") && AppRules.IsWpsPresentation("kwpp") &&
                AppRules.IsWpsPresentation("wps") && AppRules.IsWpsPresentation("wpsoffice") &&
                !AppRules.IsWpsPresentation("et") && !AppRules.IsWpsPresentation("powerpnt"), "Presentation process routing");
            foreach (var trigger in new[] { CaptureTrigger.Drag, CaptureTrigger.Click, CaptureTrigger.Hotkey })
                foreach (string name in new[] { "wpp", "wps", "kwpp", "wpsoffice" })
                    Require(!AppRules.CanUseClipboardFallback(trigger, name, "mdiClass"), "no simulated Presentation copy");
            Require(AppRules.IsWpsSpreadsheet("ET") && AppRules.IsWpsSpreadsheet("ket") &&
                AppRules.IsWpsSpreadsheet("wps") && AppRules.IsWpsSpreadsheet("wpsoffice") &&
                !AppRules.IsWpsSpreadsheet("wpp") && !AppRules.IsWpsSpreadsheet("excel"), "WPS grid process routing");
            foreach (var trigger in new[] { CaptureTrigger.Drag, CaptureTrigger.Click, CaptureTrigger.Hotkey })
                foreach (string name in new[] { "et", "wps", "ket", "wpsoffice" })
                    Require(!AppRules.CanUseClipboardFallback(trigger, name, "EXCEL7"), "no simulated grid copy");
            Require(WpsSpreadsheetCapture.MatchesRectangle(2, 5, 2, 3, 2, 5, 3, 7), "forward selection");
            Require(WpsSpreadsheetCapture.MatchesRectangle(2, 5, 2, 3, 3, 7, 2, 5), "reverse selection");
            Require(WpsSpreadsheetCapture.MatchesRectangle(2, 5, 2, 3, 2, 7, 3, 5), "other diagonal");
            Require(!WpsSpreadsheetCapture.MatchesRectangle(2, 5, 2, 3, 2, 5, 2, 7), "reject stale larger rectangle");
            var field = new System.Text.StringBuilder();
            WpsSpreadsheetCapture.AppendField(field, "a\tb\r\n\"c\"");
            Require(field.ToString() == "\"a\tb\n\"\"c\"\"\"", "escape embedded grid delimiters");
            Console.WriteLine("PASS grid selection geometry, escaping and clipboard exclusion");
        }

        private static void TestToolbarButtons()
        {
            Require(new HelperConfig().Hotkey == "Alt+A", "default toolbar hotkey");
            var view = new ToolbarView(Theme.Light);
            int translations = 0, copies = 0, history = 0;
            view.TranslateClicked += delegate { translations++; };
            view.CopyClicked += delegate { copies++; };
            view.HistoryClicked += delegate { history++; };
            foreach (bool selected in new[] { false, true, false })
            {
                view.SetSelectionAvailable(selected);
                view.ApplyPalette(selected ? Theme.Light : Theme.Dark);
                view.RefreshLanguage();
                Require(view.TranslateButton.IsEnabled == selected && view.CopyButton.IsEnabled == selected &&
                    view.HistoryButton.IsEnabled, "selection-dependent actions");
                Require((view.TranslateButton.Opacity < 1) == !selected && (view.CopyButton.Opacity < 1) == !selected &&
                    view.HistoryButton.Opacity == 1, "only unavailable actions dim");
                ((DshButton)view.TranslateButton).PerformClick();
                ((DshButton)view.CopyButton).PerformClick();
                ((DshButton)view.HistoryButton).PerformClick();
            }
            Require(translations == 1 && copies == 1 && history == 3, "disabled actions ignore clicks");
            Console.WriteLine("PASS toolbar button availability, disabled visuals and clicks");
        }

        // Model an Electron diff view: a focused leaf below many groups, and
        // a document holding the selection. No user window receives focus.
        private static void TestNestedDocument(int groups)
        {
            var text = new Documents.Run("before selected after");
            var leaf = new Button();
            var password = new PasswordBox();
            UIA.AutomationProperties.SetAutomationId(leaf, "leaf");
            UIA.AutomationProperties.SetAutomationId(password, "protected");
            FrameworkElement child = new StackPanel { Children = { leaf, password } };
            for (int i = 0; i < groups; i++) child = new GroupBox { Content = child };
            var document = new Documents.FlowDocument(new Documents.Paragraph(text));
            document.Blocks.Add(new Documents.BlockUIContainer(child));
            var input = new RichTextBox(document);
            var window = new Window { Content = input, Width = 380, Height = 520, Left = -10000, Top = -10000,
                ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
            try
            {
                window.Show();
                input.Selection.Select(text.ContentStart.GetPositionAtOffset(7), text.ContentStart.GetPositionAtOffset(15));
                PumpFor(100);
                var hwnd = new WindowInteropHelper(window).Handle;
                var pid = Native.PidOfWindow(hwnd);
                var read = System.Threading.Tasks.Task.Run(() =>
                {
                    var root = UIA.AutomationElement.FromHandle(hwnd);
                    var point = new Native.POINT();
                    foreach (string id in new[] { "leaf", "protected" })
                    {
                        var element = root.FindFirst(UIA.TreeScope.Descendants,
                            new UIA.PropertyCondition(UIA.AutomationElement.AutomationIdProperty, id));
                        Require(element != null, "nested test control " + id);
                        foreach (bool fromPoint in new[] { false, true })
                        {
                            SelectionResult result;
                            string route = fromPoint ? "point" : "focused";
                            if (id == "leaf")
                                Require(!UiaCapture.Probe(element, route, hwnd, pid, "ScreenshotTests", 0,
                                    point, point, out result, UiaCapture.ParentLimit(false, fromPoint),
                                    System.Diagnostics.Stopwatch.StartNew()), "short search stays bounded");
                            bool found = UiaCapture.Probe(element, route, hwnd, pid,
                                "ScreenshotTests", 0, point, point, out result, UiaCapture.ParentLimit(true, fromPoint),
                                System.Diagnostics.Stopwatch.StartNew());
                            Require(found && (id == "leaf" ? result.Text == "selected" :
                                result.Status == SelectionStatus.Blocked && result.Text == ""), "nested capture " + id);
                            if (id == "leaf") Console.WriteLine("Nested selection path " + result.Path);
                        }
                    }
                });
                for (int i = 0; !read.IsCompleted && i < 250; i++) PumpFor(20);
                Require(read.IsCompleted, "bounded nested capture");
                read.GetAwaiter().GetResult();
                Console.WriteLine("PASS nested UIA selection with " + groups + " groups, protected controls stop traversal");
            }
            finally { window.Close(); }
        }

        // Read only the test window's own text through the real UIA provider.
        private static void TestToolbarTextPattern()
        {
            var input = new TextBox { Text = "test selection" };
            var window = new Window { Content = input, Width = 220, Height = 60, Left = -10000, Top = -10000,
                ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
            try
            {
                window.Show();
                var hwnd = new WindowInteropHelper(window).Handle;
                var pid = Native.PidOfWindow(hwnd);
                var pt = new Native.POINT();
                foreach (int length in new[] { 0, 4, 0 })
                {
                    input.Select(0, length);
                    var read = System.Threading.Tasks.Task.Run(() =>
                        UiaCapture.TryCapture(hwnd, pid, "ScreenshotTests", pt, pt, 0));
                    for (int i = 0; !read.IsCompleted && i < 150; i++) PumpFor(20);
                    Require(read.IsCompleted && read.Result.Status == (length == 0 ? SelectionStatus.Empty : SelectionStatus.Success) &&
                        read.Result.Text == input.Text.Substring(0, length), "UIA selection length " + length);
                }
                Console.WriteLine("PASS UI Automation distinguishes a caret, selected text and a cleared selection");
            }
            finally { window.Close(); }
        }

        // The WPS in-cell editor mirrors selected text in a separate native
        // edit control. Exercise the same direct TextPattern read without WPS.
        private static void TestSingleControlSelection()
        {
            using (var form = new System.Windows.Forms.Form())
            using (var input = new System.Windows.Forms.TextBox())
            {
                form.ShowInTaskbar = false;
                form.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                form.Location = new System.Drawing.Point(-10000, -10000);
                form.Controls.Add(input);
                input.Text = "whole cell value";
                var hwnd = input.Handle;
                uint pid = Native.PidOfWindow(hwnd);
                uint before = ClipboardProtection.Sequence();
                foreach (int length in new[] { 4, 1, 0 })
                {
                    input.Select(6, length);
                    var read = System.Threading.Tasks.Task.Run(() => UiaCapture.ReadDirectSelection(hwnd, pid));
                    for (int i = 0; !read.IsCompleted && i < 150; i++) PumpFor(20);
                    Require(read.IsCompleted && read.Result == input.Text.Substring(6, length),
                        "direct editor selection length " + length);
                }
                input.SelectAll();
                var mismatch = System.Threading.Tasks.Task.Run(() => UiaCapture.ReadDirectSelection(hwnd, pid + 1));
                for (int i = 0; !mismatch.IsCompleted && i < 150; i++) PumpFor(20);
                Require(mismatch.IsCompleted && mismatch.Result == "", "reject a mismatched control owner");
                Require(ClipboardProtection.Sequence() == before, "direct selection changed the clipboard");
                Console.WriteLine("PASS direct edit control substring, single character, caret and mismatched PID");
            }
        }

        // Opt-in desktop test. Use synthetic results and in-memory history, never
        // send input to another app or copy selected text to the system clipboard.
        private static void TestToolbarHotkey()
        {
            HistoryStore.UsePreviewHistory();
            var config = new HelperConfig { AutoCapture = false, ToolbarTimeoutSeconds = 0 };
            var pt = new Native.POINT(350, 300);
            using (var output = new MemoryStream())
            using (var host = new HostBridge(Stream.Null, output, null, null))
            using (var controller = new SelectionController(host, config, Theme.Light))
            {
                var bar = controller.Toolbar;
                var view = bar.View;
                int first = controller.BeginCapture(pt, CaptureTrigger.Hotkey, "test");
                Require(bar.IsShown && !view.TranslateButton.IsEnabled && !view.CopyButton.IsEnabled &&
                    view.HistoryButton.IsEnabled, "instant history while awaiting selection");
                controller.ApplyConfig(config.Clone());
                controller.CompleteCapture(first, "selected", "test");
                Require(view.TranslateButton.IsEnabled && view.CopyButton.IsEnabled, "manual selection with auto capture off");
                view.SetFeedback(ToolbarFeedback.Copied);
                int next = controller.BeginCapture(pt, CaptureTrigger.Hotkey, "test");
                controller.CompleteCapture(first, "stale", "test");
                controller.CompleteCapture(next, "  \n ", "test");
                Require((int)controller.DevState()["selectionLength"] == 0 && view.Feedback == ToolbarFeedback.None,
                    "no previous selection or copy feedback");
                controller.DevClick("toolbar-translate");
                controller.DevClick("toolbar-copy");
                Require(bar.IsShown && controller.Card == null && view.Feedback == ToolbarFeedback.None &&
                    output.Length == 0, "empty toolbar ignores selection actions");
                controller.DevClick("toolbar-history");
                controller.CompleteCapture(next, "late", "test");
                Require(!bar.IsShown && controller.Card != null && controller.Card.IsOpen && output.Length == 0,
                    "history opens without a model request, late result ignored");
                controller.DevClick("outside-click");
                int oldWps = controller.BeginCapture(pt, CaptureTrigger.Hotkey, "et");
                Require(controller.Policy.Update(new System.Collections.Generic.Dictionary<string, object> {
                    { "revision", controller.Policy.Snapshot()["revision"] }, { "action", "set" },
                    { "app", CapturePolicy.WpsGroup }, { "value", "off" }
                }) == null, "add WPS group exclusion");
                controller.RulesChanged();
                controller.CompleteCapture(oldWps, "late", "et");
                Require(!bar.IsShown, "disabling WPS cancels pending reads");
                foreach (string viewer in new[] { "FoxitPDFEditor", "FoxitReader" })
                {
                    int allowed = controller.BeginCapture(pt, CaptureTrigger.Hotkey, viewer);
                    controller.CompleteCapture(allowed, "fixture", viewer);
                    Require(view.TranslateButton.IsEnabled && view.CopyButton.IsEnabled, "normal selection for " + viewer);
                    Require(controller.Policy.RecordFailure(viewer, SelectionStatus.Timeout), "pause simulated viewer");
                }
                foreach (string name in new[] { "wps", "et", "WPP", "FoxitPDFEditor", "FoxitReader" })
                {
                    int disabled = controller.BeginCapture(pt, CaptureTrigger.Hotkey, name);
                    controller.CompleteCapture(disabled, "ignored", name);
                    Require(bar.IsShown && view.HistoryButton.IsEnabled && !view.TranslateButton.IsEnabled &&
                        !view.CopyButton.IsEnabled, "history only for " + name);
                    int drag = controller.BeginCapture(pt, CaptureTrigger.Drag, name);
                    controller.CompleteCapture(drag, "ignored", name);
                    Require(!bar.IsShown, "disabled automatic capture for " + name);
                }
                int other = controller.BeginCapture(pt, CaptureTrigger.Hotkey, "test");
                controller.CompleteCapture(other, "selected", "test");
                Require(view.TranslateButton.IsEnabled && view.CopyButton.IsEnabled, "other apps unaffected by WPS setting");
                int automatic = controller.BeginCapture(pt, CaptureTrigger.Drag, "test");
                controller.CompleteCapture(automatic, "", "test");
                Require(!bar.IsShown, "empty mouse gesture stays hidden");
                int pending = controller.BeginCapture(pt, CaptureTrigger.Hotkey, "test");
                controller.DevClick("outside-click");
                controller.CompleteCapture(pending, "stale", "test");
                Require(!bar.IsShown && !view.CopyButton.IsEnabled, "no late result after dismissal");
                controller.DevSimulateSelection("selected again", pt.X, pt.Y, true);
                Require(bar.IsShown && view.CopyButton.IsEnabled, "next selection restores actions");
                controller.BeginScreenshotSession();
                controller.Shortcut.Pressed();
                Require(!bar.IsShown, "screenshot isolation");
                controller.EndScreenshotSession();
                controller.TogglePauseLocal();
                controller.Shortcut.Pressed();
                Require(!bar.IsShown, "paused hotkey stays inactive");
            }
            Console.WriteLine("PASS manual toolbar, late results, history, dismissal and isolation");
        }

        private static void TestToolbarTimeout()
        {
            var config = new HelperConfig();
            Require(config.ToolbarTimeoutSeconds == 10, "default toolbar time");
            HelperConfig.ApplyFrom(config, Json.ParseObject(@"{""toolbarTimeoutSeconds"":1}"));
            Require(config.Clone().ToolbarTimeoutSeconds == 1, "live toolbar time");
            foreach (string bad in new[] { "-1", "3601", "0.5", "null" })
                HelperConfig.ApplyFrom(config, Json.ParseObject(@"{""toolbarTimeoutSeconds"":" + bad + "}"));
            Require(config.ToolbarTimeoutSeconds == 1, "invalid toolbar time");
            int hides = 0;
            var timer = new ToolbarTimer(delegate { hides++; });
            timer.Show(config.ToolbarTimeoutSeconds);
            PumpFor(550);
            timer.Show(1);
            PumpFor(600);
            Require(hides == 0, "old deadline should not hide a new selection");
            PumpFor(600);
            Require(hides == 1, "toolbar must hide once");
            timer.Show(1);
            timer.UpdateTimeout(0);
            PumpFor(1150);
            Require(hides == 1, "zero disables dismissal");
            timer.UpdateTimeout(1);
            PumpFor(100);
            Require(hides == 2, "live timeout uses original show time");
            timer.Show(0);
            timer.ShowCopyFeedback(true);
            timer.UpdateTimeout(30);
            PumpFor(1150);
            Require(hides == 3, "copy feedback has its own timeout");
            timer.Show(1);
            timer.Stop();
            PumpFor(1100);
            Require(hides == 3, "toolbar closed before deadline");
            Console.WriteLine("PASS toolbar timeout, new selection, never hide, live update, copy and cancellation");
        }

        private static void TestPinZoom()
        {
            string original = UiText.Language;
            UiText.SetLanguage("zh-CN");
            var source = PinManager.MakeDevPattern(1000, 500);
            using (var manager = new PinManager(null, new HelperConfig(), null, null, null))
            {
                var pin = new PinWindow(manager, 1, source, 100, 90, 0.8, "test");
                pin.HistoryFilePath = "synthetic"; // Never persist to the user's screenshot history.
                var root = (Grid)pin.Content;
                var image = (Image)root.Children[0];
                var shadow = image.Effect;
                var badge = (Viewbox)root.Children[2];
                var label = (TextBlock)((Border)badge.Child).Child;
                Require(label.Text == "大小: 80%" && !badge.IsHitTestVisible, "initial pin size");
                foreach (string code in UiText.Languages)
                {
                    UiText.SetLanguage(code);
                    pin.RefreshLanguage();
                    Require(label.Text.Contains("80") && label.FlowDirection == UiText.Direction, "pin size " + code);
                }
                UiText.SetLanguage("en-US");
                pin.RefreshLanguage();
                Require(label.Text == "Size: 80%", "live pin language");
                var surface = new Rect(pin.Left, pin.Top, pin.Width, pin.Height);
                double originalLayout = root.Width;
                int previousWidth = pin.WidthPx;
                bool stable = true;
                EventHandler checkFrame = delegate
                {
                    if (pin.LeftPx != 100 || pin.TopPx != 90 || pin.WidthPx < previousWidth || pin.WidthPx > 968 ||
                        new Rect(pin.Left, pin.Top, pin.Width, pin.Height) != surface) stable = false;
                    if (pin.WidthPx < 968 && (root.Width != originalLayout ||
                        Math.Abs(image.RenderTransform.Value.M11 * 800 - pin.WidthPx) > 0.01))
                        stable = false;
                    previousWidth = pin.WidthPx;
                };
                CompositionTarget.Rendering += checkFrame;
                pin.DevWheel(60, false);
                pin.DevWheel(60, false);
                pin.DevWheel(120, false);
                Require(pin.WidthPx == 800 && image.Effect == null, "coalesce wheel deltas before the next frame");
                PumpFor(220);
                CompositionTarget.Rendering -= checkFrame;
                Require(stable && new Rect(pin.Left, pin.Top, pin.Width, pin.Height) == surface,
                    "zoom must progress without overshoot, repeated layout or moving the window");
                Require(image.RenderTransform.Value.IsIdentity && root.Margin == new Thickness(0),
                    "settled pin must use native layout");
                Require(pin.WidthPx == 968 && pin.HeightPx == 484 && label.Text == "Size: 97%", "pin zoom target");
                Require(pin.LeftPx == 100 && pin.TopPx == 90, "wheel zoom keeps the top left fixed");
                Require(image.Effect == shadow && RenderOptions.GetBitmapScalingMode(image) == BitmapScalingMode.HighQuality,
                    "pin quality restored");
                Require(ReferenceEquals(pin.LogicalImage, source) && ReferenceEquals(image.Source, source), "pin export stays original");
                pin.DevWheel(-120, true);
                Require(pin.PinOpacity == 0.95 && label.Text == "Size: 97%", "opacity leaves zoom alone");
                pin.DevWheel(-240, false);
                pin.DevDragBegin(300, 390);
                pin.DevDragEnd();
                Require(pin.WidthPx == 800 && pin.LeftPx == 100 && pin.TopPx == 90, "finish zoom before dragging");
                foreach (int delta in new[] { -600, 240, 360, 840, -840 })
                {
                    pin.DevWheel(delta, false);
                    PumpFor(220);
                    Require(pin.LeftPx == 100 && pin.TopPx == 90 && pin.Left == surface.Left && pin.Top == surface.Top,
                        "resizing the image or its surface must not shift the top left");
                }
                Require(pin.WidthPx == 800, "round trip zoom");
                pin.DevWheel(12000, false);
                pin.DevKey("1");
                Require(pin.ScaleFactor == PinWindow.MaxScale && label.Text == "Size: 400%" && pin.WidthPx == 2000,
                    "rotate at maximum zoom");
                pin.DevWheel(-12000, false);
                PumpFor(220);
                Require(pin.ScaleFactor == PinWindow.MinScale && label.Text == "Size: 10%", "minimum zoom");
                int left = pin.LeftPx, top = pin.TopPx;
                Require(PinPlacement.IsOnScreen(left, top, pin.WidthPx, pin.HeightPx, PinPlacement.WorkAreas()),
                    "rotated pin must still be reachable after shrinking");
                pin.DevKey("+");
                PumpFor(220);
                Require(pin.WidthPx == 55 && pin.LeftPx == left && pin.TopPx == top, "keyboard zoom keeps top left");
                pin.DevResetSizeAndOpacity();
                PumpFor(180);
                Require(pin.LeftPx == left && pin.TopPx == top && pin.ScaleFactor == 1 && pin.PinOpacity == 1 && label.Text == "Size: 100%" &&
                    image.Effect == shadow, "no pending animation after reset");
                pin.DevKey("-");
                pin.Close();
                Require(image.Effect == shadow, "close stops pin animation");
            }
            UiText.SetLanguage(original);
            Console.WriteLine("PASS pin zoom, fixed top left, reset, display quality and localized size");
        }

        private static void TestPinPlacement()
        {
            var workArea = new Native.RECT { Left = -1920, Top = 400, Right = 0, Bottom = 1440 };
            var centered = PinPlacement.Centered(new Native.POINT(-900, 800), workArea, 301, 151);
            Require(centered.X == -1050 && centered.Y == 725, "center odd-sized image on the current pointer");
            var topLeft = PinPlacement.Centered(new Native.POINT(-1919, 401), workArea, 800, 450);
            Require(topLeft.X == -1920 && topLeft.Y == 400, "keep image inside top and left edges");
            var bottomRight = PinPlacement.Centered(new Native.POINT(-1, 1460), workArea, 800, 450);
            Require(bottomRight.X == -800 && bottomRight.Y == 990, "avoid adjacent monitor and taskbar");
            var wide = PinPlacement.Centered(new Native.POINT(-960, 420), workArea, 2560, 600);
            Require(wide.X == -2240 && wide.Y == 400, "oversized width stays centered if it covers work area");
            var large = PinPlacement.Centered(new Native.POINT(-1, 401), workArea, 2560, 1500);
            Require(large.X == -1920 && large.Y == -60, "maximize visible pixels of oversized image near corner");

            var areas = new[] { new System.Drawing.Rectangle(-1920, 400, 1920, 1040),
                                new System.Drawing.Rectangle(0, 0, 2560, 1400) };
            int x = -500, y = 50;
            Require(!PinPlacement.IsOnScreen(x, y, 200, 100, areas), "gap between offset monitors");
            PinPlacement.KeepVisible(ref x, ref y, 200, 100, areas);
            Require(x == -500 && y == 360, "nearest grip in a monitor gap");
            x = -1800; y = 420;
            PinPlacement.KeepVisible(ref x, ref y, 200, 100, areas);
            Require(x == -1800 && y == 420, "negative monitor coordinates are valid");
            x = 2559; y = 1399;
            PinPlacement.KeepVisible(ref x, ref y, 23, 37, areas);
            Require(x == 2537 && y == 1363, "keep tiny pins fully visible above the taskbar");
            x = 500; y = -1000;
            PinPlacement.KeepVisible(ref x, ref y, 500, 1060, areas);
            Require(y == -1000, "preserve top left while 60 pixels are visible");
            PinPlacement.KeepVisible(ref x, ref y, 100, 130, areas);
            Require(x == 500 && y == -70, "shrink leaves exactly 60 pixels on screen");

            using (var manager = new PinManager(null, new HelperConfig(), null, null, null))
            {
                var work = PinPlacement.WorkAreas()[0];
                var pin = new PinWindow(manager, 1, PinManager.MakeDevPattern(646, 1171),
                    work.Left + 100, work.Top + 100, 2, "test");
                pin.HistoryFilePath = "synthetic";
                pin.DevDragBegin(200, 200);
                pin.DevDragMove(200, -50000);
                pin.DevDragEnd();
                var screens = PinPlacement.WorkAreas();
                int highest = work.Top;
                foreach (var screen in screens) highest = Math.Min(screen.Top, highest);
                Require(pin.TopPx + pin.HeightPx >= highest + 60, "drag grip");
                pin.DevWheel(-12000, false);
                PumpFor(250);
                Require(pin.ScaleFactor == 0.1 && pin.TopPx + pin.HeightPx >= highest + 60 &&
                    PinPlacement.IsOnScreen(pin.LeftPx, pin.TopPx, pin.WidthPx, pin.HeightPx, screens),
                    "rapid wheel shrink after dragging above the screen");
                pin.Close();
            }
            Console.WriteLine("PASS pin visibility, small pins, monitor gaps and rapid shrink after dragging");
        }

        private static void TestOversizedPin()
        {
            using (var manager = new PinManager(null, new HelperConfig(), null, null, null))
            {
                var pin = new PinWindow(manager, 1, PinManager.MakeDevPattern(646, 1171), 300, -340, 1, "test");
                pin.HistoryFilePath = "synthetic";
                try
                {
                    // Layout alone can report the full height even when Windows clips the HWND.
                    IntPtr hwnd = new WindowInteropHelper(pin).EnsureHandle();
                    pin.DevWheel(12000, false);
                    pin.DevDragBegin(400, 100);
                    pin.DevDragEnd();
                    Native.RECT actual = Native.GetWindowRectSafe(hwnd);
                    Require(!pin.IsVisible && pin.HeightPx == 4684 && actual.Top + pin.ShadowPadPx == -340 &&
                        actual.Height >= pin.HeightPx + 2 * pin.ShadowPadPx, "tall pin clipped at the desktop height");
                    pin.DevKey("1");
                    actual = Native.GetWindowRectSafe(hwnd);
                    Require(pin.WidthPx == 4684 && actual.Width >= pin.WidthPx + 2 * pin.ShadowPadPx &&
                        actual.Height >= pin.HeightPx + 2 * pin.ShadowPadPx, "rotated pin clipped by the window");
                }
                finally { pin.Close(); }
            }
            Console.WriteLine("PASS full native window bounds for tall and rotated pins at 400%");
        }

        private static void TestPinRecallOrder()
        {
            string dir = Path.Combine(Path.GetTempPath(), "dsh-pin-recall-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var cfg = new HelperConfig { PinSaveDir = dir, PinHistoryRetention = "forever" };
                var image = PinManager.MakeDevPattern(50, 30);
                byte[] png = ScreenCaptureService.EncodePng(image);
                string[] files = new string[5];
                for (int i = 0; i < files.Length; i++)
                    files[i] = Path.Combine(dir, "DSH_PinHistory_2026-12-21_08-58-06-00" + i + ".png");
                using (var manager = new PinManager(null, cfg, null, null, null))
                {
                    // The oldest pin is closed last. A newer copy is then saved to disk.
                    foreach (int i in new[] { 2, 0 })
                    {
                        File.WriteAllBytes(files[i], png);
                        var pin = new PinWindow(manager, i + 1, image, 75, 50, 0.8, "screenshot");
                        pin.HistoryFilePath = files[i];
                        pin.RestoreOpacity(0.65);
                        pin.Close();
                    }
                    File.WriteAllBytes(files[3], png);
                    File.WriteAllBytes(files[1], png);
                    File.WriteAllBytes(files[4], png);
                    manager.ReserveForTest(files[4]); // Still open.
                    var entries = manager.InspectRecall();
                    Require(entries.Count == 4, "skip open pins and deduplicate cached files");
                    for (int i = 0; i < entries.Count; i++)
                        Require(entries[i].HistoryPath == files[3 - i], "capture order at " + i);
                    var cached = entries[1];
                    Require(ReferenceEquals(cached.Image, image) && cached.Opacity == 0.65, "cache image and opacity");
                    manager.ReserveForTest(files[3]);
                    Require(manager.InspectRecall()[0].HistoryPath == files[2], "next press skips restored file");
                }
                using (var manager = new PinManager(null, cfg, null, null, null))
                {
                    var entries = manager.InspectRecall();
                    Require(entries.Count == files.Length && entries[0].HistoryPath == files[4], "restart from newest PNG");
                }
            }
            finally { Directory.Delete(dir, true); }
            Console.WriteLine("PASS pin recall by capture time across closed pins and saved screenshots");
        }

        private static void TestPinRecallWindows()
        {
            string dir = Path.Combine(Path.GetTempPath(), "dsh-recall-ui-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var cfg = new HelperConfig { PinSaveDir = dir, PinHistoryRetention = "forever" };
                using (var manager = new PinManager(null, cfg, null, null, null))
                {
                    var screen = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
                    int x = screen.Left + 40, y = screen.Top + 40;
                    var work = new Native.RECT { Left = x, Top = y, Right = x + 600, Bottom = y + 400 };
                    string path = manager.SaveScreenshotHistory(PinManager.MakeDevPattern(560, 160), "test").GetAwaiter().GetResult();
                    Require(File.Exists(path), "synthetic pin history");
                    manager.RestoreNextPin(new Native.POINT(x + 300, y + 170), work);
                    PumpFor(70);
                    var pin = manager.PinByIndex(0);
                    Require(pin != null && pin.LeftPx == x + 20 && pin.TopPx == y + 90 &&
                        pin.ScaleFactor == 1 && pin.WidthPx == 560 && pin.HeightPx == 160, "disk pin at 100%");
                    foreach (int delta in new[] { 12000, -12000 })
                    {
                        pin.RestoreOpacity(0.65);
                        pin.DevWheel(delta, false);
                        PumpFor(250);
                        Require(pin.ScaleFactor == (delta > 0 ? 4.0 : 0.1), "zoom before close");
                        pin.Close();
                        bool right = delta > 0;
                        var point = right ? new Native.POINT(x + 599, y + 399) : new Native.POINT(x, y);
                        manager.RestoreNextPin(point, work);
                        PumpFor(70);
                        pin = manager.PinByIndex(0);
                        Require(pin != null && pin.HistoryFilePath == path && pin.PinOpacity == 0.65 &&
                            pin.ScaleFactor == 1 && pin.WidthPx == 560 && pin.HeightPx == 160, "cached pin at 100%");
                        var window = Native.GetWindowRectSafe(new WindowInteropHelper(pin).Handle);
                        Require(window.Left + pin.ShadowPadPx == x + (right ? 40 : 0) &&
                            window.Top + pin.ShadowPadPx == y + (right ? 240 : 0), "visible pixels follow the new pointer");
                    }
                    pin.DevWheel(12000, false);
                    PumpFor(250);
                    Require(pin.RecoverIfOffscreen(new[] { new System.Drawing.Rectangle(-50000, -50000, 10, 10) }) &&
                        pin.ScaleFactor == 1 && pin.WidthPx == 560 && pin.HeightPx == 160 && pin.PinOpacity == 0.65,
                        "offscreen recovery resets zoom and preserves opacity");
                }
            }
            finally { Directory.Delete(dir, true); }
            Console.WriteLine("PASS disk, zoomed, reduced and offscreen pins return at 100% on recall");
        }

        private static void TestPinRecallAfterDeletedHistoryFile()
        {
            string dir = Path.Combine(Path.GetTempPath(), "dsh-pin-delete-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var cfg = new HelperConfig { PinSaveDir = dir, PinHistoryRetention = "forever" };
                var image = PinManager.MakeDevPattern(50, 30);
                byte[] png = ScreenCaptureService.EncodePng(image);
                string oldFile = Path.Combine(dir, "DSH_PinHistory_2026-12-21_08-58-06-001.png");
                string newFile = Path.Combine(dir, "DSH_PinHistory_2026-12-21_08-58-06-002.png");
                File.WriteAllBytes(oldFile, png);
                File.WriteAllBytes(newFile, png);
                using (var manager = new PinManager(null, cfg, null, null, null))
                {
                    foreach (string file in new[] { oldFile, newFile })
                    {
                        var pin = new PinWindow(manager, 1, image, 75, 50, 0.8, "screenshot");
                        pin.HistoryFilePath = file;
                        pin.Close();
                    }
                    Require(manager.InspectRecall().Count == 2, "closed pins cached before deletion");
                    File.Delete(newFile);
                    var entries = manager.InspectRecall();
                    Require(entries.Count == 1 && entries[0].HistoryPath == oldFile,
                        "deleted cached file must leave pin recall history");
                    File.Delete(oldFile);
                    Require(manager.InspectRecall().Count == 0, "empty pin-history must not recall cached files");
                }
            }
            finally { Directory.Delete(dir, true); }
            Console.WriteLine("PASS pin recall ignores deleted history files");
        }


        private static void TestPinRecallAfterHistoryDirectoryChange()
        {
            string root = Path.Combine(Path.GetTempPath(), "dsh-pin-dir-" + Guid.NewGuid().ToString("N"));
            string oldDir = Path.Combine(root, "old");
            string newDir = Path.Combine(root, "new");
            Directory.CreateDirectory(oldDir);
            Directory.CreateDirectory(newDir);
            try
            {
                var cfg = new HelperConfig { PinSaveDir = oldDir, PinHistoryRetention = "forever" };
                var image = PinManager.MakeDevPattern(50, 30);
                string oldFile = Path.Combine(oldDir, "DSH_PinHistory_2026-12-21_08-58-06-001.png");
                File.WriteAllBytes(oldFile, ScreenCaptureService.EncodePng(image));
                using (var manager = new PinManager(null, cfg, null, null, null))
                {
                    var pin = new PinWindow(manager, 1, image, 75, 50, 0.8, "screenshot");
                    pin.HistoryFilePath = oldFile;
                    pin.Close();
                    Require(manager.InspectRecall().Count == 1, "cached pin belongs to its original history folder");
                    cfg.PinSaveDir = newDir;
                    Require(manager.InspectRecall().Count == 0,
                        "cached pin from the old history folder must not be recalled");
                }
            }
            finally { Directory.Delete(root, true); }
            Console.WriteLine("PASS pin recall only uses the current history folder");
        }

        private static void TestLanguages()
        {
            HistoryStore.UsePreviewHistory();
            string original = UiText.Language;
            var toolbar = new ToolbarView(Theme.Light);
            var card = new CardView(Theme.Light, true);
            card.SetSource("Source 123");
            card.SetTargetChoice("ja");
            card.ApplyDone("Result 456", "model", "日文");
            var editor = Editor(Pattern());
            var video = Editor(Pattern());
            Drag(video, 60, 80, 1000, 550);
            video.DevClickButton("video-mode");
            video.Options.Gif = true;
            int count = 0;
            foreach (var name in typeof(UiText).Assembly.GetManifestResourceNames())
            {
                if (!name.StartsWith("i18n.") || !name.EndsWith(".json")) continue;
                string code = name.Substring(5, name.Length - 10);
                UiText.SetLanguage(code);
                Require(UiText.Language == code, "language resource " + code);
                toolbar.RefreshLanguage();
                card.RefreshLanguage();
                editor.RefreshLanguage();
                video.RefreshLanguage();
                var videoRoot = (FrameworkElement)video.Content;
                videoRoot.UpdateLayout();
                var switcher = FindVisual<RecordingModeSwitch>(videoRoot);
                Require(UiText.Rec("gifSilent").Contains("GIF") && ((string)switcher.ToolTip).Contains(UiText.Rec("record")),
                    "localized silent GIF and switch " + code);
                var pair = (StackPanel)VisualTreeHelper.GetParent(switcher);
                var row = (Grid)((StackPanel)((Border)pair.Children[1]).Child).Children[0];
                Require(!row.Children[4].IsEnabled && !row.Children[5].IsEnabled &&
                    (string)((Grid)row.Children[4]).ToolTip == UiText.Rec("gifSilent"), "GIF on language change " + code);
                Require(System.Windows.Automation.AutomationProperties.GetName(toolbar.TranslateButton)
                    == UiText.T("translate"), "toolbar " + code);
                Require(card.LanguageButtonText == UiText.T("target.ja-JP") &&
                    UiText.Target("auto", "日文") == card.LanguageButtonText, "legacy target " + code);
                Require(card.SourceText == "Source 123" && card.ResultText == "Result 456", "card content " + code);
                Require(editor.HintText.Contains(UiText.T("captureHint")), "editor " + code);
                Require((toolbar.FlowDirection == FlowDirection.RightToLeft) ==
                    (code == "ar" || code == "fa" || code == "ur"), "direction " + code);
                count++;
            }
            editor.Close();
            video.Close();
            TestTargetPicker(card);
            Require(count == 66, "language count " + count);
            UiText.SetLanguage("unknown");
            Require(UiText.T("translate") == "Translate", "fallback language");
            UiText.SetLanguage(original);
            Console.WriteLine("PASS language switching in toolbar, translation card and editor (" + count + ")");
        }

        private static void TestTargetPicker(CardView card)
        {
            UiText.SetLanguage("zh-CN");
            string selected = null;
            var menu = new TargetLanguageMenu(Theme.Light, "auto", delegate(string c) { selected = c; }, delegate { });
            Require(menu.MatchCount == 67 && menu.CurrentCode == "auto", "target list");
            menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Require(menu.DesiredSize.Height <= 395, "target menu height");
            foreach (var code in UiText.Languages)
            {
                menu.Query = code.ToUpperInvariant();
                menu.Accept();
                Require(selected == code && CardView.IsTargetLanguage(code), "target code " + code);
                card.SetTargetChoice(code);
                Require(card.LanguageButtonText == UiText.T("target." + code), "card target " + code);
                menu.Query = UiText.NativeName(code);
                Require(menu.MatchCount > 0, "native target " + code);
                menu.Query = UiText.EnglishName(code);
                Require(menu.MatchCount > 0, "English target " + code);
            }
            menu.Query = "英文";
            Require(menu.CurrentCode == "en-US", "Chinese synonym");
            menu.Query = "ja";
            Require(menu.CurrentCode == "ja-JP", "legacy search");
            menu.Query = "葡萄牙语";
            Require(menu.MatchCount == 2, "regional target");
            string first = menu.CurrentCode;
            menu.Move(1);
            Require(menu.CurrentCode != first, "move down");
            menu.Move(-1);
            Require(menu.CurrentCode == first, "move up");
            menu.Query = "not-a-language";
            selected = null;
            menu.Accept();
            Require(selected == null && menu.MatchCount == 0, "empty search");
            card.SetTargetChoice("auto");
            card.ShowLoading();
            Require(card.LanguageButtonText.Contains("简体中文"), "auto follows UI");
            card.ApplyStatus("thinking", "zh-CN", "简体中文", "test");
            card.ApplyDone("Result", "test", "简体中文");
            var entry = HistoryStore.Record("", "Original", card.ResultText, "auto", card.TargetLabel, "test", card.ResolvedTarget);
            UiText.SetLanguage("ja-JP");
            card.ShowHistory(entry, "auto");
            Require(card.LanguageButtonText.Contains(UiText.T("target.zh-CN")), "saved automatic target");
            card.ShowLoading();
            Require(card.LanguageButtonText.Contains(UiText.T("target.ja-JP")), "new automatic target");
            card.ShowStopped();
            Console.WriteLine("PASS 66 translation targets, menu filtering, regions, legacy choices and automatic history");
        }

        private static void TestOutsideSelection()
        {
            var w = Editor(Pattern());
            try
            {
                w.DevPointerDown(40, 30);
                w.DevPointerUp(40, 30);
                Require(!w.HasSelection && !w.ToolbarVisible && w.HintText.Length > 0, "first click stays unselected");
                Drag(w, 100, 120, 800, 620);
                foreach (bool video in new[] { false, true })
                {
                    if (video) w.DevClickButton("video-mode");
                    var original = w.SelectionPx;
                    w.DevPointerDown(30, 20);
                    Require(!w.ToolbarVisible && w.IsDragging, "outside press begins reselection");
                    w.DevPointerUp(30, 20);
                    Require(w.SelectionPx == original && w.ToolbarVisible && w.HandleCount == 8 && w.VideoMode == video,
                        "outside click restores the selection and mode");
                    Drag(w, 40, 50, 80, 50);
                    Require(w.SelectionPx == original, "zero-height drag restores the selection");
                    w.DevPointerDown(20, 20);
                    w.DevPointerMove(410, 380);
                    ((UIElement)w.Content).RaiseEvent(new System.Windows.Input.MouseEventArgs(Mouse.PrimaryDevice, 0)
                        { RoutedEvent = UIElement.LostMouseCaptureEvent });
                    Require(!w.IsDragging && w.ToolbarVisible && w.SelectionPx == original, "interrupted reselection");
                    int right = video ? 1180 : 1100;
                    Drag(w, right, 700, 200, 180);
                    Require(w.SelectionPx == new Int32Rect(200, 180, right - 200, 520) && w.ToolbarVisible,
                        "drag outside replaces region");
                }
                Console.WriteLine("PASS outside click, interrupted drag and reselection in screenshot and recording modes");
            }
            finally { w.CloseSilently(); }
        }

        private static void TestOverlay()
        {
            var frame = Pattern();
            var w = Editor(frame);
            try
            {
                Require(!w.AllowsTransparency && w.WindowStyle == WindowStyle.None, "overlay window style");
                w.DevPointerDown(100, 120);
                for (int i = 0; i < 100; i++) w.DevPointerMove(350 + i, 270 + i);
                w.DevPointerUp(950, 620);
                Require(w.SelectionPx == new Int32Rect(100, 120, 850, 500) && w.HandleCount == 8 &&
                    w.ToolbarVisible && w.InfoText == "850 × 500 px", "late mouse up when selecting");
                w.DevPointerDown(950, 620);
                w.DevPointerMove(910, 580);
                w.DevPointerUp(900, 570);
                Require(w.SelectionPx == new Int32Rect(100, 120, 800, 450), "late mouse up when resizing");
                w.DevPointerDown(500, 350);
                w.DevPointerUp(550, 400);
                Require(w.SelectionPx == new Int32Rect(150, 170, 800, 450) && w.InfoText == "800 × 450 px",
                    "move without MouseMove");
                w.DevActivateTool("rectangle");
                w.DevToggleShapeFill();
                Drag(w, 50, 250, 350, 420);
                var view = Render((FrameworkElement)w.Content, Width, Height, 1);
                Require(Pixel(view, 220, 320) == Colors.Red && Math.Abs(Pixel(view, 100, 320).R - 138) <= 1,
                    "annotation crosses the mask");
                Require(Pixel(view, 450, 350).G == 200 && Math.Abs(Pixel(view, 25, 350).G - 108) <= 1,
                    "background brightness");
                var result = ScreenshotAnnotationRenderer.RenderExport(frame, w.SelectionPx, w.GetAnnotationsCopy());
                Require(result.PixelWidth == 800 && result.PixelHeight == 450 && Pixel(result, 5, 150) == Colors.Red &&
                    Pixel(result, 400, 150).G == 200, "export origin and brightness");
                w.DevActivateTool("eraser");
                Drag(w, 180, 290, 300, 290);
                result = ScreenshotAnnotationRenderer.RenderExport(frame, w.SelectionPx, w.GetAnnotationsCopy());
                Require(Pixel(result, 70, 120) == Pixel(frame, 220, 290) && Pixel(result, 70, 150) == Colors.Red,
                    "eraser restores source");
                w.DevActivateTool("text");
                Require(w.TextFontFamily == "Segoe UI", "initial text font");
                w.DevPointerDown(550, 268);
                Require(w.DevSetTextAndCommit("DSH") && w.AnnotationCount == 3, "text commit");
                result = ScreenshotAnnotationRenderer.RenderExport(frame, w.SelectionPx, w.GetAnnotationsCopy());
                Require(ScreenCaptureService.EncodePng(result).Length > 100, "export PNG");
            }
            finally { w.CloseSilently(); }
        }

        private static T FindVisual<T>(DependencyObject root) where T : DependencyObject
        {
            T candidate = root as T;
            if (candidate != null) return candidate;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                candidate = FindVisual<T>(VisualTreeHelper.GetChild(root, i));
                if (candidate != null) return candidate;
            }
            return null;
        }

        private static void TestSwitchGeometry()
        {
            string previous = UiText.Language;
            BitmapSource image = Pattern();
            try
            {
                foreach (double scale in new double[] { 1, 1.5, 2, 2.5 })
                for (int corner = 0; corner < 4; corner++)
                {
                    UiText.SetLanguage(corner == 0 ? "zh-CN" : corner == 1 ? "en-US" : corner == 2 ? "de-DE" : "ar");
                    var w = Editor(image);
                    try
                    {
                        var root = (FrameworkElement)w.Content;
                        var size = new Size(Width / scale, Height / scale);
                        root.Measure(size); root.Arrange(new Rect(size)); root.UpdateLayout();
                        int x = corner % 2 == 0 ? 0 : Width - 260;
                        int y = corner < 2 ? 0 : Height - 188;
                        Drag(w, x, y, x + 260, y + 188);
                        root.UpdateLayout();
                        var track = FindVisual<RecordingModeSwitch>(root);
                        Require(track != null && track.CornerRadius.TopLeft == 8, "switch shape");
                        var pair = (StackPanel)VisualTreeHelper.GetParent(track);
                        var layers = (Grid)track.Child;
                        var top = (Border)layers.Children[1];
                        var clip = (RectangleGeometry)top.Clip;
                        var label = FindVisual<TextBlock>(top);
                        var start = track.TranslatePoint(new Point(), root);
                        Point original = label.TranslatePoint(new Point(), root);
                        Require(clip.RadiusX == 5 && clip.Rect.Width == 62 && clip.Rect.Height == 27, "rounded slider");
                        track.Press(34);
                        track.DragTo(68);
                        Require(clip.Rect.X == 34 && label.TranslatePoint(new Point(), root) == original, "stationary label while dragging");
                        track.Release(108);
                        root.UpdateLayout();
                        var bar = (Border)pair.Children[1];
                        Point location = bar.TranslatePoint(new Point(), root);
                        Require(w.VideoMode && track.TranslatePoint(new Point(), root) == start, "drag selects video, stable position");
                        Require(Math.Abs(location.X - start.X - track.ActualWidth - 8) < .5 && bar.CornerRadius.TopRight == 8 &&
                            Math.Abs(location.Y - start.Y) < .5, "two rounded panels and transparent gap");
                        Require(start.X >= 0 && start.Y >= 0 && location.X + bar.ActualWidth <= size.Width + 1 &&
                            location.Y + bar.ActualHeight <= size.Height + 1, "panels stay on screen " + corner + " " + scale);
                        Require((bar.ActualHeight > 40) == (scale == 2.5), "compact wrap");
                        var actions = RecordingActions(bar);
                        foreach (var button in actions)
                            Require(Math.Abs(button.ActualWidth - 31.5) < 1 && Math.Abs(button.ActualHeight - 31) < 1,
                                "recording action hit size at " + scale);
                        track.Press(22); track.Release(22);
                        Require(!w.VideoMode && track.TranslatePoint(new Point(), root) == start, "click returns to shot");
                    }
                    finally { w.CloseSilently(); }
                }
                Console.WriteLine("PASS click/drag, stationary text, 8 DIP gap, corners and wrapping at 100/150/200/250 percent");
            }
            finally { UiText.SetLanguage(previous); }
        }

        private static Border[] RecordingActions(Border bar)
        {
            var lines = ((StackPanel)bar.Child).Children;
            var items = ((Grid)lines[lines.Count - 1]).Children;
            var exit = (Border)items[items.Count - 2];
            var start = (Border)items[items.Count - 1];
            Require((string)exit.ToolTip == UiText.Rec("exit") && (string)start.ToolTip == UiText.Rec("start")
                && exit.Child is Viewbox && start.Child is Viewbox, "exit then start, icons only");
            var cross = FindVisual<System.Windows.Shapes.Path>(exit);
            var triangle = FindVisual<System.Windows.Shapes.Path>(start);
            Require(cross.Stroke != null && cross.Stroke == triangle.Fill && triangle.Stroke == null &&
                triangle.Data.FillContains(new Point(8, 8)), "solid play icon matches exit color");
            return new[] { exit, start };
        }

        private static void ClickOption(UIElement option)
        {
            option.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        }

        private static void TestGifControls(ScreenshotOverlayWindow w, FrameworkElement root, string previews)
        {
            var pair = (StackPanel)VisualTreeHelper.GetParent(FindVisual<RecordingModeSwitch>(root));
            Func<UIElementCollection> commands = delegate {
                return ((Grid)((StackPanel)((Border)pair.Children[1]).Child).Children[0]).Children;
            };
            int enumerations = 0;
            w.GetRecordingDevices = delegate { enumerations++; throw new InvalidOperationException(); };
            Require(w.Options.CurrentQuality == RecordingQuality.High &&
                FindVisual<TextBlock>(commands()[3]).Text == UiText.Rec("hd"), "default MP4 quality");
            w.Options.SpeakersId = "headphones";
            w.Options.MicrophoneId = "external";
            w.Options.Quality = RecordingQuality.Original;
            RecordingOptions requested = null;
            Action<RecordingOptions> capture = delegate(RecordingOptions o) { requested = o; };
            w.RecordingRequested += capture;
            ClickOption(commands()[1]);
            Require(w.Options.Gif && w.Options.CurrentQuality == RecordingQuality.High &&
                FindVisual<TextBlock>(commands()[3]).Text == UiText.Rec("hd"), "default GIF quality");
            w.Options.CurrentQuality = RecordingQuality.Standard;
            w.DevClickButton("mic"); w.DevClickButton("speaker");
            if (!string.IsNullOrEmpty(previews))
                File.WriteAllBytes(Path.Combine(previews, "gif.png"), ScreenCaptureService.EncodePng(Render(root, Width, Height, 1)));
            foreach (int index in new[] { 4, 5 })
            {
                var audio = (Grid)commands()[index];
                Require(!audio.IsEnabled && audio.Opacity < .5 && audio.Children.Count == 2 &&
                    (string)audio.ToolTip == UiText.Rec("gifSilent"), "disabled sound controls");
                foreach (UIElement child in audio.Children)
                {
                    Require(!child.IsEnabled, "disabled icon and device menu");
                    ClickOption(child);
                }
            }
            ClickOption(commands()[8]);
            w.RecordingRequested -= capture;
            Require(requested != null && requested.Gif && requested.CurrentQuality == RecordingQuality.Standard &&
                !requested.Microphone && !requested.Speakers &&
                requested.SpeakersId == "" && requested.MicrophoneId == "" && enumerations == 0, "silent GIF request");
            ClickOption(commands()[0]);
            Require(!w.Options.Gif && commands()[4].IsEnabled && commands()[5].IsEnabled &&
                w.Options.Microphone && !w.Options.Speakers && w.Options.MicrophoneId == "external" &&
                w.Options.SpeakersId == "headphones" && w.Options.CurrentQuality == RecordingQuality.Original &&
                w.Options.GifQuality == RecordingQuality.Standard, "restore MP4 choices");
            w.GetRecordingDevices = null;
            Console.WriteLine("PASS GIF disabled audio icons and arrows, no device enumeration, MP4 settings restored");
        }

        private static void TestRecordingToolbar()
        {
            string language = UiText.Language;
            UiText.SetLanguage("zh-CN");
            var frame = Pattern();
            var w = Editor(frame);
            int output = 0, record = 0, cancel = 0;
            w.CancelRequested += delegate { cancel++; };
            w.CopyRequested += delegate { output++; };
            w.SaveRequested += delegate { output++; };
            w.PinRequested += delegate { output++; };
            w.RecordingRequested += delegate { record++; };
            var root = (FrameworkElement)w.Content;
            try
            {
                Drag(w, 60, 80, 1000, 550);
                BitmapSource shot = Render(root, Width, Height, 1);
                double left = w.ToolbarLeftDip;
                Require(!w.VideoMode && Math.Abs(w.MainToolbarWidthDip - 564) < 1, "screenshot default and combined width");
                Require(w.DevClickButton("video-mode") && w.Options.Speakers && !w.Options.Microphone, "recording defaults");
                PumpFor(230);
                BitmapSource video = Render(root, Width, Height, 1);
                Require(w.ToolbarLeftDip == left && !w.StylePanelVisible, "stable toolbar anchor");
                string previews = Environment.GetEnvironmentVariable("DSH_TOOLBAR_PREVIEWS");
                if (!string.IsNullOrEmpty(previews))
                {
                    Directory.CreateDirectory(previews);
                    File.WriteAllBytes(Path.Combine(previews, "capture.png"), ScreenCaptureService.EncodePng(shot));
                    File.WriteAllBytes(Path.Combine(previews, "record.png"), ScreenCaptureService.EncodePng(video));
                }
                w.DevClickButton("copy"); w.DevClickButton("save"); w.DevClickButton("pin");
                Require(!w.TryPinFromShortcut() && output == 0, "no screenshot operations in video mode");
                w.DevClickButton("mic"); w.DevClickButton("speaker");
                root.UpdateLayout();
                var pair = (StackPanel)VisualTreeHelper.GetParent(FindVisual<RecordingModeSwitch>(root));
                var actions = RecordingActions((Border)pair.Children[1]);
                foreach (Border button in actions)
                {
                    Require(button.Background == Brushes.Transparent, "recording button default background");
                    button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
                    Require(((SolidColorBrush)button.Background).Color == Color.FromRgb(225, 225, 225) &&
                        (button == actions[0] ? actions[1] : actions[0]).Background == Brushes.Transparent, "hover only one icon");
                    button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseLeaveEvent });
                    Require(button.Background == Brushes.Transparent, "restore recording button background");
                    button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) {
                        RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                    Require(cancel == 1 && record == (button == actions[0] ? 0 : 1), "exit and start callbacks");
                }
                Require(record == 1 && w.Options.Microphone && !w.Options.Speakers, "audio controls and deliberate start");
                TestGifControls(w, root, previews);
                Require(record == 2, "one GIF request");
                Drag(w, 500, 350, 512, 365);
                var moved = w.SelectionPx;
                Require(w.DevClickButton("capture-mode") && moved.X == 72 && w.SelectionPx == moved, "share unannotated selection");
                w.DevActivateTool("blur");
                Drag(w, 240, 195, 650, 400);
                Drag(w, 700, 430, 810, 490);
                w.DevUndo();
                string draft = w.AnnotationSummary;
                for (int i = 0; i < 20; i++)
                {
                    Require(w.DevClickButton("video-mode") && w.AnnotationHandleCount == 0 && !w.StylePanelVisible, "hidden draft");
                    Drag(w, 360, 310, 380, 350);
                    Require(w.SelectionPx.X == moved.X + 20 && w.AnnotationSummary == draft, "only move the selection");
                    Require(w.DevClickButton("capture-mode") && w.SelectionPx == moved && w.CanRedo && w.ToolName == "Blur",
                        "restore annotation, region, active tool and redo");
                }
                w.DevClickButton("video-mode");
                w.DevClickButton("record-start");
                Require(record == 2 && w.HandleRecordingCancel(), "redaction must be acknowledged");
                Require(w.Options.Microphone && !w.Options.Speakers, "audio choices survive mode switch");
                w.DevClickButton("capture-mode");
                w.DevRedo();
                Require(w.AnnotationCount == 2, "redo restored");
                Console.WriteLine("PASS recording controls, 20 round trips, draft and redaction safety");
            }
            finally { w.CloseSilently(); UiText.SetLanguage(language); }
        }

        private static void TestRedaction()
        {
            var frame = Pattern();
            var w = Editor(frame);
            try
            {
                Drag(w, 80, 100, 1080, 670);
                w.DevActivateTool("blur");
                Drag(w, 250, 200, 850, 500);
                var mark = w.GetAnnotationsCopy()[0];
                Drawing original = mark.GetDrawing(frame);
                var result = ScreenshotAnnotationRenderer.RenderExport(frame, w.SelectionPx, w.GetAnnotationsCopy());
                int edge = Pixel(result, 520, 200).R;
                Require(edge > 128 && edge < 175 && Pixel(result, 450, 200).R == 0, "blur edge");
                Drag(w, 1080, 670, 1000, 620);
                Require(ReferenceEquals(original, mark.GetDrawing(frame)), "resize recalculated blur");
                w.DevWheel(120);
                Drawing changed = mark.GetDrawing(frame);
                Require(mark.WidthPx == 7 && !ReferenceEquals(changed, original), "strength did not invalidate");
                w.DevToggleVariant();
                Drawing mosaic = mark.GetDrawing(frame);
                Require(mark.Kind == ScreenshotTool.Mosaic && !ReferenceEquals(mosaic, changed), "change to mosaic");
                w.DevPointerDown(450, 300);
                w.DevPointerMove(453, 304);
                Drawing moved = mark.GetDrawing(frame);
                w.DevPointerUp(453, 304);
                Require(ReferenceEquals(moved, mark.GetDrawing(frame)), "release recalculated mosaic");
                Require(mark.X1 == 253 && mark.Y1 == 204 && !ReferenceEquals(mosaic, moved), "moving mosaic");
                w.DevPointerDown(853, 504);
                w.DevPointerUp(870, 503);
                Require(mark.X2 == 870 && !ReferenceEquals(moved, mark.GetDrawing(frame)), "resizing mosaic");
                // The block straddling the red edge covers columns 596..602.
                result = ScreenshotAnnotationRenderer.RenderExport(frame, w.SelectionPx, w.GetAnnotationsCopy());
                Require(Pixel(result, 516, 200).R == 109 && Pixel(result, 522, 200).R == 109, "mosaic block");
                Drawing first = mark.GetDrawing(frame);
                Drag(w, 130, 140, 225, 530);
                w.DevWheel(120);
                w.DevToggleVariant();
                Require(mark.Kind == ScreenshotTool.Mosaic && mark.WidthPx == 7 && ReferenceEquals(first, mark.GetDrawing(frame)),
                    "changing another mark invalidated the first");
                w.DevUndo();
                w.DevRedo();
                Require(w.AnnotationCount == 2 && w.ActiveAnnotationKind == "Blur", "undo/redo");
                Require(!ReferenceEquals(first, mark.GetDrawing(Pattern())), "drawing reused on different snapshot");
                Require(Pixel(frame, 599, 300).R == 0 && Pixel(frame, 600, 300).R == 255, "source mutated");
            }
            finally { w.CloseSilently(); }
        }
    }
}
