using System;
using System.Windows;
using System.Windows.Input;

namespace DshScreenKit
{
    internal static class SelectionGeometry
    {
        public static Int32Rect Between(int x, int y, int endX, int endY)
        {
            return new Int32Rect(Math.Min(x, endX), Math.Min(y, endY), Math.Abs(endX - x), Math.Abs(endY - y));
        }

        public static Rect ToDip(Int32Rect r, int sw, int sh, double width, double height)
        {
            return new Rect(r.X * width / sw, r.Y * height / sh, r.Width * width / sw, r.Height * height / sh);
        }

        public static void ToPixels(Point pos, int sw, int sh, double width, double height, out int px, out int py)
        {
            px = Clamp((int)Math.Round(pos.X * (sw / width)), 0, sw);
            py = Clamp((int)Math.Round(pos.Y * (sh / height)), 0, sh);
        }

        public static bool Contains(Int32Rect r, int x, int y)
        {
            return x >= r.X && y >= r.Y && x < r.X + r.Width && y < r.Y + r.Height;
        }

        public static Int32Rect Resize(Int32Rect start, ScreenshotHandle handle, int dx, int dy, int sw, int sh)
        {
            int left = start.X, top = start.Y;
            int right = left + start.Width, bottom = top + start.Height;
            switch (handle)
            {
                case ScreenshotHandle.NW: left = Clamp(left + dx, 0, right - 1); top = Clamp(top + dy, 0, bottom - 1); break;
                case ScreenshotHandle.N: top = Clamp(top + dy, 0, bottom - 1); break;
                case ScreenshotHandle.NE: right = Clamp(right + dx, left + 1, sw); top = Clamp(top + dy, 0, bottom - 1); break;
                case ScreenshotHandle.E: right = Clamp(right + dx, left + 1, sw); break;
                case ScreenshotHandle.SE: right = Clamp(right + dx, left + 1, sw); bottom = Clamp(bottom + dy, top + 1, sh); break;
                case ScreenshotHandle.S: bottom = Clamp(bottom + dy, top + 1, sh); break;
                case ScreenshotHandle.SW: left = Clamp(left + dx, 0, right - 1); bottom = Clamp(bottom + dy, top + 1, sh); break;
                case ScreenshotHandle.W: left = Clamp(left + dx, 0, right - 1); break;
            }
            return new Int32Rect(left, top, right - left, bottom - top);
        }

        public static Int32Rect Move(Int32Rect start, int dx, int dy, int sw, int sh)
        {
            int nx = Clamp(start.X + dx, 0, sw - start.Width);
            int ny = Clamp(start.Y + dy, 0, sh - start.Height);
            return new Int32Rect(nx, ny, start.Width, start.Height);
        }

        public static Int32Rect Nudge(Int32Rect start, Key key, bool ctrl, bool shift, int sw, int sh)
        {
            int l = start.X, t = start.Y, r = l + start.Width, b = t + start.Height;
            if (key == Key.Left) { if (ctrl) l = Math.Max(0, l - 1); else if (shift) l = Math.Min(r - 1, l + 1); else { int nx = Math.Max(0, l - 1); r = nx + (r - l); l = nx; } }
            else if (key == Key.Right) { if (ctrl) r = Math.Min(sw, r + 1); else if (shift) r = Math.Max(l + 1, r - 1); else { int nx = Math.Min(sw - (r - l), l + 1); r = nx + (r - l); l = nx; } }
            else if (key == Key.Up) { if (ctrl) t = Math.Max(0, t - 1); else if (shift) t = Math.Min(b - 1, t + 1); else { int ny = Math.Max(0, t - 1); b = ny + (b - t); t = ny; } }
            else if (key == Key.Down) { if (ctrl) b = Math.Min(sh, b + 1); else if (shift) b = Math.Max(t + 1, b - 1); else { int ny = Math.Min(sh - (b - t), t + 1); b = ny + (b - t); t = ny; } }
            if (r <= l || b <= t) return start;
            return new Int32Rect(l, t, r - l, b - t);
        }

        private static int Clamp(int v, int lo, int hi) { if (v < lo) return lo; if (v > hi) return hi; return v; }
    }
}
