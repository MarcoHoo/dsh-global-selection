using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace DshScreenKit
{
    /// <summary>
    /// Materialised copy of the user's clipboard. Captured before a synthetic Ctrl+C and
    /// restored afterwards. Capture() returns Captured=false when the old clipboard could not
    /// be read safely, in which case the fallback must be skipped (no Ctrl+C is sent).
    ///
    /// All native formats are attempted; strings / arrays / ints are copied, streams and
    /// bitmaps are deep-cloned. Formats that cannot be deep-cloned are skipped and only their
    /// count is logged. A reduced common-format DataObject is kept as a restore fallback in
    /// case an exotic format makes the full DataObject fail to flush back to the clipboard.
    /// </summary>
    internal sealed class ClipboardSnapshot : IClipboardBackup
    {
        private static readonly HashSet<string> CommonFormats = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "UnicodeText", "Text", "OEMText", "Locale", "HTML Format", "Rich Text Format",
            "FileDrop", "FileName", "FileNameW", "PNG", "Bitmap", "DeviceIndependentBitmap", "DIB"
        };

        public bool Captured;
        public bool HadContent { get; private set; }
        public bool HasReduced { get { return _fallback != null; } }
        public int CopiedFormats;
        private ClipboardPayload[] _text;
        private DataObject _data;
        private DataObject _fallback;

        internal static ClipboardSnapshot Capture() { return Capture(ClipboardProtection.Inspect()); }

        internal static ClipboardSnapshot Capture(ClipboardStamp expected)
        {
            ClipboardSnapshot s = new ClipboardSnapshot();
            var kind = ClipboardPayload.InspectAndCaptureText(expected, out s._text);
            if (kind == ClipboardContent.Unavailable) return s;
            if (kind == ClipboardContent.Empty) { s.Captured = true; return s; }
            if (kind == ClipboardContent.Text)
            {
                s.Captured = s.HadContent = true;
                s.CopiedFormats = s._text.Length;
                return s;
            }
            IDataObject old = null;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                // An earlier non-WPS request may be waiting while the user copies cells.
                if (!expected.Matches(ClipboardProtection.Inspect())) return s;
                try { old = Clipboard.GetDataObject(); break; }
                catch (COMException) { Thread.Sleep(16 + attempt * 14); }
                catch (ExternalException) { Thread.Sleep(16 + attempt * 14); }
                catch (Exception) { return s; }
            }
            // Win32 already saw at least one format. A missing OLE object
            // or empty enumeration means capture failed, never an empty backup.
            if (old == null || !expected.Matches(ClipboardProtection.Inspect())) return s;

            string[] formats = null;
            try { formats = old.GetFormats(false); } catch (Exception) { return s; }
            if (formats == null || formats.Length == 0) return s;

            DataObject copy = new DataObject();
            DataObject fallback = new DataObject();
            int copied = 0;
            int fallbackCount = 0;
            int dropped = 0;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < formats.Length; i++)
            {
                if (!expected.Matches(ClipboardProtection.Inspect())) return s;
                string fmt = formats[i];
                if (string.IsNullOrEmpty(fmt) || !seen.Add(fmt)) continue;
                try
                {
                    object data = old.GetData(fmt, false);
                    if (data == null) { dropped++; continue; }
                    object clone = CloneData(data);
                    if (clone == null) { dropped++; continue; }
                    copy.SetData(fmt, clone, false);
                    copied++;
                    if (CommonFormats.Contains(fmt))
                    {
                        object clone2 = CloneData(data);
                        if (clone2 != null) { fallback.SetData(fmt, clone2, false); fallbackCount++; }
                    }
                }
                catch (Exception) { dropped++; }
            }
            // An interrupted OLE backup can contain a text preview but lose
            // the actual image, file list or rich document. Do not replace it.
            foreach (string format in new[] { DataFormats.UnicodeText, DataFormats.Html, DataFormats.Rtf,
                DataFormats.FileDrop, DataFormats.Bitmap, "PNG" })
            {
                if (seen.Contains(format) && !copy.GetDataPresent(format, false)) return s;
            }
            if (!expected.Matches(ClipboardProtection.Inspect()) || copied == 0) return s;
            s.Captured = true;
            s.HadContent = true;
            s.CopiedFormats = copied;
            s._data = copy;
            if (fallbackCount > 0) s._fallback = fallback;
            try
            {
                Log.Info("clipboard snapshot: formats=" + copied + (dropped > 0 ? " skipped=" + dropped.ToString() : ""));
            }
            catch { }
            return s;
        }

        /// <summary>Deep-copy a clipboard payload; null when the type cannot be safely cloned.</summary>
        private static object CloneData(object data)
        {
            if (data == null) return null;
            string s = data as string;
            if (s != null) return s;
            string[] sa = data as string[];
            if (sa != null) return (string[])sa.Clone();
            byte[] ba = data as byte[];
            if (ba != null) return (byte[])ba.Clone();
            MemoryStream ms = data as MemoryStream;
            if (ms != null)
            {
                try { return new MemoryStream(ms.ToArray()); } catch { return null; }
            }
            Stream st = data as Stream;
            if (st != null)
            {
                try
                {
                    long pos = st.CanSeek ? st.Position : 0;
                    if (st.CanSeek) st.Position = 0;
                    MemoryStream cp = new MemoryStream();
                    st.CopyTo(cp);
                    cp.Position = 0;
                    if (st.CanSeek) st.Position = pos;
                    return cp;
                }
                catch { return null; }
            }
            System.Drawing.Bitmap bmp = data as System.Drawing.Bitmap;
            if (bmp != null)
            {
                try { return new System.Drawing.Bitmap(bmp); } catch { return null; }
            }
            System.Drawing.Image img = data as System.Drawing.Image;
            if (img != null)
            {
                try { return new System.Drawing.Bitmap(img); } catch { return null; }
            }
            System.Windows.Media.Imaging.BitmapSource bs = data as System.Windows.Media.Imaging.BitmapSource;
            if (bs != null)
            {
                try
                {
                    System.Windows.Media.Imaging.BitmapSource c = bs.Clone();
                    c.Freeze();
                    return c;
                }
                catch { return null; }
            }
            if (data is int || data is long || data is bool || data is double || data is float || data is short) return data;
            return null;
        }

        // WPF Clipboard.SetDataObject(copy: true) may silently retry a write
        // after the user has copied again. Issue one OLE call per guarded
        // attempt, then flush only while this exact OLE object is current.
        [DllImport("ole32.dll")]
        private static extern int OleSetClipboard(System.Runtime.InteropServices.ComTypes.IDataObject data);
        [DllImport("ole32.dll")]
        private static extern int OleIsCurrentClipboard(System.Runtime.InteropServices.ComTypes.IDataObject data);
        [DllImport("ole32.dll")]
        private static extern int OleFlushClipboard();
        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool PeekMessageW(out System.Windows.Interop.MSG message, IntPtr window,
            uint first, uint last, uint remove);

        public bool TryRestore(ClipboardStamp expected, bool reduced)
        {
            if (!Captured) return false;
            using (var owner = new ClipboardWindow())
            {
                if (!owner.TryOpen()) return false;
                try
                {
                    if (!expected.Matches(ClipboardProtection.Inspect())) return false;
                    if (!HadContent) return Native.EmptyClipboard();
                    if (_text != null) return ClipboardWriter.WriteWhileOpen(_text);
                }
                finally { Native.CloseClipboard(); }
            }
            // OLE owns its own lock for compound data. Check again immediately
            // before the call and never republish over a different sequence.
            var data = reduced ? _fallback : _data;
            if (data == null || !expected.Matches(ClipboardProtection.Inspect())) return false;
            if (OleSetClipboard(data) != 0) return false;
            // The OLE object now belongs to this STA. A clipboard watcher can
            // briefly prevent a flush. Never repeat OleSetClipboard after the
            // transfer. Guard each flush against a later copy as well.
            var published = ClipboardProtection.Inspect();
            for (int i = 0; i < 6; i++)
            {
                if (!published.Matches(ClipboardProtection.Inspect()) || OleIsCurrentClipboard(data) != 0)
                    return false;
                int hr = OleFlushClipboard();
                if (hr == 0) return true;
                if (hr != unchecked((int)0x800401D0)) return false; // CLIPBRD_E_CANT_OPEN
                // A clipboard manager may hold the clipboard waiting for
                // WM_RENDERFORMAT from this very STA. Let sent requests run
                // without dequeuing input, then verify ownership again.
                System.Windows.Interop.MSG message;
                PeekMessageW(out message, IntPtr.Zero, 0x0305, 0x0306, 0);
                Thread.Sleep(15 + i * 10);
            }
            return false;
        }
    }
}
