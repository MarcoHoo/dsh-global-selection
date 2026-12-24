using System;
using System.Windows;
using System.Collections.Generic;

namespace DshScreenKit
{
    internal static class AnnotationTransform
    {
        public static Rect Bounds(ScreenshotAnnotation a)
        {
            if (a == null) return Rect.Empty;
            if (a.Kind == ScreenshotTool.Pencil || a.Kind == ScreenshotTool.Marker || a.Kind == ScreenshotTool.Eraser)
            {
                if (a.Points == null || a.Points.Count == 0) return new Rect(a.X1, a.Y1, 0, 0);
                double pl = a.Points[0].X, pr = pl, pt = a.Points[0].Y, pb = pt;
                for (int i = 1; i < a.Points.Count; i++)
                {
                    pl = Math.Min(pl, a.Points[i].X); pr = Math.Max(pr, a.Points[i].X);
                    pt = Math.Min(pt, a.Points[i].Y); pb = Math.Max(pb, a.Points[i].Y);
                }
                return new Rect(pl, pt, Math.Max(0, pr - pl), Math.Max(0, pb - pt));
            }
            double l = Math.Min(a.X1, a.X2), t = Math.Min(a.Y1, a.Y2);
            return new Rect(l, t, Math.Abs(a.X2 - a.X1), Math.Abs(a.Y2 - a.Y1));
        }

        public static Point[] Handles(ScreenshotAnnotation a)
        {
            if (a == null) return new Point[0];
            if (a.Kind == ScreenshotTool.Arrow || a.Kind == ScreenshotTool.Line)
                return new Point[] { new Point(a.X1, a.Y1), new Point(a.X2, a.Y2) };
            Rect b = Bounds(a);
            double mx = b.Left + b.Width / 2.0, my = b.Top + b.Height / 2.0;
            return new Point[] {
                new Point(b.Left, b.Top), new Point(mx, b.Top), new Point(b.Right, b.Top),
                new Point(b.Right, my), new Point(b.Right, b.Bottom), new Point(mx, b.Bottom),
                new Point(b.Left, b.Bottom), new Point(b.Left, my) };
        }

        public static ScreenshotAnnotation Clone(ScreenshotAnnotation a)
        {
            if (a == null) return null;
            ScreenshotAnnotation c = new ScreenshotAnnotation();
            c.Kind = a.Kind; c.X1 = a.X1; c.Y1 = a.Y1; c.X2 = a.X2; c.Y2 = a.Y2;
            c.Points = a.Points != null ? new List<Point>(a.Points) : new List<Point>();
            c.Text = a.Text; c.X = a.X; c.Y = a.Y; c.FontSizePx = a.FontSizePx; c.TextWidthPx = a.TextWidthPx;
            c.FontFamily = a.FontFamily; c.Bold = a.Bold; c.Italic = a.Italic;
            c.TextStroke = a.TextStroke; c.AngleDeg = a.AngleDeg; c.CenterX = a.CenterX; c.CenterY = a.CenterY;
            c.Color = a.Color; c.WidthPx = a.WidthPx; c.Filled = a.Filled;
            return c;
        }

        public static void Restore(ScreenshotAnnotation from, ScreenshotAnnotation to)
        {
            if (from == null || to == null) return;
            to.X1 = from.X1; to.Y1 = from.Y1; to.X2 = from.X2; to.Y2 = from.Y2;
            to.Points = from.Points != null ? new List<Point>(from.Points) : new List<Point>();
        }

        public static void Resize(ScreenshotAnnotation a, ScreenshotAnnotation st, int handle, double dx, double dy, int sw, int sh)
        {
            if (a.Kind == ScreenshotTool.Arrow || a.Kind == ScreenshotTool.Line)
            {
                if (handle == 0)
                {
                    a.X1 = Math.Max(0, Math.Min(sw, st.X1 + dx));
                    a.Y1 = Math.Max(0, Math.Min(sh, st.Y1 + dy));
                }
                else
                {
                    a.X2 = Math.Max(0, Math.Min(sw, st.X2 + dx));
                    a.Y2 = Math.Max(0, Math.Min(sh, st.Y2 + dy));
                }
            }
            else
            {
                Rect b = Bounds(st);
                double l = b.Left, t = b.Top, r = b.Right, bm = b.Bottom;
                double minSpan = 2.0;
                switch (handle)
                {
                    case 0: l = Math.Max(0, Math.Min(l + dx, r - minSpan)); t = Math.Max(0, Math.Min(t + dy, bm - minSpan)); break;
                    case 1: t = Math.Max(0, Math.Min(t + dy, bm - minSpan)); break;
                    case 2: r = Math.Max(l + minSpan, Math.Min(sw, r + dx)); t = Math.Max(0, Math.Min(t + dy, bm - minSpan)); break;
                    case 3: r = Math.Max(l + minSpan, Math.Min(sw, r + dx)); break;
                    case 4: r = Math.Max(l + minSpan, Math.Min(sw, r + dx)); bm = Math.Max(t + minSpan, Math.Min(sh, bm + dy)); break;
                    case 5: bm = Math.Max(t + minSpan, Math.Min(sh, bm + dy)); break;
                    case 6: l = Math.Max(0, Math.Min(l + dx, r - minSpan)); bm = Math.Max(t + minSpan, Math.Min(sh, bm + dy)); break;
                    case 7: l = Math.Max(0, Math.Min(l + dx, r - minSpan)); break;
                }
                if (a.Kind == ScreenshotTool.Rectangle || a.Kind == ScreenshotTool.Ellipse || a.Kind == ScreenshotTool.Mosaic || a.Kind == ScreenshotTool.Blur)
                {
                    a.X1 = l; a.Y1 = t; a.X2 = r; a.Y2 = bm;
                }
                else if (a.Kind == ScreenshotTool.Pencil || a.Kind == ScreenshotTool.Marker || a.Kind == ScreenshotTool.Eraser)
                {
                    List<Point> pts = new List<Point>(st.Points.Count);
                    for (int i = 0; i < st.Points.Count; i++)
                    {
                        double nx = b.Width > 0.01 ? l + (st.Points[i].X - b.Left) * (r - l) / b.Width : (l + r) / 2.0;
                        double ny = b.Height > 0.01 ? t + (st.Points[i].Y - b.Top) * (bm - t) / b.Height : (t + bm) / 2.0;
                        pts.Add(new Point(nx, ny));
                    }
                    a.Points = pts;
                }
            }
        }

        public static void Move(ScreenshotAnnotation a, ScreenshotAnnotation st, double dx, double dy, int sw, int sh)
        {
            Rect b = Bounds(st);
            double minDx = -b.Left, maxDx = sw - b.Right; if (minDx > maxDx) { minDx = 0; maxDx = 0; }
            double minDy = -b.Top, maxDy = sh - b.Bottom; if (minDy > maxDy) { minDy = 0; maxDy = 0; }
            double tx = Math.Max(minDx, Math.Min(dx, maxDx));
            double ty = Math.Max(minDy, Math.Min(dy, maxDy));
            if (a.Kind == ScreenshotTool.Pencil || a.Kind == ScreenshotTool.Marker || a.Kind == ScreenshotTool.Eraser)
            {
                List<Point> pts = new List<Point>(st.Points.Count);
                for (int i = 0; i < st.Points.Count; i++) pts.Add(new Point(st.Points[i].X + tx, st.Points[i].Y + ty));
                a.Points = pts;
            }
            else
            {
                a.X1 = st.X1 + tx; a.Y1 = st.Y1 + ty; a.X2 = st.X2 + tx; a.Y2 = st.Y2 + ty;
            }
        }
    }
}
