using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;

namespace DshScreenKit
{
    internal enum ClipboardContent { Unavailable, Empty, Text, Compound }

    // Text and standard rich-text formats use HGLOBAL data. Preserve their
    // original bytes under one clipboard lock, including encoding and locale.
    internal sealed class ClipboardPayload
    {
        internal readonly uint Format;
        internal readonly byte[] Bytes;

        internal ClipboardPayload(uint format, byte[] bytes) { Format = format; Bytes = bytes; }

        private const uint Text = 1, OemText = 7, UnicodeText = 13, Locale = 16;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint EnumClipboardFormats(uint format);

        [DllImport("user32.dll")]
        private static extern int CountClipboardFormats();

        internal static ClipboardContent InspectAndCaptureText(ClipboardStamp expected, out ClipboardPayload[] data)
        {
            data = null;
            using (var window = new ClipboardWindow())
            {
                if (!window.TryOpenForBackup(expected)) return ClipboardContent.Unavailable;
                try { return CaptureWhileOpen(expected, out data); }
                finally { Native.CloseClipboard(); }
            }
        }

        private static ClipboardContent CaptureWhileOpen(ClipboardStamp expected, out ClipboardPayload[] data)
        {
            data = null;
            if (!expected.Matches(ClipboardProtection.Inspect())) return ClipboardContent.Unavailable;
            uint rich = (uint)DataFormats.GetDataFormat(DataFormats.Rtf).Id;
            uint html = (uint)DataFormats.GetDataFormat(DataFormats.Html).Id;
            var ids = new List<uint>();
            int count = CountClipboardFormats();
            for (uint id = EnumClipboardFormats(0); id != 0; id = EnumClipboardFormats(id))
            {
                if (id != Text && id != OemText && id != UnicodeText && id != Locale && id != rich && id != html)
                    return ClipboardContent.Compound;
                if (ids.Contains(id)) return ClipboardContent.Unavailable;
                ids.Add(id);
            }
            if (Marshal.GetLastWin32Error() != 0 || count != ids.Count) return ClipboardContent.Unavailable;
            if (count == 0) return ClipboardContent.Empty;
            if (!ids.Remove(UnicodeText)) return ClipboardContent.Compound;
            ids.Insert(0, UnicodeText);
            var payloads = new ClipboardPayload[ids.Count];
            long remaining = 16 * 1024 * 1024;
            for (int i = 0; i < ids.Count; i++)
            {
                IntPtr handle = Native.GetClipboardData(ids[i]);
                if (handle == IntPtr.Zero) return ClipboardContent.Unavailable;
                long size = (long)Native.GlobalSize(handle);
                if (size <= 0 || size > remaining) return ClipboardContent.Unavailable;
                remaining -= size;
                IntPtr address = Native.GlobalLock(handle);
                if (address == IntPtr.Zero) return ClipboardContent.Unavailable;
                try
                {
                    var bytes = new byte[(int)size];
                    Marshal.Copy(address, bytes, 0, bytes.Length);
                    payloads[i] = new ClipboardPayload(ids[i], bytes);
                }
                finally { Native.GlobalUnlock(handle); }
            }
            if (!expected.Matches(ClipboardProtection.Inspect())) return ClipboardContent.Unavailable;
            data = payloads;
            return ClipboardContent.Text;
        }
    }
}
