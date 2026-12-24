using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    // Explicit user copies are independent of the selection fallback.
    internal static class ClipboardWriter
    {
        private const uint CF_UNICODETEXT = 13;
        private const uint GMEM_MOVEABLE = 0x0002;

        public static string ToClipboardText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
        }

        /// <summary>
        /// Put Unicode text on the clipboard through the Win32 clipboard API (no OLE).
        /// Fast and predictable: fails immediately on a locked desktop instead of WPF's
        /// internal ~1s retry loop, and retries briefly when another app holds the clipboard.
        /// </summary>
        public static bool SetText(string text)
        {
            string win = ToClipboardText(text);
            if (win.Length == 0) return false;
            var payload = new[] { new ClipboardPayload(CF_UNICODETEXT, Encoding.Unicode.GetBytes(win + "\0")) };
            using (var owner = new ClipboardWindow())
            {
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    if (owner.TryOpen())
                    {
                        try { if (WriteWhileOpen(payload)) return true; }
                        catch (Exception ex) { Log.Exception("win32 clipboard set", ex); }
                        finally { Native.CloseClipboard(); }
                    }
                    Thread.Sleep(18 + attempt * 14);
                }
            }
            return false;
        }

        // Keep the Win32 lock from the last owner check through publication.
        // Prepare all buffers before clearing anything. Windows owns only
        // the handles accepted by SetClipboardData.
        internal static bool WriteWhileOpen(ClipboardPayload[] formats)
        {
            var handles = new IntPtr[formats.Length];
            try
            {
                for (int i = 0; i < handles.Length; i++)
                {
                    byte[] bytes = formats[i].Bytes;
                    var handle = Native.GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes.Length);
                    if (handle == IntPtr.Zero) return false;
                    handles[i] = handle;
                    var address = Native.GlobalLock(handle);
                    if (address == IntPtr.Zero) return false;
                    try { Marshal.Copy(bytes, 0, address, bytes.Length); }
                    finally { Native.GlobalUnlock(handle); }
                }
                if (!Native.EmptyClipboard()) return false;
                for (int i = 0; i < handles.Length; i++)
                {
                    if (Native.SetClipboardData(formats[i].Format, handles[i]) == IntPtr.Zero) return false;
                    handles[i] = IntPtr.Zero;
                }
                return true;
            }
            finally
            {
                foreach (var handle in handles) if (handle != IntPtr.Zero) Native.GlobalFree(handle);
            }
        }

        /// <summary>Write the image to the clipboard as Bitmap/DIB plus a PNG stream.</summary>
        public static bool SetImage(BitmapSource image, byte[] encoded = null, uint? expectedSequence = null)
        {
            if (image == null) return false;
            try
            {
                byte[] png = encoded ?? ScreenCaptureService.EncodePng(image);
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    try
                    {
                        if (expectedSequence.HasValue && (expectedSequence.Value == 0 ||
                            ClipboardProtection.Sequence() != expectedSequence.Value)) return false;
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
    }
}
