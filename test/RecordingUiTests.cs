// Optional WPF integration suite. Run the compiled RecordingTests.exe with
// DSH_TEST_RECORDING_UI=1 on a test desktop. Uses synthetic video and no sound.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace DshScreenKit
{
    internal static partial class RecordingTests
    {
        private static int RunUI()
        {
            int code = 1;
            var ui = new Thread(delegate()
            {
                using (var log = new StreamWriter(Path.Combine(output, "ui.log"), false))
                {
                    log.AutoFlush = true;
                    try
                    {
                        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                        UiText.SetLanguage("zh-CN");
                        TestControlBarLayout(log);
                        TestRecordingController(log, false);
                        TestRecordingController(log, true);
                        TestHotkeyAndFullScreen(log);
                        app.Shutdown();
                        code = 0;
                    }
                    catch (Exception ex) { log.WriteLine(ex); Console.Error.WriteLine(ex); }
                }
            });
            ui.SetApartmentState(ApartmentState.STA);
            ui.Start();
            ui.Join();
            return code;
        }

        private static void Pump(int ms)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        private static void Until(Func<bool> condition, string operation)
        {
            var clock = Stopwatch.StartNew();
            while (!condition())
            {
                Require(clock.ElapsedMilliseconds < 12000, "timeout " + operation);
                Pump(20);
            }
            Pump(60);
        }

        private static Window CaptureHud(string name, Rectangle excluded)
        {
            Window found = null;
            foreach (Window w in Application.Current.Windows)
            {
                if (!w.IsVisible || w is ScreenshotOverlayWindow) continue;
                var bounds = RecordingArea.RectangleOf(Native.GetWindowRectSafe(new WindowInteropHelper(w).Handle));
                Require(excluded.IsEmpty || !excluded.IntersectsWith(bounds), "HUD inside recording " + name);
                if (bounds.Width > 60 && bounds.Height > 20) found = w;
            }
            Require(found != null && PreviewRenderer.SnapshotWindow(found, Path.Combine(output, name + ".png")), "HUD " + name);
            return found;
        }

        private static void TestControlBarLayout(TextWriter log)
        {
            var screen = Forms.Screen.PrimaryScreen.Bounds;
            var area = new Rectangle(screen.Left + 20, screen.Top + 20, 320, 240);
            Rectangle monitor;
            uint dpi;
            Require(RecordingArea.MonitorFor(area, out monitor, out dpi), "test monitor");
            using (var hud = new RecordingHud(area, monitor, dpi))
            {
                foreach (string language in new[] { "en-US", "zh-CN" })
                {
                    UiText.SetLanguage(language);
                    double stopX = 0;
                    foreach (bool paused in new[] { false, true })
                    {
                        Require(hud.Controls(paused, TimeSpan.TicksPerHour, delegate { }, delegate { }), "fit control bar");
                        Pump(60);
                        var bar = CaptureHud(language + (paused ? "-paused" : "-running"), area);
                        var card = (Border)bar.Content;
                        var row = (StackPanel)card.Child;
                        var stop = (DshButton)row.Children[row.Children.Count - 1];
                        double x = stop.PointToScreen(new System.Windows.Point()).X;
                        double gap = (card.ActualWidth - row.ActualWidth) / 2;
                        Require(bar.ActualWidth < 340 && gap >= 4 && gap <= 14, "compact side margins " + gap);
                        Require(((TextBlock)row.Children[1]).Text == "01:00:00" && stop.Label == UiText.Rec("stop"),
                            "hour timer and stop label");
                        if (paused) Require(Math.Abs(x - stopX) <= 1, "pause moved stop button");
                        stopX = x;
                        log.WriteLine("PASS {0} paused={1} width={2:0.#} DIP side gap={3:0.#} DIP",
                            language, paused, bar.ActualWidth, gap);
                    }
                }
                foreach (string language in new[] { "en-US", "de-DE", "ml", "zh-CN" })
                {
                    UiText.SetLanguage(language);
                    hud.Result(new RecordingResult { Path = "Recording_20261221_123456.gif", Duration = TimeSpan.TicksPerSecond });
                    Pump(60);
                    CheckResultActions((Border)CaptureHud(language + "-saved", Rectangle.Empty).Content, log);
                }
            }
        }

        private static void CheckResultActions(Border card, TextWriter log)
        {
            var stack = (StackPanel)card.Child;
            var row = (StackPanel)((Viewbox)stack.Children[stack.Children.Count - 1]).Child;
            Require(row.Children.Count == 3, "play, open folder and close");
            var first = (DshButton)row.Children[0];
            var last = (DshButton)row.Children[2];
            // Measure the actual button edges, including the Viewbox transform and layout rounding.
            var origin = new System.Windows.Point();
            double left = first.PointToScreen(origin).X - card.PointToScreen(origin).X;
            double right = card.PointToScreen(new System.Windows.Point(card.ActualWidth, 0)).X
                - last.PointToScreen(new System.Windows.Point(last.ActualWidth, 0)).X;
            Require(left >= 0 && right >= 0 && Math.Abs(left - right) <= 2,
                "save actions not centered: left=" + left + " right=" + right);
            log.WriteLine("PASS {0} save actions, left={1:0.#} px right={2:0.#} px", UiText.Language, left, right);
        }

        private static DshButton CheckCountdown(string name, Rectangle area)
        {
            Window outline = null, panel = null;
            foreach (Window w in Application.Current.Windows)
            {
                if (!w.IsVisible || w is ScreenshotOverlayWindow) continue;
                var border = w.Content as Border;
                Require(border != null, "unexpected overlay during countdown");
                if (border.Child == null) outline = w;
                else panel = w;
            }
            Require(outline != null && panel != null, "countdown and selection both visible");
            var hwnd = new WindowInteropHelper(outline).Handle;
            var frame = (Border)outline.Content;
            Require(RecordingArea.RectangleOf(Native.GetWindowRectSafe(hwnd)) == area &&
                frame.Background == null && frame.BorderBrush != null && frame.BorderThickness.Left > 0 &&
                (Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64() & Native.WS_EX_TRANSPARENT) != 0,
                "hollow, click-through frame without shading");
            var card = (Border)panel.Content;
            var items = ((StackPanel)card.Child).Children;
            var clock = (TextBlock)items[0];
            var hint = (TextBlock)items[1];
            var cancel = (DshButton)items[2];
            var bg = ((System.Windows.Media.SolidColorBrush)card.Background).Color;
            Require(bg.A > 0 && bg.A < 255 && bg.R == 0 && bg.G == 0 && bg.B == 0 &&
                card.CornerRadius.TopLeft == 8 && card.ActualWidth <= 301 && card.ActualHeight < 186 &&
                clock.Foreground == System.Windows.Media.Brushes.White && clock.Text == "3" &&
                hint.Foreground == clock.Foreground && cancel.Label == UiText.Rec("cancelCount"),
                "compact, translucent rounded countdown with white text and cancel");
            Require(hint.Text.Contains(area == Forms.Screen.PrimaryScreen.Bounds ? UiText.Rec("fullscreen") : "Alt+Q") &&
                hint.Text.Contains(UiText.Rec("tray")), "original stop and tray instructions");
            Require(PreviewRenderer.SnapshotWindow(panel, Path.Combine(output, name + ".png")) &&
                PreviewRenderer.SnapshotWindow(outline, Path.Combine(output, name + "-frame.png")), "countdown preview");
            return cancel;
        }

        private static Forms.ContextMenuStrip OpenMenu(TrayService tray)
        {
            var menu = (Forms.ContextMenuStrip)typeof(TrayService).GetField("_nativeMenu",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tray);
            var args = new CancelEventArgs(true);
            typeof(Forms.ToolStripDropDown).GetMethod("OnOpening", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(menu, new object[] { args });
            Require(!args.Cancel && menu.Items.Count > 0, "first right click");
            return menu;
        }

        private static void TestHotkeyAndFullScreen(TextWriter log)
        {
            var config = new HelperConfig { ScreenshotEnabled = true, Enabled = false };
            var screen = Forms.Screen.PrimaryScreen.Bounds;
            int files = Directory.GetFiles(output, "*.mp4").Length;
            using (var selection = new SelectionController(null, config, Theme.Light))
            using (var shots = new ScreenshotController(null, config, selection, null))
            {
                int snapshots = 0, begins = 0;
                shots.Capture = delegate
                {
                    snapshots++;
                    var surface = new System.Windows.Media.Imaging.WriteableBitmap(screen.Width, screen.Height,
                        96, 96, System.Windows.Media.PixelFormats.Bgr32, null);
                    surface.Freeze();
                    return new ScreenCaptureSnapshot { Image = surface, Backend = "synthetic",
                        Bounds = new Native.RECT { Left = screen.Left, Top = screen.Top, Right = screen.Right, Bottom = screen.Bottom } };
                };
                var recording = shots.Recording;
                recording.CreateSession = delegate(RecordingOptions options, Rectangle region, Rectangle monitor)
                {
                    begins++;
                    Require(region == screen && !options.HasAudio, "full screen selection");
                    Require(options.CurrentQuality == RecordingQuality.Standard, "per-selection quality override");
                    Require(options.Folder == (begins == 1 ? Path.Combine(output, "retry") : output),
                        "per-selection override or current recording preference missing");
                    return new RecordingSession(options, new Rectangle(0, 0, 320, 240),
                        delegate { return new Signals(); }, null);
                };
                // Route through the actual screenshot hotkey handler without registering
                // system shortcuts or injecting keystrokes into another application.
                Action press = delegate { shots.OnHotkey(false); };
                Action video = delegate { shots.OnHotkey(true); };
                press();
                Pump(80);
                var editor = (ScreenshotOverlayWindow)shots.OverlayWindow;
                Require(editor != null && !editor.VideoMode && selection.ScreenshotActive, "Alt+Q when translation off");
                Require(editor.Options.CurrentQuality == RecordingQuality.High && editor.Options.GifQuality == RecordingQuality.High,
                    "default recording quality");
                editor.Options.CurrentQuality = RecordingQuality.Standard;
                editor.DevPointerDown(0, 0);
                editor.DevPointerUp(screen.Width, screen.Height);
                editor.DevClickButton("video-mode");
                editor.DevClickButton("speaker");
                config.RecordingSaveDir = Path.Combine(output, "before");
                editor.Options.Folder = Path.Combine(output, "retry");
                editor.DevClickButton("record-start");
                Require(editor.StatusText == UiText.Rec("stopUnavailable") && begins == 0, "no stop path");
                recording.TrayAvailable = delegate { return true; };
                editor.DevClickButton("record-start");
                Until(delegate { return recording.State == RecordingState.Ready && !editor.IsVisible; }, "full screen cancel");
                CheckCountdown("fullscreen-countdown", screen);
                Require(shots.IsActive && !shots.TryPinFromShortcut(), "Alt+W gated during countdown");
                press();
                Until(delegate { return !recording.Active && editor.IsVisible; }, "Alt+Q cancel");
                Require(editor.VideoMode && shots.IsActive && selection.ScreenshotActive, "stay in video");
                editor.Options.Folder = null;
                config.RecordingSaveDir = output;
                config.DefaultRecordingQuality = RecordingQuality.Original;
                editor.DevClickButton("record-start");
                Until(delegate { return recording.State == RecordingState.Running && shots.OverlayWindow == null; }, "full screen");
                config.RecordingSaveDir = Path.Combine(output, "after");
                Require(shots.IsActive && selection.ScreenshotActive && !shots.TryPinFromShortcut() && !shots.DevStart(),
                    "input gate after transfer");
                foreach (Window w in Application.Current.Windows) Require(!w.IsVisible, "full screen HUD visible");
                shots.StartFromTray();
                Pump(300);
                press();
                press();
                Until(delegate { return !shots.IsActive; }, "Alt+Q stop");
                Require(!selection.ScreenshotActive && snapshots == 1 && begins == 2 &&
                    Directory.GetFiles(output, "*.mp4").Length == files + 1, "one save and selection gate released");
                press();
                Require(shots.IsActive && shots.OverlayWindow != null && snapshots == 2, "hotkey restored");
                var next = ((ScreenshotOverlayWindow)shots.OverlayWindow).Options;
                Require(next.CurrentQuality == RecordingQuality.Original && next.GifQuality == RecordingQuality.High,
                    "new selection reads preference, GIF capped at HD");
                press();
                Require(!shots.IsActive && !selection.ScreenshotActive, "ordinary capture cancel");
                video();
                Pump(80);
                editor = (ScreenshotOverlayWindow)shots.OverlayWindow;
                Require(editor != null && !editor.ToolbarVisible && !editor.HasSelection, "Alt+R awaits area");
                editor.DevPointerDown(30, 40);
                editor.DevPointerMove(560, 375);
                Require(!editor.ToolbarVisible, "no toolbar during drag");
                editor.DevPointerUp(560, 375);
                Require(editor.VideoMode && editor.ToolbarVisible && editor.InfoText.Contains(UiText.Rec("ready"))
                    && !recording.Active && begins == 2 && !shots.TryPinFromShortcut(), "Alt+R selects recording without starting");
                var rect = editor.SelectionPx;
                Require(editor.DevClickButton("capture-mode") && editor.SelectionPx == rect && !editor.VideoMode,
                    "direct recording can switch back to screenshot");
                Require(editor.DevClickButton("video-mode") && editor.SelectionPx == rect, "can switch back to recording");
                video();
                Require(!shots.IsActive && !selection.ScreenshotActive, "Alt+R cancels selection");
                press();
                Require(!((ScreenshotOverlayWindow)shots.OverlayWindow).VideoMode, "Alt+Q stays in screenshot mode");
                press();
                log.WriteLine("PASS Alt+R opens the recording toolbar after selection, Alt+Q still opens screenshots");
                log.WriteLine("PASS Alt+Q start/cancel/stop, Alt+W suppression, full screen stop guard, no HUD, translation gate restored");
            }
        }

        private static void TestRecordingController(TextWriter log, bool gif)
        {
            var config = new HelperConfig();
            var screen = Forms.Screen.PrimaryScreen.Bounds;
            var bounds = new Native.RECT { Left = screen.Left + 20, Top = screen.Top + 20,
                Right = screen.Left + 980, Bottom = screen.Top + 600 };
            var area = new Rectangle(bounds.Left + 40, bounds.Top + 60, 320, 240);
            var editor = new ScreenshotOverlayWindow(PinManager.MakeDevPattern(960, 580), bounds,
                Theme.Light, true, 6, 30, "Segoe UI");
            int released = 0, created = 0, captures = 0;
            using (var controller = new RecordingController(null, delegate { return "Alt+Q"; },
                delegate { released++; }, null))
            using (var tray = new TrayService(delegate { return Theme.Light; }, delegate { return config; },
                delegate { return false; }, delegate { }, delegate { return true; }, null,
                delegate { }, delegate { }, delegate { return 0; }, delegate { return false; }, delegate { }, delegate { }))
            {
                tray.AttachRecording(controller);
                foreach (string language in new[] { "en-US", "zh-CN" })
                {
                    UiText.SetLanguage(language);
                    tray.Refresh();
                    var header = OpenMenu(tray).Items[0];
                    Require(header.Text.StartsWith(UiText.T("appTitle").Replace("&", "&&") + " · "),
                        "tray title and literal ampersand " + language);
                }
                controller.CreateSession = delegate(RecordingOptions options, Rectangle region, Rectangle monitor)
                {
                    created++;
                    Require(!options.HasAudio && monitor == screen && region == area, "test preflight");
                    return new RecordingSession(options, region, delegate { captures++; return new Signals(); }, null);
                };
                editor.Options.Speakers = false;
                editor.Options.Folder = output;
                editor.RecordingRequested += delegate(RecordingOptions options) { controller.Start(editor, options, area); };
                editor.ShowForScreenshot();
                Pump(100);
                editor.DevPointerDown(40, 60);
                editor.DevPointerMove(360, 300);
                editor.DevPointerUp(360, 300);
                editor.DevActivateTool("arrow");
                editor.DevPointerDown(70, 90);
                editor.DevPointerUp(300, 250);
                editor.DevClickButton("video-mode");
                Require(editor.AnnotationCount == 1 && editor.VideoMode, "annotation draft");
                Int32Rect selection = editor.SelectionPx;
                controller.Start(editor, editor.Options, new Rectangle(screen.Left, screen.Top, 3, 2));
                Require(!controller.Active && created == 0 && editor.StatusText == UiText.Rec("tiny"), "tiny selection");
                controller.Start(editor, editor.Options, new Rectangle(Forms.SystemInformation.VirtualScreen.Right - 150, screen.Top, 320, 240));
                Require(!controller.Active && created == 0 && editor.StatusText == UiText.Rec("single"), "outside displays");
                int files = Directory.GetFiles(output, "*.mp4").Length;
                editor.DevClickButton("record-start");
                editor.DevClickButton("record-start");
                Until(delegate { return controller.State == RecordingState.Ready && !editor.IsVisible; }, "countdown");
                CheckCountdown("countdown", area).PerformClick();
                Until(delegate { return !controller.Active && editor.IsVisible; }, "return to draft");
                Require(created == 1 && captures == 0 && released == 0 && editor.VideoMode && editor.AnnotationCount == 1 &&
                    editor.SelectionPx == selection && Directory.GetFiles(output, "*.mp4").Length == files, "cancel draft");
                log.WriteLine("PASS first tray opening, single display and size, countdown cancel, no files or capture, draft restored");
                var create = controller.CreateSession;
                controller.CreateSession = delegate(RecordingOptions options, Rectangle r, Rectangle monitor)
                {
                    return new RecordingSession(options, r, delegate { throw new InvalidOperationException("opened screen"); },
                        delegate(bool mic, string id) { throw new AudioDeviceException(mic, new UnauthorizedAccessException()); });
                };
                editor.DevClickButton("mic");
                editor.DevClickButton("record-start");
                Until(delegate { return !controller.Active; }, "mic failure");
                Require(editor.IsVisible && editor.VideoMode && editor.AnnotationCount == 1 && editor.StatusIsError &&
                    editor.StatusText.Contains(UiText.Rec("mic")) && Directory.GetFiles(output, "*.mp4").Length == files,
                    "permission failure preserves selection");
                editor.DevClickButton("mic");
                controller.CreateSession = create;
                log.WriteLine("PASS simulated microphone denial keeps the selection editable and leaves no files");
                string extension = gif ? ".gif" : ".mp4";
                if (gif)
                {
                    files = Directory.GetFiles(output, "*.gif").Length;
                    editor.Options.Gif = editor.Options.Speakers = editor.Options.Microphone = true;
                }
                var watch = Stopwatch.StartNew();
                editor.DevClickButton("record-start");
                Until(delegate { return controller.State == RecordingState.Running; }, "begin");
                Require(watch.ElapsedMilliseconds >= 3000 && captures == 1 && released == 0 && !editor.IsVisible, "countdown handoff");
                Pump(160);
                CaptureHud("controls", area);
                controller.MenuOpening(area.Location, new System.Drawing.Size(180, 100));
                Pump(100);
                Require(controller.State == RecordingState.Paused && !controller.Paused, "auto-pause");
                controller.MenuClosed();
                Until(delegate { return controller.State == RecordingState.Running; }, "menu resume");
                Pump(180);
                var menu = OpenMenu(tray);
                Require(menu.Items.Count == 4 && menu.Items[2].Text == UiText.Rec("pause"), "tray recording menu");
                menu.Items[2].PerformClick();
                controller.MenuClosed();
                Until(delegate { return controller.Paused; }, "tray pause");
                CaptureHud("paused", area);
                menu = OpenMenu(tray);
                Require(menu.Items[2].Text == UiText.Rec("resume"), "tray paused menu");
                menu.Items[2].PerformClick();
                controller.MenuClosed();
                Until(delegate { return controller.State == RecordingState.Running; }, "tray resume");
                Pump(250);
                controller.TogglePause();
                Until(delegate { return controller.Paused; }, "pause");
                OpenMenu(tray).Items[3].PerformClick();
                controller.MenuClosed();
                controller.Stop();
                Until(delegate { return !controller.Active; }, "save");
                var saved = (Border)CaptureHud(gif ? "saved-gif" : "saved-mp4", Rectangle.Empty).Content;
                Require(saved.Background == Theme.Dark.CardBg && saved.BorderBrush == Theme.Dark.CardBorder, "dark save notification");
                CheckResultActions(saved, log);
                var complete = Directory.GetFiles(output, "*" + extension);
                Require(released == 1 && complete.Length == files + 1, "save and release once");
                Require(Directory.GetFiles(output, "*.part" + extension).Length == 0, "no partial");
                controller.DismissResult();
                log.WriteLine("PASS " + extension + " countdown, live and paused HUD, menu hold, pause/resume, stop from pause, result");
                if (gif)
                {
                    string dir = Path.Combine(output, Guid.NewGuid().ToString("N"));
                    var pending = new RecordingFiles(dir, true);
                    File.Copy(complete[0], pending.Temporary, true);
                    tray.CheckRecordings(dir);
                    Until(delegate { return OpenMenu(tray).Items[3].Text == UiText.Rec("unfinished"); }, "unfinished menu");
                    var entry = (Forms.ToolStripMenuItem)OpenMenu(tray).Items[3];
                    var sub = (Forms.ToolStripMenuItem)entry.DropDownItems[0];
                    Require(sub.DropDownItems.Count == 3 && sub.DropDownItems[2].Text == UiText.Rec("cleanup"), "recovery actions");
                    sub.DropDownItems[0].PerformClick();
                    Until(delegate { return Directory.GetFiles(dir, "Recording_*.gif").Length == 1 &&
                        OpenMenu(tray).Items[3].Text != UiText.Rec("unfinished"); }, "tray recovery");
                    log.WriteLine("PASS tray recovery and refresh");
                }
            }
        }
    }
}
