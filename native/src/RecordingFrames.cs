using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

namespace DshGlobalSelection
{
    internal interface IVideoFrames : IDisposable
    {
        // Top-down BGRX, valid until the next call or disposal.
        IntPtr Capture();
    }

    // Top-down DIBs keep scaling, cursor composition and MF input in the same
    // orientation. The unused alpha byte is ignored by the RGB32 encoder.
    internal sealed class VideoDib : IDisposable
    {
        public readonly int Width, Height;
        public readonly IntPtr Pixels, DC;
        private IntPtr _bitmap, _old;
        private int[] _sourceRows, _resultRow;
        private bool _disposed;
        private const int SourceCopy = 0x00CC0020;

        public VideoDib(int width, int height)
        {
            Width = width;
            Height = height;
            var info = new Header { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
            try
            {
                DC = CreateCompatibleDC(IntPtr.Zero);
                if (DC == IntPtr.Zero) throw new Win32Exception();
                _bitmap = CreateDIBSection(DC, ref info, 0, out Pixels, IntPtr.Zero, 0);
                if (_bitmap == IntPtr.Zero || Pixels == IntPtr.Zero) throw new Win32Exception();
                _old = SelectObject(DC, _bitmap);
                if (_old == IntPtr.Zero) throw new Win32Exception();
                SetStretchBltMode(DC, 4); // HALFTONE
                SetBrushOrgEx(DC, 0, 0, IntPtr.Zero);
            }
            catch { Dispose(); throw; }
        }

        public void CopyDesktop(Rectangle region, Rectangle[] monitors)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            if (screen == IntPtr.Zero) throw new Win32Exception();
            try
            {
                foreach (Rectangle monitor in monitors)
                {
                    Rectangle tile = Rectangle.Intersect(region, monitor);
                    if (!BitBlt(DC, tile.Left - region.Left, tile.Top - region.Top, tile.Width, tile.Height,
                        screen, tile.Left, tile.Top, SourceCopy | 0x40000000)) throw new Win32Exception();
                }
                GdiFlush();
            }
            finally { Native.ReleaseDC(IntPtr.Zero, screen); }
        }

        public void CopyFrom(VideoDib source, int width, int height)
        {
            if (_disposed || source._disposed) throw new ObjectDisposedException("VideoDib");
            if (width == Width && height == Height && source.Width % width == 0)
            {
                int factor = source.Width / width;
                if ((factor == 2 || factor == 3) && source.Height == height * factor)
                {
                    Downsample(source, factor);
                    return;
                }
            }
            bool ok = source.Width == width && source.Height == height
                ? BitBlt(DC, 0, 0, width, height, source.DC, 0, 0, SourceCopy)
                : StretchBlt(DC, 0, 0, width, height, source.DC, 0, 0, source.Width, source.Height, SourceCopy);
            if (!ok) throw new Win32Exception();
        }

        // Common 4K -> 1080p/720p reductions. Give every source pixel equal
        // weight, including thin text strokes. Keep only two or three scanlines
        // in managed memory and reuse them for the entire recording.
        private void Downsample(VideoDib source, int factor)
        {
            int stride = source.Width, count = checked(stride * factor);
            if (_sourceRows == null || _sourceRows.Length < count) _sourceRows = new int[count];
            if (_resultRow == null) _resultRow = new int[Width];
            int[] src = _sourceRows, dst = _resultRow;
            const int rb = 0x00ff00ff, green = 0x0000ff00;
            GdiFlush();
            for (int y = 0; y < Height; y++)
            {
                Marshal.Copy(IntPtr.Add(source.Pixels, checked(y * count * 4)), src, 0, count);
                for (int x = 0, j = 0; x < Width; x++, j += factor)
                {
                    // The 16-bit lanes can sum up to nine red and blue samples
                    // independently. Ignore the unused alpha byte of the DIB.
                    int a = src[j], b = src[j + 1], c = src[j + stride], d = src[j + stride + 1];
                    int sumRB = (a & rb) + (b & rb) + (c & rb) + (d & rb);
                    int sumG = (a & green) + (b & green) + (c & green) + (d & green);
                    if (factor == 2)
                    {
                        dst[x] = (((sumRB + 0x20002) >> 2) & rb) | (((sumG + 512) >> 2) & green);
                        continue;
                    }
                    int e = src[j + 2], f = src[j + stride + 2];
                    int g = src[j + 2 * stride], h = src[j + 2 * stride + 1], i = src[j + 2 * stride + 2];
                    sumRB += (e & rb) + (f & rb) + (g & rb) + (h & rb) + (i & rb);
                    sumG += (e & green) + (f & green) + (g & green) + (h & green) + (i & green);
                    dst[x] = ((((sumRB >> 16) + 4) / 9) << 16) | (((sumG + 1024) / 9) & green)
                        | (((sumRB & 65535) + 4) / 9);
                }
                Marshal.Copy(dst, 0, IntPtr.Add(Pixels, checked(y * Width * 4)), Width);
            }
        }

        public void Pad(int contentWidth, int contentHeight)
        {
            if (Width > contentWidth && !BitBlt(DC, contentWidth, 0, 1, contentHeight, DC, contentWidth - 1, 0, SourceCopy))
                throw new Win32Exception();
            if (Height > contentHeight && !BitBlt(DC, 0, contentHeight, Width, 1, DC, 0, contentHeight - 1, SourceCopy))
                throw new Win32Exception();
            GdiFlush();
        }

        public void DrawPointer(Rectangle region, VideoFormat format)
        {
            var cursor = new CursorInfo { Size = Marshal.SizeOf(typeof(CursorInfo)) };
            if (!GetCursorInfo(ref cursor) || (cursor.Flags & 1) == 0 || cursor.Handle == IntPtr.Zero ||
                !region.Contains(cursor.Position.X, cursor.Position.Y)) return;
            IconInfo icon;
            if (!GetIconInfo(cursor.Handle, out icon)) return;
            try
            {
                BitmapInfo bmp;
                if (GetObjectW(icon.Color == IntPtr.Zero ? icon.Mask : icon.Color, Marshal.SizeOf(typeof(BitmapInfo)), out bmp) == 0) return;
                double sx = (double)format.ContentWidth / region.Width, sy = (double)format.ContentHeight / region.Height;
                int x = (int)Math.Round((cursor.Position.X - region.Left - icon.HotX) * sx);
                int y = (int)Math.Round((cursor.Position.Y - region.Top - icon.HotY) * sy);
                DrawIconEx(DC, x, y, cursor.Handle, Math.Max(1, (int)Math.Round(bmp.Width * sx)),
                    Math.Max(1, (int)Math.Round(bmp.Height * sy / (icon.Color == IntPtr.Zero ? 2 : 1))),
                    0, IntPtr.Zero, 3);
            }
            finally
            {
                if (icon.Color != IntPtr.Zero) DeleteObject(icon.Color);
                if (icon.Mask != IntPtr.Zero) DeleteObject(icon.Mask);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_old != IntPtr.Zero) SelectObject(DC, _old);
            if (_bitmap != IntPtr.Zero) DeleteObject(_bitmap);
            if (DC != IntPtr.Zero) DeleteDC(DC);
        }

        [StructLayout(LayoutKind.Sequential, Size = 40)]
        private struct Header { public int Size, Width, Height; public short Planes, Bits; }
        [StructLayout(LayoutKind.Sequential)]
        private struct CursorInfo { public int Size, Flags; public IntPtr Handle; public Native.POINT Position; }
        [StructLayout(LayoutKind.Sequential)]
        private struct IconInfo { public int IsIcon, HotX, HotY; public IntPtr Mask, Color; }
        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfo { public int Type, Width, Height, Pitch; public short Planes, Bits; public IntPtr Data; }

        [DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CursorInfo cursor);
        [DllImport("user32.dll")] private static extern bool GetIconInfo(IntPtr icon, out IconInfo info);
        [DllImport("user32.dll")] private static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon,
            int width, int height, int step, IntPtr brush, int flags);
        [DllImport("gdi32.dll", ExactSpelling = true)] private static extern int GetObjectW(IntPtr obj, int bytes, out BitmapInfo bmp);
        [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr CreateDIBSection(IntPtr dc,
            ref Header header, int usage, out IntPtr bits, IntPtr mapping, int offset);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] private static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr old);
        [DllImport("gdi32.dll")] private static extern bool GdiFlush();
        [DllImport("gdi32.dll", SetLastError = true)] private static extern bool BitBlt(IntPtr dc,
            int x, int y, int w, int h, IntPtr source, int sx, int sy, int op);
        [DllImport("gdi32.dll", SetLastError = true)] private static extern bool StretchBlt(IntPtr dc,
            int x, int y, int w, int h, IntPtr source, int sx, int sy, int sw, int sh, int op);
    }

    internal sealed class ScreenVideoFrames : IVideoFrames
    {
        private readonly Rectangle _region;
        private readonly Rectangle[] _monitors;
        private readonly VideoFormat _format;
        private readonly VideoDib _raw, _scaled, _frame;
        private DesktopDuplication.VideoOutput _output;
        private bool _first = true;
        public bool UsingDxgi { get { return _output != null; } }

        public ScreenVideoFrames(Rectangle region, Rectangle[] monitors, VideoFormat format)
        {
            _region = region;
            _monitors = monitors;
            _format = format;
            try
            {
                ValidateMonitor();
                // The countdown HWND is already gone. Cross the DWM composition
                // boundary before opening a new duplication session.
                DwmFlush();
                _raw = new VideoDib(region.Width, region.Height);
                if (region.Width != format.ContentWidth || region.Height != format.ContentHeight)
                    _scaled = new VideoDib(format.ContentWidth, format.ContentHeight);
                _frame = new VideoDib(format.Width, format.Height);
                if (_monitors.Length == 1)
                {
                    try { _output = new DesktopDuplication.VideoOutput(region); }
                    catch (Exception ex) { Log.Warn("recording: GDI fallback (" + ex.GetType().Name + ")"); }
                }
            }
            catch { Dispose(); throw; }
        }

        private void ValidateMonitor()
        {
            Native.MONITORINFO info = new Native.MONITORINFO { cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO)) };
            if (_monitors == null) throw new InvalidOperationException("Missing display");
            foreach (Rectangle expected in _monitors)
            {
                var tile = Rectangle.Intersect(_region, expected);
                IntPtr mon = Native.MonitorFromPoint(new Native.POINT(tile.Left, tile.Top), 0);
                if (mon == IntPtr.Zero || !Native.GetMonitorInfo(mon, ref info) ||
                    RecordingArea.RectangleOf(info.rcMonitor) != expected)
                    throw new InvalidOperationException("Display configuration changed");
            }
        }

        public IntPtr Capture()
        {
            ValidateMonitor();
            bool changed = true;
            if (_output != null)
            {
                try { changed = _output.Update(_raw.Pixels); }
                catch (Exception ex)
                {
                    if (!_first) throw;
                    _output.Dispose(); _output = null;
                    Log.Warn("recording: first frame GDI fallback (" + ex.GetType().Name + ")");
                    ValidateMonitor();
                }
            }
            if (_output == null)
            {
                // Synchronize once per frame, then composite all monitor crops
                // into one DIB before scaling or drawing the pointer.
                if (_monitors.Length > 1) DwmFlush();
                _raw.CopyDesktop(_region, _monitors);
                if (_monitors.Length > 1) ValidateMonitor();
            }
            _first = false;
            if (_scaled != null && changed) _scaled.CopyFrom(_raw, _format.ContentWidth, _format.ContentHeight);
            _frame.CopyFrom(_scaled ?? _raw, _format.ContentWidth, _format.ContentHeight);
            _frame.DrawPointer(_region, _format);
            _frame.Pad(_format.ContentWidth, _format.ContentHeight);
            return _frame.Pixels;
        }

        public void Dispose()
        {
            if (_output != null) _output.Dispose();
            if (_frame != null) _frame.Dispose();
            if (_scaled != null) _scaled.Dispose();
            if (_raw != null) _raw.Dispose();
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    }
}
