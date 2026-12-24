// Clipboard.cs - Win32 Unicode clipboard helpers plus a WPF(OLE) clipboard snapshot used
// only around the synthetic Ctrl+C fallback.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;

namespace DshScreenKit
{
    internal static class ClipboardService
    {
        private const uint CF_UNICODETEXT = 13;
        private const uint GMEM_MOVEABLE = 0x0002;

        // Check metadata only. WPS cell data may outlive the foreground WPS window,
        // and flushing a cloned WPS OLE object can crash inside OleFlushClipboard.
        public static bool IsProtectedClipboard()
        {
            string owner = Native.ProcessNameOfWindow(Native.GetClipboardOwner());
            return AppRules.IsWpsProcess(owner)
                || Native.IsClipboardFormatAvailable((uint)DataFormats.GetDataFormat("WPS Spreadsheets 6.0 Format").Id)
                || Native.IsClipboardFormatAvailable((uint)DataFormats.GetDataFormat("Kingsoft Data Descriptor").Id);
        }

        /// <summary>Trim, strip NULs and canonicalise newlines to '\n'.</summary>
        public static string NormalizeText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\0", "");
            s = s.Replace("\r\n", "\n").Replace('\r', '\n');
            return s.Trim();
        }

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
            byte[] bytes = Encoding.Unicode.GetBytes(win + "\0");
            for (int attempt = 0; attempt < 8; attempt++)
            {
                if (Native.OpenClipboard(IntPtr.Zero))
                {
                    bool ok = false;
                    try
                    {
                        if (Native.EmptyClipboard())
                        {
                            IntPtr h = Native.GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes.Length);
                            if (h != IntPtr.Zero)
                            {
                                IntPtr p = Native.GlobalLock(h);
                                if (p != IntPtr.Zero)
                                {
                                    try { Marshal.Copy(bytes, 0, p, bytes.Length); }
                                    finally { Native.GlobalUnlock(h); }
                                    IntPtr r = Native.SetClipboardData(CF_UNICODETEXT, h);
                                    if (r != IntPtr.Zero) { ok = true; h = IntPtr.Zero; }
                                }
                                if (h != IntPtr.Zero) Native.GlobalFree(h);
                            }
                        }
                    }
                    catch (Exception ex) { Log.Exception("win32 clipboard set", ex); }
                    finally { Native.CloseClipboard(); }
                    if (ok) return true;
                }
                Thread.Sleep(18 + attempt * 14);
            }
            return false;
        }

        /// <summary>
        /// Probe whether the clipboard can be opened right now. Retries briefly because another
        /// app may be holding it for a moment. Fails fast on a locked desktop.
        /// </summary>
        public static bool CanOpenNow()
        {
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    if (Native.OpenClipboard(IntPtr.Zero))
                    {
                        Native.CloseClipboard();
                        return true;
                    }
                }
                catch { }
                Thread.Sleep(10);
            }
            return false;
        }

        /// <summary>Read CF_UNICODETEXT through the Win32 clipboard API; "" when unavailable.</summary>
        public static string GetTextWithRetry(int attempts)
        {
            for (int i = 0; i < attempts; i++)
            {
                if (Native.OpenClipboard(IntPtr.Zero))
                {
                    try
                    {
                        if (!Native.IsClipboardFormatAvailable(CF_UNICODETEXT) || IsProtectedClipboard()) return "";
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
                    catch { }
                    finally { Native.CloseClipboard(); }
                }
                Thread.Sleep(10 + i * 10);
            }
            return "";
        }

        public static uint Sequence()
        {
            try { return Native.GetClipboardSequenceNumber(); } catch { return 0; }
        }
    }

    /// <summary>
    /// Materialised copy of the user's clipboard. Captured before a synthetic Ctrl+C and
    /// restored afterwards. Capture() returns Captured=false when the old clipboard could not
    /// be read safely, in which case the fallback must be skipped (no Ctrl+C is sent).
    ///
    /// All native formats are attempted; strings / arrays / ints are copied, streams and
    /// bitmaps are deep-cloned. Formats that cannot be deep-cloned are skipped and only their
    /// names are logged. A reduced common-format DataObject is kept as a restore fallback in
    /// case an exotic format makes the full DataObject fail to flush back to the clipboard.
    /// </summary>
    internal sealed class ClipboardSnapshot
    {
        private static readonly HashSet<string> CommonFormats = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "UnicodeText", "Text", "OEMText", "Locale", "HTML Format", "Rich Text Format",
            "FileDrop", "FileName", "FileNameW", "PNG", "Bitmap", "DeviceIndependentBitmap", "DIB"
        };

        public bool Captured;
        public bool HadContent;
        public int CopiedFormats;
        private DataObject _data;
        private DataObject _fallback;

        public static ClipboardSnapshot Capture()
        {
            ClipboardSnapshot s = new ClipboardSnapshot();
            if (ClipboardService.IsProtectedClipboard() || !ClipboardService.CanOpenNow()) return s;
            IDataObject old = null;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                // An earlier non-WPS request may be waiting while the user copies cells.
                if (ClipboardService.IsProtectedClipboard()) return s;
                try { old = Clipboard.GetDataObject(); break; }
                catch (COMException) { Thread.Sleep(16 + attempt * 14); }
                catch (ExternalException) { Thread.Sleep(16 + attempt * 14); }
                catch (Exception) { return s; }
            }
            if (ClipboardService.IsProtectedClipboard()) return s;
            if (old == null) { s.Captured = true; s.HadContent = false; return s; }

            string[] formats = null;
            try { formats = old.GetFormats(false); } catch (Exception) { return s; }
            if (formats == null || formats.Length == 0) { s.Captured = true; s.HadContent = false; return s; }

            DataObject copy = new DataObject();
            DataObject fallback = new DataObject();
            int copied = 0;
            int fallbackCount = 0;
            List<string> dropped = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < formats.Length; i++)
            {
                string fmt = formats[i];
                if (string.IsNullOrEmpty(fmt) || !seen.Add(fmt)) continue;
                try
                {
                    object data = old.GetData(fmt, false);
                    if (data == null) { dropped.Add(fmt); continue; }
                    object clone = CloneData(data);
                    if (clone == null) { dropped.Add(fmt); continue; }
                    copy.SetData(fmt, clone, false);
                    copied++;
                    if (CommonFormats.Contains(fmt))
                    {
                        object clone2 = CloneData(data);
                        if (clone2 != null) { fallback.SetData(fmt, clone2, false); fallbackCount++; }
                    }
                }
                catch (Exception) { dropped.Add(fmt); }
            }
            if (copied == 0) return s; // nothing could be snapshotted: never touch the clipboard
            s.Captured = true;
            s.HadContent = true;
            s.CopiedFormats = copied;
            s._data = copy;
            if (fallbackCount > 0) s._fallback = fallback;
            try
            {
                Log.Info("clipboard snapshot: formats=" + copied + (dropped.Count > 0 ? " skipped=" + string.Join("|", dropped.ToArray()) : ""));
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

        public bool Restore()
        {
            if (!Captured) return false;
            if (!HadContent)
            {
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    if (ClipboardService.IsProtectedClipboard()) return false;
                    try { Clipboard.Clear(); return true; }
                    catch (COMException) { Thread.Sleep(22 + attempt * 15); }
                    catch (ExternalException) { Thread.Sleep(22 + attempt * 15); }
                    catch (Exception ex) { Log.Exception("clipboard clear", ex); return false; }
                }
                Log.Warn("clipboard clear failed after retries");
                return false;
            }
            if (TrySet(_data, 4)) return true;
            if (_fallback != null && TrySet(_fallback, 6))
            {
                Log.Warn("clipboard restore used the reduced common-format set");
                return true;
            }
            Log.Warn("clipboard restore failed after retries");
            return false;
        }

        private static bool TrySet(DataObject d, int attempts)
        {
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                // A WPS copy can arrive while an earlier restore is waiting to retry.
                if (ClipboardService.IsProtectedClipboard()) return false;
                try
                {
                    Clipboard.SetDataObject(d, true);
                    return true;
                }
                catch (COMException) { Thread.Sleep(20 + attempt * 15); }
                catch (ExternalException) { Thread.Sleep(20 + attempt * 15); }
                catch (Exception ex) { Log.Exception("clipboard restore", ex); return false; }
            }
            return false;
        }
    }
}
