using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    internal static class PinImageService
    {
        public static long Size(BitmapSource image) { return 4L * image.PixelWidth * image.PixelHeight; }

        public static BitmapSource Freeze(BitmapSource image)
        {
            if (image.IsFrozen) return image;
            var copy = new WriteableBitmap(image);
            copy.Freeze();
            return copy;
        }

        public static string SaveHistory(BitmapSource image, string directory, string stem, byte[] encoded = null)
        {
            Directory.CreateDirectory(directory);
            string temp = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".tmp");
            bool created = false;
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    ScreenCaptureService.WritePng(image, stream, encoded);
                }
                string path = Path.Combine(directory, PinHistoryCleanup.FileName(temp, stem));
                File.Move(temp, path);
                created = false;
                return path;
            }
            finally
            {
                if (created) try { File.Delete(temp); } catch { }
            }
        }

        public static BitmapSource Load(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }
    }
}
