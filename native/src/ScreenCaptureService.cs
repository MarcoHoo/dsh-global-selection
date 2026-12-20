// ScreenCaptureService.cs - M1 screenshot primitives: one frozen virtual-screen
// frame, pixel-exact crops, PNG encoding/saving and clipboard image output.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PixelFormat = System.Drawing.Imaging.PixelFormat;

namespace DshGlobalSelection
{
    internal sealed class ScreenCaptureSnapshot
    {
        public BitmapSource Image;
        public Native.RECT Bounds;
        public uint CaptureMs;
        public string Backend;
        public int Width { get { return Image != null ? Image.PixelWidth : 0; } }
        public int Height { get { return Image != null ? Image.PixelHeight : 0; } }
    }

    internal static class ScreenCaptureService
    {
        /// <summary>Freeze one full virtual desktop in physical pixels. The capture
        /// method is independent of cropping, rendering and PNG export.</summary>
        public static ScreenCaptureSnapshot CaptureVirtualScreen(DesktopDuplication duplication = null)
        {
            Stopwatch sw = Stopwatch.StartNew();
            Native.RECT bounds = Native.GetVirtualScreenRect();
            if (bounds.Width <= 0 || bounds.Height <= 0) { Log.Warn("screenshot: invalid virtual screen bounds"); return null; }
            try
            {
                BitmapSource src = duplication == null ? null : duplication.TryCapture(bounds);
                string backend = src == null ? "gdi" : "dxgi";
                if (src == null) src = CaptureGdi(bounds);
                ScreenCaptureSnapshot snap = new ScreenCaptureSnapshot
                {
                    Image = src, Bounds = bounds, CaptureMs = (uint)sw.ElapsedMilliseconds, Backend = backend
                };
                Log.Info("screenshot: captured bounds=" + bounds.Left + "," + bounds.Top + " " + bounds.Width + "x"
                    + bounds.Height + " ms=" + snap.CaptureMs + " backend=" + backend);
                return snap;
            }
            catch (Exception ex)
            {
                Log.Exception("screenshot capture", ex);
                return null;
            }
        }

        private static BitmapSource CaptureGdi(Native.RECT bounds)
        {
            int w = bounds.Width, h = bounds.Height;
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                    g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, new System.Drawing.Size(w, h), CopyPixelOperation.SourceCopy);

                BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                try
                {
                    // Copy straight into WPF, without a desktop-sized byte[] on the LOH.
                    BitmapSource src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null,
                        data.Scan0, checked(data.Stride * h), data.Stride);
                    src.Freeze();
                    return src;
                }
                finally { bmp.UnlockBits(data); }
            }
        }

        /// <summary>Crop a snapshot in its own physical pixel coordinates.</summary>
        public static BitmapSource Crop(BitmapSource source, Int32Rect rect, bool detach = false)
        {
            if (source == null) return null;
            int x = Math.Max(0, Math.Min(rect.X, source.PixelWidth));
            int y = Math.Max(0, Math.Min(rect.Y, source.PixelHeight));
            int w = Math.Max(0, Math.Min(rect.Width, source.PixelWidth - x));
            int h = Math.Max(0, Math.Min(rect.Height, source.PixelHeight - y));
            if (w <= 0 || h <= 0) return null;
            if (x == 0 && y == 0 && w == source.PixelWidth && h == source.PixelHeight) return source;
            CroppedBitmap cropped = new CroppedBitmap(source, new Int32Rect(x, y, w, h));
            cropped.Freeze();
            if (!detach) return cropped;
            // A CroppedBitmap retains its entire source. Pins and their in-memory
            // history can outlive dozens of screenshot sessions.
            WriteableBitmap pixels = new WriteableBitmap(cropped);
            pixels.Freeze();
            return pixels;
        }

        public static byte[] EncodePng(BitmapSource image)
        {
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(image));
            using (MemoryStream ms = new MemoryStream())
            {
                enc.Save(ms);
                return ms.ToArray();
            }
        }

        /// <summary>Save PNG by writing a temp file next to the target and moving it into place.</summary>
        public static bool SavePng(BitmapSource image, string path, out string error)
        {
            error = "";
            string tmp = null;
            try
            {
                if (image == null) { error = "empty image"; return false; }
                if (string.IsNullOrEmpty(path)) { error = "empty path"; return false; }
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                tmp = path + ".tmp-" + Process.GetCurrentProcess().Id.ToString();
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    PngBitmapEncoder enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(image));
                    enc.Save(fs);
                    fs.Flush(true);
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                tmp = null;
                FileInfo fi = new FileInfo(path);
                Log.Info("screenshot: saved png w=" + image.PixelWidth + " h=" + image.PixelHeight + " bytes=" + fi.Length + " name=" + fi.Name);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + (ex.Message ?? "").Replace('\r', ' ').Replace('\n', ' ');
                if (error.Length > 220) error = error.Substring(0, 220);
                Log.Exception("screenshot save png", ex);
                try { if (tmp != null && File.Exists(tmp)) File.Delete(tmp); } catch { }
                return false;
            }
        }

        /// <summary>Write the image to the clipboard as Bitmap/DIB plus a PNG stream.</summary>
        public static bool SetClipboardImage(BitmapSource image)
        {
            if (image == null) return false;
            try
            {
                byte[] png = EncodePng(image);
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    try
                    {
                        DataObject data = new DataObject();
                        data.SetImage(image);
                        MemoryStream pngStream = new MemoryStream(png, false);
                        data.SetData("PNG", pngStream, false);
                        Clipboard.SetDataObject(data, true);
                        Log.Info("screenshot: clipboard set w=" + image.PixelWidth + " h=" + image.PixelHeight + " pngBytes=" + png.Length + " attempt=" + attempt);
                        return true;
                    }
                    catch (Exception ex)
                    {
                        if (attempt == 5) Log.Exception("screenshot clipboard", ex);
                        Thread.Sleep(90 + attempt * 60);
                    }
                }
            }
            catch (Exception ex) { Log.Exception("screenshot clipboard prepare", ex); }
            return false;
        }

        public static string DefaultScreenshotSaveDir()
        {
            string pics = "";
            try { pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures); } catch { }
            if (string.IsNullOrEmpty(pics))
            {
                try { pics = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures"); } catch { }
            }
            if (string.IsNullOrEmpty(pics)) pics = Environment.CurrentDirectory;
            return Path.Combine(pics, "dsh-global-selection");
        }

        public static string BuildFileName(DateTime localNow)
        {
            return "DSH_Screenshot_" + localNow.ToString("yyyy-MM-dd_HH-mm-ss") + ".png";
        }

        /// <summary>Return a path in dir that does not collide with an existing screenshot.</summary>
        public static string UniquePath(string dir, string fileName)
        {
            try
            {
                string stem = Path.GetFileNameWithoutExtension(fileName);
                string ext = Path.GetExtension(fileName);
                string candidate = Path.Combine(dir, fileName);
                int i = 2;
                while (File.Exists(candidate) && i < 1000)
                {
                    candidate = Path.Combine(dir, stem + "_" + i + ext);
                    i++;
                }
                return candidate;
            }
            catch { return Path.Combine(dir, fileName); }
        }
    }
}
