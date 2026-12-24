using System;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    internal static class ClipboardReader
    {
        private const uint CF_UNICODETEXT = 13;

        /// <summary>Trim, strip NULs and canonicalise newlines to '\n'.</summary>
        public static string NormalizeText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\0", "");
            s = s.Replace("\r\n", "\n").Replace('\r', '\n');
            return s.Trim();
        }

        internal static BitmapSource GetImage() { return System.Windows.Clipboard.GetImage(); }

        /// <summary>Read CF_UNICODETEXT through the Win32 clipboard API; "" when unavailable.</summary>
        internal static string ReadText(ClipboardStamp expected)
        {
            using (var window = new ClipboardWindow())
            {
                if (!window.TryOpen()) return "";
                try { return ReadWhileOpen(expected); }
                finally { Native.CloseClipboard(); }
            }
        }

        private static string ReadWhileOpen(ClipboardStamp expected)
        {
            if (!expected.Matches(ClipboardProtection.Inspect()) ||
                !Native.IsClipboardFormatAvailable(CF_UNICODETEXT)) return "";
            IntPtr h = Native.GetClipboardData(CF_UNICODETEXT);
            if (h == IntPtr.Zero) return "";
            long bytesLen = (long)Native.GlobalSize(h);
            IntPtr p = Native.GlobalLock(h);
            if (p == IntPtr.Zero) return "";
            try
            {
                int chars = (int)Math.Min(bytesLen / 2, 4000000L);
                if (chars <= 0) return "";
                string s = Marshal.PtrToStringUni(p, chars);
                if (s == null) return "";
                int nul = s.IndexOf('\0');
                if (nul >= 0) s = s.Substring(0, nul);
                return s;
            }
            finally { Native.GlobalUnlock(h); }
        }
    }
}
