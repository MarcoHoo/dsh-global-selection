// Optional real desktop backend test. Only sample the interior of our own
// non-activating window. Validate every pixel before writing any test frame.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Forms = System.Windows.Forms;

namespace DshGlobalSelection
{
    internal static partial class RecordingTests
    {
        private sealed class Chart : Forms.Form
        {
            public Bitmap Image;
            protected override bool ShowWithoutActivation { get { return true; } }
            public Chart(Rectangle rect)
            {
                StartPosition = Forms.FormStartPosition.Manual;
                FormBorderStyle = Forms.FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                BackColor = Color.FromArgb(216, 226, 249);
                Bounds = rect;
                DoubleBuffered = true;
            }
            protected override void OnPaint(Forms.PaintEventArgs e)
            {
                if (Image != null) e.Graphics.DrawImageUnscaled(Image, 12, 12);
            }
        }

        private static int[] DrawTestFrame(Bitmap image, int step)
        {
            int w = image.Width, h = image.Height;
            int[] pixels = new int[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int color = y < 9 ? 0xffad38 : y >= h - 9 ? 0x2485ea : x < 9 ? 0x58c5a5 : x >= w - 9 ? 0xee7373
                    : ((y + 5 * step) % 40 < 4 && x >= 25 && x < w - 25 ? 0x6687b2 : 0x223452);
                pixels[y * w + x] = color;
            }
            var data = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
            finally { image.UnlockBits(data); }
            return pixels;
        }

        private static bool Matches(int[] read, int[] expected, VideoFormat format)
        {
            int width = format.ContentWidth, height = format.ContentHeight;
            for (int y = 0; y < format.Height; y++)
            for (int x = 0; x < format.Width; x++)
            {
                int reference = expected[Math.Min(y, height - 1) * width + Math.Min(x, width - 1)];
                if ((read[y * format.Width + x] & 0xffffff) != reference) return false;
            }
            return true;
        }

        private static void TestPatternWindows()
        {
            Log.Init(Path.Combine(output, "pattern.log"));
            int index = 0;
            const int w = 319, h = 239;
            var placements = new System.Collections.Generic.List<Rectangle>();
            foreach (var screen in Forms.Screen.AllScreens)
            {
                var work = screen.WorkingArea;
                var rect = new Rectangle(work.Left + 20, work.Top + 20, w + 24, h + 24);
                if (rect.Contains(Forms.Cursor.Position)) rect.X = work.Right - rect.Width - 20;
                placements.Add(rect);
                foreach (var next in Forms.Screen.AllScreens)
                {
                    if (next.Bounds.Left != screen.Bounds.Right) continue;
                    int top = Math.Max(work.Top, next.WorkingArea.Top);
                    int bottom = Math.Min(work.Bottom, next.WorkingArea.Bottom);
                    if (bottom - top < h + 80) continue;
                    rect = new Rectangle(next.Bounds.Left - w / 2, top + 20, w + 24, h + 24);
                    if (rect.Contains(Forms.Cursor.Position)) rect.Y = bottom - rect.Height - 20;
                    placements.Add(rect);
                }
            }
            foreach (var rect in placements)
            {
                using (var image = new Bitmap(w, h, PixelFormat.Format32bppRgb))
                using (var chart = new Chart(rect))
                {
                    chart.Show();
                    chart.Image = image;
                    Forms.Application.DoEvents();
                    Require(Native.SetWindowPos(chart.Handle, new IntPtr(-1), rect.Left, rect.Top, rect.Width,
                        rect.Height, Native.SWP_NOACTIVATE), "test window placement");
                    var location = chart.PointToScreen(new Point(12, 12));
                    var region = new Rectangle(location.X, location.Y, w, h);
                    Rectangle anchor;
                    uint dpi;
                    Require(RecordingArea.MonitorFor(region, out anchor, out dpi) && rect.Contains(region), "test area");
                    var displays = RecordingArea.Monitors(region, anchor);
                    bool gif = displays.Length > 1;
                    var format = new VideoFormat(w, h, gif ? RecordingQuality.High : RecordingQuality.Original, gif);
                    int[] read = new int[format.Width * format.Height];
                    int[] expected = DrawTestFrame(image, 0);
                    chart.Refresh();
                    Forms.Application.DoEvents();
                    Thread.Sleep(80);
                    var file = new RecordingFiles(output, gif);
                    using (IRecordingWriter writer = gif ? (IRecordingWriter)new GifWriter(file.Temporary, format)
                        : new RecordingEncoder(file.Temporary, format, false))
                    using (var frames = new ScreenVideoFrames(region, displays, format))
                    {
                        for (int i = 0; i < 32; i++)
                        {
                            if (i != 0) { expected = DrawTestFrame(image, i); chart.Refresh(); }
                            bool ok = false;
                            for (int attempt = 0; attempt < 8; attempt++)
                            {
                                Forms.Application.DoEvents();
                                Thread.Sleep(22);
                                Require(chart.Visible && chart.PointToScreen(new Point(12, 12)) == location
                                    && !region.Contains(Forms.Cursor.Position), "chart moved or covered by cursor");
                                IntPtr data = frames.Capture();
                                Marshal.Copy(data, read, 0, read.Length);
                                if (!Matches(read, expected, format)) continue;
                                long t = i * Mp4Writer.Second / format.FrameRate;
                                writer.VideoFrame(data, t, (i + 1) * Mp4Writer.Second / format.FrameRate - t);
                                ok = true;
                                break;
                            }
                            Require(ok, "chart content mismatch at frame " + i);
                        }
                        writer.Finish(32 * Mp4Writer.Second / format.FrameRate);
                        Console.WriteLine("PASS live chart {0},{1} via {2} 32 moving frames, {3}",
                            location.X, location.Y, frames.UsingDxgi ? "DXGI" : "GDI x " + displays.Length, format.Description);
                    }
                    chart.Close();
                    file.Publish(DateTime.Now);
                    Require(RecordingFiles.IsFinalized(file.Published), "chart integrity");
                    Console.WriteLine("Verified chart " + (++index) + ": " + file.Published);
                }
            }
        }
    }
}
