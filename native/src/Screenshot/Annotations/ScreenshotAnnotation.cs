// ScreenshotAnnotation.cs - M2 annotation model, vector renderer and the live overlay layer.
// All coordinates and stroke widths are in virtual-desktop physical pixels so the on-screen
// preview and the exported PNG use the same geometry.
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshScreenKit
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
        Blur,
        Text,
        Eraser
    }

    internal sealed class ScreenshotAnnotation
    {
        // Only geometry, width and the redaction variant change in place on a
        // committed mark. Avoid rebuilding a large filter on an identical mouse-up.
        private ScreenshotTool _kind;
        private double _x1, _y1, _x2, _y2, _widthPx = 4;
        private List<Point> _points = new List<Point>();
        public ScreenshotTool Kind
        {
            get { return _kind; }
            set { if (_kind != value) InvalidateDrawing(); _kind = value; }
        }
        public double X1 { get { return _x1; } set { SetValue(ref _x1, value); } }
        public double Y1 { get { return _y1; } set { SetValue(ref _y1, value); } }
        public double X2 { get { return _x2; } set { SetValue(ref _x2, value); } }
        public double Y2 { get { return _y2; } set { SetValue(ref _y2, value); } }
        public double WidthPx { get { return _widthPx; } set { SetValue(ref _widthPx, value); } }
        // Add points only to uncached freehand previews. Edits replace the list.
        public List<Point> Points
        {
            get { return _points; }
            set { InvalidateDrawing(); _points = value; }
        }

        private void SetValue(ref double field, double value)
        {
            if (field == value) return;
            field = value;
            InvalidateDrawing();
        }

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
        public Color Color = Color.FromRgb(0xFF, 0x3B, 0x30);
        public bool Filled;

        // One immutable drawing per committed mark, shared between the editor and
        // export. It contains only this mark (including its filtered pixels), never
        // the selection mask. Text edits replace the mark, transforms invalidate it.
        private DrawingGroup _drawing;
        private BitmapSource _source;

        public void InvalidateDrawing()
        {
            _drawing = null;
            _source = null;
        }

        public Drawing GetDrawing(BitmapSource snapshot)
        {
            if (_drawing == null || !ReferenceEquals(snapshot, _source))
            {
                DrawingGroup group = new DrawingGroup();
                using (DrawingContext dc = group.Open()) ScreenshotAnnotationRenderer.DrawOne(dc, this, snapshot);
                group.Freeze();
                _source = snapshot;
                _drawing = group;
            }
            return _drawing;
        }
    }
}
