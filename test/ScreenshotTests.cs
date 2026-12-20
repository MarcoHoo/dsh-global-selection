// Compiled alongside native/src by native/build.ps1 -TestScreenshots.
// Uses synthetic pixels only. Does not show a window, read the desktop, touch
// the clipboard, register global hotkeys, or start the helper.
using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshGlobalSelection
{
    internal static class ScreenshotTests
    {
        private const int Width = 1200, Height = 780;

        [STAThread]
        public static int Main()
        {
            try
            {
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                TestToolbarTimeout();
                TestLanguages();
                TestPinZoom();
                TestMask(1);
                TestMask(1.5);
                TestMask(2);
                TestDetachedCrop();
                TestOverlay();
                TestRedaction();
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
                var pin = new PinWindow(manager, 1, source, -600, 90, 0.8, "test");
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
                pin.DevWheel(60, false, -400, 390);
                pin.DevWheel(60, false, -400, 390);
                pin.DevWheel(120, false, -400, 390);
                Require(pin.WidthPx == 800 && image.Effect == null, "coalesce wheel deltas before the next frame");
                PumpFor(220);
                Require(pin.WidthPx == 968 && pin.HeightPx == 484 && label.Text == "Size: 97%", "pin zoom target");
                Require(pin.LeftPx == -642 && pin.TopPx == 27, "pin off-centre anchor");
                Require(image.Effect == shadow && RenderOptions.GetBitmapScalingMode(image) == BitmapScalingMode.HighQuality,
                    "pin quality restored");
                Require(ReferenceEquals(pin.LogicalImage, source) && ReferenceEquals(image.Source, source), "pin export stays original");
                pin.DevWheel(-120, true, 0, 0);
                Require(pin.PinOpacity == 0.95 && label.Text == "Size: 97%", "opacity leaves zoom alone");
                pin.DevWheel(-240, false, -400, 390);
                pin.DevDragBegin(-400, 390);
                pin.DevDragEnd();
                Require(pin.WidthPx == 800 && pin.LeftPx == -600 && pin.TopPx == 90, "finish zoom before dragging");
                pin.DevWheel(12000, false, -400, 390);
                pin.DevKey("1");
                Require(pin.ScaleFactor == PinWindow.MaxScale && label.Text == "Size: 400%" && pin.WidthPx == 2000,
                    "rotate at maximum zoom");
                pin.DevWheel(-12000, false, pin.LeftPx + 10, pin.TopPx + 10);
                PumpFor(220);
                Require(pin.ScaleFactor == PinWindow.MinScale && label.Text == "Size: 10%", "minimum zoom");
                pin.DevKey("+");
                pin.DevResetSizeAndOpacity();
                PumpFor(180);
                Require(pin.ScaleFactor == 1 && pin.PinOpacity == 1 && label.Text == "Size: 100%" &&
                    image.Effect == shadow, "no pending animation after reset");
                pin.DevKey("-");
                pin.Close();
                Require(image.Effect == shadow, "close stops pin animation");
            }
            UiText.SetLanguage(original);
            Console.WriteLine("PASS pin zoom, anchoring, reset, display quality and localized size");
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
