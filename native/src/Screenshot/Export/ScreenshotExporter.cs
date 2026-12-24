using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    internal sealed class ScreenshotExporter
    {
        private readonly ImageFileQueue _files = new ImageFileQueue();

        // A single frozen crop and encoded buffer feed disk, clipboard and history.
        public Task<byte[]> Encode(BitmapSource image, string path)
        {
            if (!image.IsFrozen) throw new ArgumentException("The screenshot must be frozen");
            return _files.Run(delegate {
                byte[] png = ScreenCaptureService.EncodePng(image);
                if (path != null)
                {
                    string error;
                    if (!ScreenCaptureService.SavePng(image, path, out error, png))
                        throw new IOException(error);
                }
                return png;
            }, PinImageService.Size(image));
        }

        public bool Flush(int timeoutMs) { return _files.Flush(timeoutMs); }
    }
}
