// ScreenshotAnnotation.cs - M2 annotation model, vector renderer and the live overlay layer.
// All coordinates and stroke widths are in virtual-desktop physical pixels so the on-screen
// preview and the exported PNG use the same geometry.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshGlobalSelection
{
    internal enum ScreenshotTool
    {
        None,
        Rectangle,
        Ellipse,
        Arrow,
        Line,
        Pencil,
        Marker,
        Mosaic,
        Text,
        Eraser
    }

    internal sealed class ScreenshotAnnotation
    {
        public ScreenshotTool Kind;
        public double X1, Y1, X2, Y2;
        public List<Point> Points = new List<Point>();
        public string Text = "";
        public double X, Y;
        public double FontSizePx = 24;
        public double TextWidthPx = 360;
        public string FontFamily = "";
        public bool Bold;
        public bool Italic;
        public bool TextStroke;
        public double AngleDeg;
        public double CenterX;
        public double CenterY;
        /// <summary>Renderer-only: 1.0 normally, 0.54 for the dimmed outside-selection pass.</summary>
        public double RenderDimFactor = 1.0;
        public Color Color = Color.FromRgb(0xFF, 0x3B, 0x30);
        public double WidthPx = 4;
        public bool Filled;
    }

    internal static class ScreenshotAnnotationRenderer
    {
        public static BitmapSource RenderExport(BitmapSource snapshot, Int32Rect sel, IList<ScreenshotAnnotation> items)
        {
            if (snapshot == null) return null;
            BitmapSource crop = ScreenCaptureService.Crop(snapshot, sel);
            if (crop == null) return null;
            if (items == null || items.Count == 0) return crop;
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawImage(crop, new Rect(0, 0, sel.Width, sel.Height));
                dc.PushTransform(new TranslateTransform(-sel.X, -sel.Y));
                for (int i = 0; i < items.Count; i++) DrawOne(dc, items[i]);
                dc.Pop();
            }
            RenderTargetBitmap rtb = new RenderTargetBitmap(sel.Width, sel.Height, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        public static void DrawOne(DrawingContext dc, ScreenshotAnnotation a, double dimFactor = 1.0)
        {
            if (a == null) return;
            if (dimFactor < 0) dimFactor = 0;
            if (dimFactor > 1) dimFactor = 1;
            if (dimFactor < 0.9999)
            {
                // Outside the selection we darken the colour itself (opaque), NOT the opacity.
                // This matches Snipaste and the black dim layer over the frozen screen: rgb * factor.
                ScreenshotAnnotation dark = new ScreenshotAnnotation();
                dark.Kind = a.Kind; dark.X1 = a.X1; dark.Y1 = a.Y1; dark.X2 = a.X2; dark.Y2 = a.Y2;
                dark.Points = a.Points; dark.Text = a.Text; dark.X = a.X; dark.Y = a.Y;
                dark.FontSizePx = a.FontSizePx; dark.TextWidthPx = a.TextWidthPx;
                dark.FontFamily = a.FontFamily; dark.Bold = a.Bold; dark.Italic = a.Italic; dark.TextStroke = a.TextStroke;
                dark.AngleDeg = a.AngleDeg; dark.CenterX = a.CenterX; dark.CenterY = a.CenterY;
                dark.RenderDimFactor = dimFactor;
                dark.WidthPx = a.WidthPx; dark.Filled = a.Filled;
                dark.Color = Color.FromArgb(a.Color.A,
                    (byte)Math.Max(0, Math.Min(255, (int)Math.Round(a.Color.R * dimFactor))),
                    (byte)Math.Max(0, Math.Min(255, (int)Math.Round(a.Color.G * dimFactor))),
                    (byte)Math.Max(0, Math.Min(255, (int)Math.Round(a.Color.B * dimFactor))));
                a = dark;
            }
            switch (a.Kind)
            {
                case ScreenshotTool.Rectangle:
                case ScreenshotTool.Ellipse:
                    DrawShape(dc, a);
                    break;
                case ScreenshotTool.Line:
                case ScreenshotTool.Arrow:
                    DrawLineArrow(dc, a);
                    break;
                case ScreenshotTool.Pencil:
                case ScreenshotTool.Marker:
                    DrawStroke(dc, a);
                    break;
                case ScreenshotTool.Text:
                    DrawText(dc, a);
                    break;
            }
        }

        private static Pen MakePen(Color c, double width)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            Pen p = new Pen(b, Math.Max(1.0, width));
            p.StartLineCap = PenLineCap.Round;
            p.EndLineCap = PenLineCap.Round;
            p.LineJoin = PenLineJoin.Round;
            p.Freeze();
            return p;
        }

        private static void DrawShape(DrawingContext dc, ScreenshotAnnotation a)
        {
            double x = Math.Min(a.X1, a.X2), y = Math.Min(a.Y1, a.Y2);
            double w = Math.Abs(a.X2 - a.X1), h = Math.Abs(a.Y2 - a.Y1);
            if (w < 0.5 || h < 0.5) return;
            Pen pen = a.Filled ? null : MakePen(a.Color, a.WidthPx);
            Rect r = new Rect(x, y, w, h);
            Brush fill = null;
            if (a.Filled) { SolidColorBrush fb = new SolidColorBrush(a.Color); fb.Freeze(); fill = fb; }
            if (a.Kind == ScreenshotTool.Ellipse) dc.DrawEllipse(fill, pen, new Point(x + w / 2.0, y + h / 2.0), w / 2.0, h / 2.0);
            else dc.DrawRectangle(fill, pen, r);
        }

        private static void DrawLineArrow(DrawingContext dc, ScreenshotAnnotation a)
        {
            Point p1 = new Point(a.X1, a.Y1);
            Point p2 = new Point(a.X2, a.Y2);
            double dx = p2.X - p1.X, dy = p2.Y - p1.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 0.5) return;
            Pen pen = MakePen(a.Color, a.WidthPx);
            if (a.Kind == ScreenshotTool.Line)
            {
                dc.DrawLine(pen, p1, p2);
                return;
            }
            double ux = dx / len, uy = dy / len;
            double headLen = Math.Min(Math.Max(12.0, a.WidthPx * 4.5), len * 0.85);
            double half = headLen * 0.46;
            Point basePt = new Point(p2.X - ux * headLen, p2.Y - uy * headLen);
            dc.DrawLine(pen, p1, new Point(p2.X - ux * headLen * 0.65, p2.Y - uy * headLen * 0.65));
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(p2, true, true);
                ctx.LineTo(new Point(basePt.X - uy * half, basePt.Y + ux * half), true, true);
                ctx.LineTo(new Point(basePt.X + uy * half, basePt.Y - ux * half), true, true);
            }
            geo.Freeze();
            SolidColorBrush fill = new SolidColorBrush(a.Color);
            fill.Freeze();
            dc.DrawGeometry(fill, null, geo);
        }

        private static void DrawStroke(DrawingContext dc, ScreenshotAnnotation a)
        {
            if (a.Points == null || a.Points.Count < 2) return;
            Color c = a.Color;
            double width = a.WidthPx;
            if (a.Kind == ScreenshotTool.Marker)
            {
                c = Color.FromArgb((byte)Math.Round(255.0 * 0.34), c.R, c.G, c.B);
            }
            Pen pen = MakePen(c, width);
            dc.DrawGeometry(null, pen, BuildSmoothedGeometry(a.Points));
        }

        private static Geometry BuildSmoothedGeometry(List<Point> pts)
        {
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(pts[0], false, false);
                if (pts.Count == 2)
                {
                    ctx.LineTo(pts[1], true, true);
                }
                else
                {
                    for (int i = 1; i < pts.Count - 1; i++)
                    {
                        Point mid = new Point((pts[i].X + pts[i + 1].X) / 2.0, (pts[i].Y + pts[i + 1].Y) / 2.0);
                        ctx.QuadraticBezierTo(pts[i], mid, true, true);
                    }
                    ctx.LineTo(pts[pts.Count - 1], true, true);
                }
            }
            geo.Freeze();
            return geo;
        }

        private static void DrawText(DrawingContext dc, ScreenshotAnnotation a)
        {
            if (string.IsNullOrEmpty(a.Text)) return;
            try
            {
                FontFamily family = string.IsNullOrEmpty(a.FontFamily) ? Ui.Font : new FontFamily(a.FontFamily);
                Typeface tf = new Typeface(family, a.Italic ? FontStyles.Italic : FontStyles.Normal,
                    a.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
                SolidColorBrush brush = new SolidColorBrush(a.Color);
                brush.Freeze();
                FormattedText ft = new FormattedText(a.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    tf, Math.Max(1.0, a.FontSizePx), brush, 1.0);
                // Do not set MaxTextWidth: text is never auto-wrapped. Only explicit newlines
                // (Enter / Shift+Enter in the editor) break lines, in preview and export alike.
                ft.TextAlignment = TextAlignment.Left;
                bool rotated = Math.Abs(a.AngleDeg) > 0.001;
                if (rotated)
                {
                    double cx = a.CenterX, cy = a.CenterY;
                    if (Math.Abs(cx) < 0.001 && Math.Abs(cy) < 0.001)
                    {
                        cx = a.X + (a.TextWidthPx > 1 ? a.TextWidthPx : ft.Width) / 2.0;
                        cy = a.Y + ft.Height / 2.0;
                    }
                    dc.PushTransform(new RotateTransform(a.AngleDeg, cx, cy));
                }
                if (a.TextStroke)
                {
                    Geometry geo = ft.BuildGeometry(new Point(a.X, a.Y));
                    if (geo != null)
                    {
                        double f = Math.Max(0.0, Math.Min(1.0, a.RenderDimFactor));
                        byte outlineByte = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(255.0 * f)));
                        SolidColorBrush outlineBrush = new SolidColorBrush(Color.FromArgb(255, outlineByte, outlineByte, outlineByte));
                        outlineBrush.Freeze();
                        Pen outline = new Pen(outlineBrush, Math.Max(0.5, a.FontSizePx * 0.03));
                        outline.LineJoin = PenLineJoin.Round;
                        outline.Freeze();
                        geo.Freeze();
                        dc.DrawGeometry(brush, outline, geo);
                    }
                }
                else
                {
                    dc.DrawText(ft, new Point(a.X, a.Y));
                }
                if (rotated) dc.Pop();
            }
            catch { }
        }
    }

    /// <summary>Full-virtual-screen element that draws all annotations in physical snapshot pixels.</summary>
    internal sealed class ScreenshotAnnotationLayer : FrameworkElement
    {
        public List<ScreenshotAnnotation> Annotations = new List<ScreenshotAnnotation>();
        public ScreenshotAnnotation Preview;
        public int PixelWidth = 1;
        public int PixelHeight = 1;
        public bool HasSelection;
        public Int32Rect SelectionPx;
        /// <summary>Outside the selection, multiply the annotation colour's RGB by this factor (opaque darkening, not opacity).</summary>
        public double OutsideDimFactor = 0.54;

        public ScreenshotAnnotationLayer()
        {
            IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth <= 1 || ActualHeight <= 1 || PixelWidth < 1 || PixelHeight < 1) return;
            dc.PushTransform(new ScaleTransform(ActualWidth / PixelWidth, ActualHeight / PixelHeight));
            if (HasSelection && SelectionPx.Width > 0 && SelectionPx.Height > 0)
            {
                // Inside the selection: full brightness annotations on top of the bright cut-out.
                dc.PushClip(new RectangleGeometry(new Rect(SelectionPx.X, SelectionPx.Y, SelectionPx.Width, SelectionPx.Height)));
                DrawAll(dc, 1.0);
                dc.Pop();
                // Outside the selection: annotations use the same dim factor as the surrounding frozen screen.
                GeometryGroup outside = new GeometryGroup();
                outside.FillRule = FillRule.EvenOdd;
                outside.Children.Add(new RectangleGeometry(new Rect(0, 0, PixelWidth, PixelHeight)));
                outside.Children.Add(new RectangleGeometry(new Rect(SelectionPx.X, SelectionPx.Y, SelectionPx.Width, SelectionPx.Height)));
                dc.PushClip(outside);
                DrawAll(dc, OutsideDimFactor);
                dc.Pop();
            }
            else
            {
                DrawAll(dc, 1.0);
            }
            dc.Pop();
        }

        private void DrawAll(DrawingContext dc, double dimFactor)
        {
            if (Annotations != null)
            {
                for (int i = 0; i < Annotations.Count; i++) ScreenshotAnnotationRenderer.DrawOne(dc, Annotations[i], dimFactor);
            }
            if (Preview != null) ScreenshotAnnotationRenderer.DrawOne(dc, Preview, dimFactor);
        }
    }
}
