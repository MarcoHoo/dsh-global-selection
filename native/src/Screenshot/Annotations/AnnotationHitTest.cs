using System;
using System.Windows;

namespace DshScreenKit
{
    internal static class AnnotationHitTest
    {
        public static int Handle(ScreenshotAnnotation a, int px, int py, double scale)
        {
            if (a == null) return -1;
            Point[] pts = AnnotationTransform.Handles(a);
            double radius = 10.0 * scale;
            double best = radius * radius; int hit = -1;
            for (int i = 0; i < pts.Length && i < 8; i++)
            {
                double dx = px - pts[i].X, dy = py - pts[i].Y; double d = dx * dx + dy * dy;
                if (d <= best) { best = d; hit = i; }
            }
            return hit;
        }

        private static double PointSegmentDistanceSq(double px, double py, double ax, double ay, double bx, double by)
        {
            double vx = bx - ax, vy = by - ay;
            double wx = px - ax, wy = py - ay;
            double len2 = vx * vx + vy * vy;
            double t = len2 <= 0.0001 ? 0 : Math.Max(0, Math.Min(1, (wx * vx + wy * vy) / len2));
            double dx = px - (ax + vx * t), dy = py - (ay + vy * t);
            return dx * dx + dy * dy;
        }

        public static bool Body(ScreenshotAnnotation a, int px, int py, double scale)
        {
            if (a == null) return false;
            double tol = 4.0 * scale;
            if (a.Kind == ScreenshotTool.Arrow || a.Kind == ScreenshotTool.Line)
            {
                double r = Math.Max(8.0 * scale, a.WidthPx / 2.0 + tol);
                return PointSegmentDistanceSq(px, py, a.X1, a.Y1, a.X2, a.Y2) <= r * r;
            }
            Rect b = AnnotationTransform.Bounds(a);
            return px >= b.Left - tol && px <= b.Right + tol && py >= b.Top - tol && py <= b.Bottom + tol;
        }

        public static bool Text(ScreenshotAnnotation a, int px, int py, double scale)
        {
            if (a == null || a.Kind != ScreenshotTool.Text) return false;
            double W = Math.Max(1.0, a.TextWidthPx);
            double H = 2.0 * (a.CenterY - a.Y);
            if (H < 1.0) H = Math.Max(a.FontSizePx * 1.3, 20.0 * scale);
            double cx = a.CenterX, cy = a.CenterY;
            if (Math.Abs(cx) < 0.001 && Math.Abs(cy) < 0.001) { cx = a.X + W / 2.0; cy = a.Y + H / 2.0; }
            double rad = a.AngleDeg * Math.PI / 180.0, cos = Math.Cos(rad), sin = Math.Sin(rad);
            double dx = px - cx, dy = py - cy;
            double ux = cos * dx + sin * dy, uy = -sin * dx + cos * dy;
            double pad = 4.0 * scale;
            return Math.Abs(ux) <= W / 2.0 + pad && Math.Abs(uy) <= H / 2.0 + pad;
        }
    }
}
