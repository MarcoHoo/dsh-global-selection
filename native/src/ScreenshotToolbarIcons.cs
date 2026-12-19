// ScreenshotToolbarIcons.cs - Snipaste-style vector icons for the M2 screenshot toolbar.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DshGlobalSelection
{
    internal static class ScreenshotToolbarIcons
    {
        public static FrameworkElement Make(string name, Brush brush, double size)
        {
            Canvas canvas = new Canvas();
            canvas.Width = 16;
            canvas.Height = 16;
            switch (name)
            {
                case "shape":
                    AddStroke(canvas, "M2 3 H9.2 V10.2 H2 Z M14 9.9 A4 4 0 1 1 6 9.9 A4 4 0 1 1 14 9.9 Z", brush, 1.35);
                    break;
                case "arrow":
                    AddStroke(canvas, "M2.2 10.8 L5.8 6.3 L8.4 8.9 L12.4 3.6 M9.2 3.6 H12.4 V6.8", brush, 1.5);
                    break;
                case "rectangle":
                    AddStroke(canvas, "M2.7 3.3 H13.3 V12.7 H2.7 Z", brush, 1.55);
                    break;
                case "ellipse":
                    AddStroke(canvas, "M13.3 8 A5.3 4.8 0 1 1 2.7 8 A5.3 4.8 0 1 1 13.3 8 Z", brush, 1.55);
                    break;
                case "fill-shape":
                    AddStroke(canvas, "M13.3 8 A5.3 4.8 0 1 1 2.7 8 A5.3 4.8 0 1 1 13.3 8 Z", brush, 1.35);
                    AddStroke(canvas, "M4.9 5.7 L10.3 11.1 M6.2 4.2 L11.6 9.6 M3.9 7.2 L9.1 12.4 M8.1 4.7 L11.6 8.2 M4.1 9.3 L7.4 12.6", brush, 0.85);
                    break;
                case "line":
                    AddStroke(canvas, "M2.6 12.0 L13.4 4.0", brush, 1.6);
                    break;
                case "pencil":
                    AddStroke(canvas, "M2.6 13.4 L3.8 9.8 L10.6 3.0 L13.0 5.4 L6.2 12.2 Z M9.6 4.0 L12.0 6.4", brush, 1.45);
                    break;
                case "marker":
                    AddStroke(canvas, "M4.0 10.9 L9.9 5.0 L11.7 6.8 L5.8 12.7 Z M9.8 3.5 L12.5 6.2 M3.0 13.4 H5.6", brush, 1.45);
                    break;
                case "mosaic":
                    AddFill(canvas, "M2 2 H7.2 V7.2 H2 Z", brush);
                    AddFill(canvas, "M8.8 8.8 H14 V14 H8.8 Z", brush);
                    AddStroke(canvas, "M2 2 H14 V14 H2 Z", brush, 1.25);
                    break;
                case "text":
                    AddStroke(canvas, "M3.0 3.5 H13.0 M8 3.5 V13.2", brush, 1.8);
                    break;
                case "eraser":
                    AddStroke(canvas, "M3.0 10.0 L8.0 4.3 C8.5 3.7 9.4 3.6 10.0 4.2 L12.1 6.1 C12.7 6.6 12.8 7.5 12.2 8.1 L7.0 14.0 H3.6 Z M7.0 14.0 H13.2", brush, 1.45);
                    break;
                case "undo":
                    AddStroke(canvas, "M5.7 4.2 L2.7 7.2 L5.7 10.2 M3.0 7.2 H9.6 C12.1 7.2 13.8 8.8 13.8 11.0 C13.8 12.8 12.4 14.0 10.4 14.0", brush, 1.6);
                    break;
                case "redo":
                    AddStroke(canvas, "M10.3 4.2 L13.3 7.2 L10.3 10.2 M13.0 7.2 H6.4 C3.9 7.2 2.2 8.8 2.2 11.0 C2.2 12.8 3.6 14.0 5.6 14.0", brush, 1.6);
                    break;
                case "close":
                    AddStroke(canvas, "M4 4 L12 12 M12 4 L4 12", brush, 1.7);
                    break;
                case "pin":
                    AddStroke(canvas, "M9.7 2.3 L13.7 6.3 L11.8 7.0 L10.3 9.2 L8.1 10.3 L5.7 7.9 L6.8 5.7 L9.0 4.2 Z M7.6 10.4 L4.0 13.9", brush, 1.5);
                    break;
                case "save":
                    AddStroke(canvas, "M2.8 2.8 H10.8 L13.2 5.2 V13.2 H2.8 Z M5.2 2.8 V6.5 H10.2 V2.8 M5.2 8.6 H10.8 V12.6 H5.2 Z", brush, 1.35);
                    break;
                case "copy":
                    AddStroke(canvas, "M5.8 4.0 H12.8 V11.0 H5.8 Z M3.2 6.2 V13.2 H10.2", brush, 1.45);
                    break;
                case "chevron":
                    AddStroke(canvas, "M4 6 L8 10 L12 6", brush, 1.5);
                    break;
                case "underline":
                    AddStroke(canvas, "M2.5 13.2 H13.5", brush, 1.0);
                    break;
                default:
                    AddStroke(canvas, "M3 3 H13 V13 H3 Z", brush, 1.3);
                    break;
            }
            Viewbox vb = new Viewbox();
            vb.Width = size;
            vb.Height = size;
            vb.Stretch = Stretch.Uniform;
            vb.Child = canvas;
            vb.HorizontalAlignment = HorizontalAlignment.Center;
            vb.VerticalAlignment = VerticalAlignment.Center;
            vb.IsHitTestVisible = false;
            return vb;
        }

        private static Path AddStroke(Canvas c, string data, Brush brush, double thickness)
        {
            Path p = new Path();
            p.Data = Geometry.Parse(data);
            p.Stroke = brush;
            p.StrokeThickness = thickness;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.Fill = null;
            c.Children.Add(p);
            return p;
        }

        private static Path AddFill(Canvas c, string data, Brush brush)
        {
            Path p = new Path();
            p.Data = Geometry.Parse(data);
            p.Fill = brush;
            p.Stroke = null;
            c.Children.Add(p);
            return p;
        }
    }
}
