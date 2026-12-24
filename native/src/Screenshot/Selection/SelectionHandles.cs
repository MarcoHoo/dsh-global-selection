using System.Windows;

namespace DshScreenKit
{
    internal static class SelectionHandles
    {
        // NW, N, NE, E, SE, S, SW, W. Shared by rendering and hit testing.
        public static Point Center(Rect r, int index)
        {
            double x = (index == 1 || index == 5) ? r.X + r.Width / 2 :
                (index >= 2 && index <= 4 ? r.Right : r.Left);
            double y = (index == 3 || index == 7) ? r.Y + r.Height / 2 :
                (index >= 4 && index <= 6 ? r.Bottom : r.Top);
            return new Point(x, y);
        }

        public static ScreenshotHandle Hit(Int32Rect selection, int px, int py, double scale)
        {
            double radius = 10.0 * scale;
            Rect bounds = new Rect(selection.X, selection.Y, selection.Width, selection.Height);
            double best = radius * radius; ScreenshotHandle hit = ScreenshotHandle.None;
            for (int i = 0; i < 8; i++)
            {
                Point center = Center(bounds, i);
                double dx = px - center.X, dy = py - center.Y; double d = dx * dx + dy * dy;
                if (d <= best) { best = d; hit = (ScreenshotHandle)(i + 1); }
            }
            return hit;
        }
    }
}
