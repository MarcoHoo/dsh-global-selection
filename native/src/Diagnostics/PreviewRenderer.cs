// PreviewRenderer.cs - offscreen WPF rendering used for visual QA and for live
// screenshots in --dev mode (RenderTargetBitmap of the real views). Also used by
// the hidden "--render-previews <dir>" developer mode.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    internal static class PreviewRenderer
    {
        public static int Run(string output)
        {
            try
            {
                return PreviewRenderer.RenderAll(output);
            }
            catch (Exception ex)
            {
                try
                {
                    Directory.CreateDirectory(output);
                    File.WriteAllText(Path.Combine(output, "preview-error.txt"), ex.ToString());
                }
                catch { }
                return 1;
            }
        }

        public const string SampleSource =
            "The morning light slips through the curtains and lands softly on the desk, as if the whole room is slowly waking up.";

        private const string SampleLongSource =
            "The morning light slips through the curtains and lands softly on the desk, as if the whole room is slowly waking up. Outside the window the street is still quiet; a cyclist passes, a baker lifts the shutter, and somewhere a kettle begins to sing.\n\n"
            + "She opens the notebook to the page she left unfinished the night before. The sentence in the middle of the page has been waiting for her: it is too long to read at a glance, too important to skim, and it deserves a little more room than the small source box allows.\n\n"
            + "So she drags the little handle at the bottom of the source frame downward, and the original text unfolds line by line while the translation settles calmly underneath. Nothing is hidden, nothing needs a scrollbar, and the whole passage can be read in one steady breath.";

        private const string SamplePartial =
            "清晨的光线穿过窗帘，轻轻落在书桌上，仿佛整个房间都在慢慢苏醒。\n\n新的一天从这一刻开始：一杯热茶、一页书，还有窗外";

        public const string SampleDone =
            "清晨的光线穿过窗帘，轻轻落在书桌上，仿佛整个房间都在慢慢苏醒。\n\n新的一天从这一刻开始：一杯热茶、一页书，还有窗外偶尔传来的鸟鸣，都让时间变得温柔起来。\n\n愿你在忙碌之中，也能留住这样一段安静的晨光。";

        private const string SampleLong =
            "翻译并不是把一种语言机械地替换成另一种语言，而是在两种表达习惯之间重新搭建一座桥。好的译文既要忠实于原文的意思，也要符合目标语言的节奏与语感，让读者读起来自然、顺畅。\n\n"
            + "当我们在屏幕上划选一段文字时，真正需要的往往不是逐字逐句的直译，而是一个准确、简洁、随时可以使用的解释。它应该出现在手边，不打断思路；它应该清晰易读，也方便复制。\n\n"
            + "This sample paragraph is intentionally long so the result area reaches its maximum height and scrolls. The card should stay inside the monitor work area, never grow past its maximum height, and the auto-scroll logic should follow the end while streaming.\n\n"
            + "如果用户向上滚动阅读前面的内容，自动跟随应当暂停，避免把阅读位置强行拉回末尾；当用户再次滚动到底部时，跟随可以恢复。";

        private const string SampleError = "网络连接超时，未能连接到翻译服务。请检查网络或 DeepSeek Harness 的模型设置后重试。";

        public static int RenderAll(string outDir)
        {
            Directory.CreateDirectory(outDir);
            HistoryStore.UsePreviewHistory();
            StringBuilder report = new StringBuilder();
            report.AppendLine("Offscreen WPF preview render (RenderTargetBitmap at 144 DPI / 150% scale)");
            report.AppendLine();

            Palette[] palettes = new Palette[] { Theme.Dark, Theme.Light };
            for (int pi = 0; pi < palettes.Length; pi++)
            {
                Palette p = palettes[pi];
                string theme = p.Name;

                // ---- toolbar variants ----
                ToolbarView tv = new ToolbarView(p);
                Render(tv, Path.Combine(outDir, "toolbar-" + theme + ".png"), 0, report, "toolbar-" + theme);
                tv.SetSelectionAvailable(false);
                Render(tv, Path.Combine(outDir, "toolbar-" + theme + "-empty.png"), 0, report, "toolbar-" + theme + "-empty");
                tv.SetSelectionAvailable(true);
                tv.SetFeedback(ToolbarFeedback.Copied);
                Render(tv, Path.Combine(outDir, "toolbar-" + theme + "-copied.png"), 0, report, "toolbar-" + theme + "-copied");
                tv.SetFeedback(ToolbarFeedback.CopyFailed);
                Render(tv, Path.Combine(outDir, "toolbar-" + theme + "-failed.png"), 0, report, "toolbar-" + theme + "-failed");

                // ---- card: loading ----
                CardView cv = NewCard(p, true);
                cv.SetSource(SampleSource);
                cv.ShowLoading();
                Render(cv, Path.Combine(outDir, "card-" + theme + "-loading.png"), CardView.WindowWidth, report, "card-" + theme + "-loading");

                // ---- card: streaming ----
                cv.ApplyStatus("thinking", "zh", "简体中文", "deepseek-flash");
                cv.ApplyDelta(SamplePartial);
                Render(cv, Path.Combine(outDir, "card-" + theme + "-streaming.png"), CardView.WindowWidth, report, "card-" + theme + "-streaming");

                // ---- card: done ----
                cv.ApplyDone(SampleDone, "deepseek-flash", "简体中文");
                cv.RefreshHistory("preview-1");
                Render(cv, Path.Combine(outDir, "card-" + theme + "-done.png"), CardView.WindowWidth, report, "card-" + theme + "-done");

                // ---- card: error ----
                CardView ce = NewCard(p, true);
                ce.SetSource(SampleSource);
                ce.ShowLoading();
                ce.ApplyStatus("thinking", "zh", "简体中文", "deepseek-flash");
                ce.ApplyError(SampleError);
                Render(ce, Path.Combine(outDir, "card-" + theme + "-error.png"), CardView.WindowWidth, report, "card-" + theme + "-error");

                // ---- card: stopped with partial content ----
                CardView cs = NewCard(p, true);
                cs.SetSource(SampleSource);
                cs.ShowLoading();
                cs.ApplyStatus("translating", "zh", "简体中文", "deepseek-flash");
                cs.ApplyDelta(SamplePartial);
                cs.ShowStopped();
                Render(cs, Path.Combine(outDir, "card-" + theme + "-stopped.png"), CardView.WindowWidth, report, "card-" + theme + "-stopped");

                // ---- card: stopped before any text ----
                CardView cs0 = NewCard(p, true);
                cs0.SetSource(SampleSource);
                cs0.ShowLoading();
                cs0.ShowStopped();
                Render(cs0, Path.Combine(outDir, "card-" + theme + "-stopped-empty.png"), CardView.WindowWidth, report, "card-" + theme + "-stopped-empty");

                // ---- card: no source block ----
                CardView cn = NewCard(p, false);
                cn.SetSource(SampleSource);
                cn.ShowLoading();
                cn.ApplyStatus("thinking", "en", "English", "deepseek-flash");
                cn.ApplyDone("The morning light slips through the curtains and lands softly on the desk, as if the whole room is slowly waking up.", "deepseek-flash", "English");
                Render(cn, Path.Combine(outDir, "card-" + theme + "-nosource.png"), CardView.WindowWidth, report, "card-" + theme + "-nosource");

                // ---- card: long translation (scroll area) ----
                CardView cl = NewCard(p, true);
                cl.SetSource(SampleSource);
                cl.ShowLoading();
                cl.ApplyStatus("translating", "zh", "简体中文", "deepseek-flash");
                cl.ApplyDelta(SampleLong);
                Render(cl, Path.Combine(outDir, "card-" + theme + "-long.png"), CardView.WindowWidth, report, "card-" + theme + "-long");
                cl.ApplyDone(SampleLong, "deepseek-flash", "简体中文");
                Render(cl, Path.Combine(outDir, "card-" + theme + "-long-done.png"), CardView.WindowWidth, report, "card-" + theme + "-long-done");

                // ---- card: long source with the resizable 原文 box dragged taller ----
                CardView csrc = NewCard(p, true);
                csrc.SetSource(SampleLongSource);
                csrc.SetSourceHeight(180);
                csrc.ShowLoading();
                csrc.ApplyStatus("thinking", "zh", "简体中文", "deepseek-flash");
                csrc.ApplyDelta(SampleLong);
                csrc.ApplyDone(SampleLong, "deepseek-flash", "简体中文");
                csrc.RefreshHistory("preview-1");
                // Fixed at the real window cap (568 DIP outer) so both the tall source box
                // and the long translation overflow and show the bottom fade-out.
                Render(csrc, Path.Combine(outDir, "card-" + theme + "-source-expanded.png"), CardView.WindowWidth, report, "card-" + theme + "-source-expanded", 568);

                // ---- tray menu ----
                try
                {
                    TrayMenuWindow tm = new TrayMenuWindow(p, true, false, SettingDefaults.DefaultHotkey, null, null, true, SettingDefaults.DefaultScreenshotHotkey, null);
                    FrameworkElement content = tm.Content as FrameworkElement;
                    if (content != null)
                    {
                        tm.Content = null; // detach so the shadow margin is rendered by a wrapper
                        System.Windows.Controls.Grid trayHost = new System.Windows.Controls.Grid();
                        trayHost.Background = Brushes.Transparent;
                        trayHost.Children.Add(content);
                        Render(trayHost, Path.Combine(outDir, "tray-" + theme + ".png"), 0, report, "tray-" + theme);
                    }
                }
                catch (Exception ex)
                {
                    report.AppendLine("tray-" + theme + ": skipped (" + ex.GetType().Name + ": " + ex.Message + ")");
                }
            }

            try { File.WriteAllText(Path.Combine(outDir, "previews.txt"), report.ToString(), new UTF8Encoding(false)); }
            catch { }
            return 0;
        }

        private static CardView NewCard(Palette p, bool showSource)
        {
            CardView cv = new CardView(p, showSource);
            cv.SetShowSource(showSource);
            return cv;
        }

        private static void Render(FrameworkElement el, string path, double fixedWidth, StringBuilder report, string label, double fixedHeight = double.NaN)
        {
            try
            {
                if (fixedWidth > 0) el.Width = fixedWidth; // fixed-width cards; auto-width views keep their own Width
                el.Height = fixedHeight > 0 ? fixedHeight : double.NaN;
                Size avail = new Size(fixedWidth > 0 ? fixedWidth : double.PositiveInfinity, fixedHeight > 0 ? fixedHeight : double.PositiveInfinity);
                for (int pass = 0; pass < 3; pass++)
                {
                    el.Measure(avail);
                    Size desired = el.DesiredSize;
                    el.Arrange(new Rect(0, 0, Math.Max(1, desired.Width), Math.Max(1, desired.Height)));
                    el.UpdateLayout();
                }
                double w = el.ActualWidth, h = el.ActualHeight;
                double dpi = 144.0;
                int pw = Math.Max(1, (int)Math.Ceiling(w * dpi / 96.0));
                int ph = Math.Max(1, (int)Math.Ceiling(h * dpi / 96.0));
                RenderTargetBitmap rtb = new RenderTargetBitmap(pw, ph, dpi, dpi, PixelFormats.Pbgra32);
                rtb.Render(el);
                PngBitmapEncoder enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    enc.Save(fs);
                }
                report.AppendLine(label + ": dip=" + w.ToString("0.##") + "x" + h.ToString("0.##") + " px=" + pw + "x" + ph);
            }
            catch (Exception ex)
            {
                report.AppendLine(label + ": FAILED " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        // ------------------------------------------------------------------
        // live snapshots (used by --dev "dev-snapshot" while the real windows are shown)
        // ------------------------------------------------------------------
        public static List<string> SnapshotLive(SelectionController controller, string dir, string target, string name)
        {
            List<string> files = new List<string>();
            if (controller == null || string.IsNullOrEmpty(dir)) return files;
            Directory.CreateDirectory(dir);
            string prefix = string.IsNullOrEmpty(name) ? "" : name + "-";
            if (target == "toolbar" || target == "both")
            {
                ToolbarWindow t = controller.Toolbar;
                if (t != null && t.IsShown)
                {
                    string f = Path.Combine(dir, prefix + "toolbar.png");
                    if (SnapshotVisual(t.View, f)) files.Add(f);
                }
            }
            if (target == "card" || target == "both")
            {
                CardWindow c = controller.Card;
                if (c != null && c.IsOpen)
                {
                    string f = Path.Combine(dir, prefix + "card.png");
                    if (SnapshotVisual(c.View, f)) files.Add(f);
                }
            }
            return files;
        }

        public static bool SnapshotVisual(FrameworkElement el, string path)
        {
            try
            {
                if (el == null) return false;
                el.UpdateLayout();
                double w = el.ActualWidth, h = el.ActualHeight;
                if (w <= 1 || h <= 1) return false;
                double dpi = 144.0;
                try
                {
                    DpiScale ds = VisualTreeHelper.GetDpi(el);
                    if (ds.DpiScaleX > 0.5) dpi = ds.DpiScaleX * 96.0;
                }
                catch { }
                int pw = Math.Max(1, (int)Math.Ceiling(w * dpi / 96.0));
                int ph = Math.Max(1, (int)Math.Ceiling(h * dpi / 96.0));
                RenderTargetBitmap rtb = new RenderTargetBitmap(pw, ph, dpi, dpi, PixelFormats.Pbgra32);
                rtb.Render(el);
                PngBitmapEncoder enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    enc.Save(fs);
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Exception("snapshot visual", ex);
                return false;
            }
        }

        /// <summary>Snapshot a whole Window (including its content margins, e.g. the tray menu).</summary>
        public static bool SnapshotWindow(Window win, string path)
        {
            try
            {
                if (win == null) return false;
                win.UpdateLayout();
                double w = win.ActualWidth, h = win.ActualHeight;
                if (w <= 1 || h <= 1) return false;
                double dpi = 144.0;
                try
                {
                    DpiScale ds = VisualTreeHelper.GetDpi(win);
                    if (ds.DpiScaleX > 0.5) dpi = ds.DpiScaleX * 96.0;
                }
                catch { }
                int pw = Math.Max(1, (int)Math.Ceiling(w * dpi / 96.0));
                int ph = Math.Max(1, (int)Math.Ceiling(h * dpi / 96.0));
                RenderTargetBitmap rtb = new RenderTargetBitmap(pw, ph, dpi, dpi, PixelFormats.Pbgra32);
                rtb.Render(win);
                PngBitmapEncoder enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    enc.Save(fs);
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Exception("snapshot window", ex);
                return false;
            }
        }
    }
}
