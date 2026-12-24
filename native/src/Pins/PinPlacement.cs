using System;
using System.Drawing;
using System.Windows.Forms;

namespace DshScreenKit
{
    // Physical pixels of the image itself. The transparent window reserve and
    // shadow must not count towards what the user can see and drag.
    internal static class PinPlacement
    {
        private const int GripSize = 60;

        public static Rectangle[] WorkAreas()
        {
            return Array.ConvertAll(Screen.AllScreens, screen => screen.WorkingArea);
        }

        public static bool IsOnScreen(int left, int top, int width, int height, Rectangle[] areas)
        {
            var image = new Rectangle(left, top, width, height);
            foreach (Rectangle area in areas)
                if (area.IntersectsWith(image)) return true;
            return false;
        }

        // Find the smallest correction that leaves a usable grip on ONE monitor.
        // A virtual desktop rectangle can include gaps between offset monitors.
        public static void KeepVisible(ref int left, ref int top, int width, int height, Rectangle[] areas)
        {
            int bestLeft = left, bestTop = top;
            long bestDistance = long.MaxValue;
            foreach (Rectangle area in areas)
            {
                int gripX = Math.Min(GripSize, Math.Min(width, area.Width));
                int gripY = Math.Min(GripSize, Math.Min(height, area.Height));
                int x = Math.Max(area.Left + gripX - width, Math.Min(left, area.Right - gripX));
                int y = Math.Max(area.Top + gripY - height, Math.Min(top, area.Bottom - gripY));
                if (x == left && y == top) return;
                long dx = x - left, dy = y - top;
                long distance = dx * dx + dy * dy;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                bestLeft = x;
                bestTop = y;
            }
            left = bestLeft;
            top = bestTop;
        }

        public static Native.POINT Cursor(out Native.RECT work)
        {
            Native.POINT cursor;
            if (!Native.GetCursorPos(out cursor)) cursor = new Native.POINT(0, 0);
            Native.RECT monitor;
            uint dpi;
            if (!Native.TryGetWorkArea(cursor, out work, out monitor, out dpi)) work = Native.GetVirtualScreenRect();
            return cursor;
        }

        public static Native.POINT Centered(Native.POINT cursor, Native.RECT work, int width, int height)
        {
            return new Native.POINT(CenterAxis(cursor.X, work.Left, work.Right, width),
                CenterAxis(cursor.Y, work.Top, work.Bottom, height));
        }

        private static int CenterAxis(int cursor, int start, int end, int size)
        {
            // Keep the image inside the work area, or the work area inside an oversized image.
            // Of all positions with maximum visibility, choose the closest to cursor-centered.
            int farEdge = end - size;
            return Math.Max(Math.Min(start, farEdge), Math.Min(cursor - size / 2, Math.Max(start, farEdge)));
        }
    }
}
