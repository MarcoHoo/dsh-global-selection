using System;
using System.Windows;
using System.Windows.Media;

namespace DshScreenKit
{
    internal static class AnnotationStroke
    {
        public static ScreenshotAnnotation Start(ScreenshotTool tool, Color color, int width, bool filled, int px, int py)
        {
            ScreenshotAnnotation a = new ScreenshotAnnotation();
            a.Kind = tool; a.Color = color; a.WidthPx = width;
            a.X1 = a.X2 = px; a.Y1 = a.Y2 = py;
            if (tool == ScreenshotTool.Rectangle || tool == ScreenshotTool.Ellipse) a.Filled = filled;
            a.Points.Add(new Point(px, py));
            return a;
        }

        public static void Update(ScreenshotAnnotation a, int px, int py, bool shift)
        {
            if (a.Kind == ScreenshotTool.Pencil || a.Kind == ScreenshotTool.Marker || a.Kind == ScreenshotTool.Eraser)
            {
                Point last = a.Points[a.Points.Count - 1];
                double dx = px - last.X, dy = py - last.Y;
                if (dx * dx + dy * dy >= 4.0) a.Points.Add(new Point(px, py));
            }
            else
            {
                double x2 = px, y2 = py;
                if (shift && (a.Kind == ScreenshotTool.Rectangle || a.Kind == ScreenshotTool.Ellipse || a.Kind == ScreenshotTool.Mosaic || a.Kind == ScreenshotTool.Blur))
                {
                    double dx = px - a.X1, dy = py - a.Y1;
                    double side = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    x2 = a.X1 + Math.Sign(dx) * side; y2 = a.Y1 + Math.Sign(dy) * side;
                }
                else if (shift && (a.Kind == ScreenshotTool.Arrow || a.Kind == ScreenshotTool.Line))
                {
                    double dx = px - a.X1, dy = py - a.Y1;
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    if (len > 0.5)
                    {
                        double ang = Math.Atan2(dy, dx);
                        double snapped = Math.Round(ang / (Math.PI / 4.0)) * (Math.PI / 4.0);
                        x2 = a.X1 + Math.Cos(snapped) * len; y2 = a.Y1 + Math.Sin(snapped) * len;
                    }
                }
                a.X2 = x2; a.Y2 = y2;
            }
        }

        public static bool Finish(ScreenshotAnnotation a, int px, int py, bool shift)
        {
            Update(a, px, py, shift);
            switch (a.Kind)
            {
                case ScreenshotTool.Pencil:
                case ScreenshotTool.Marker:
                case ScreenshotTool.Eraser:
                    return a.Points.Count >= 2;
                case ScreenshotTool.Rectangle:
                case ScreenshotTool.Ellipse:
                case ScreenshotTool.Mosaic:
                case ScreenshotTool.Blur:
                    return Math.Abs(a.X2 - a.X1) >= 2.0 && Math.Abs(a.Y2 - a.Y1) >= 2.0;
                case ScreenshotTool.Arrow:
                case ScreenshotTool.Line:
                    double dx = a.X2 - a.X1, dy = a.Y2 - a.Y1;
                    return dx * dx + dy * dy >= 9.0;
                default:
                    return false;
            }
        }
    }
}
