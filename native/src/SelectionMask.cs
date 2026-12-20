// Four retained strips above the snapshot and annotations, below the editor UI.
using System.Windows;
using System.Windows.Media;

namespace DshGlobalSelection
{
    internal sealed class SelectionMask : FrameworkElement
    {
        private readonly DrawingVisual[] _strips = new DrawingVisual[4];
        private readonly Rect[] _bounds = new Rect[4];
        private static readonly Brush Shade = MakeShade();

        private static Brush MakeShade()
        {
            SolidColorBrush shade = new SolidColorBrush(Color.FromArgb(117, 0, 0, 0)); // 46% black
            shade.Freeze();
            return shade;
        }

        public SelectionMask()
        {
            IsHitTestVisible = false;
            for (int i = 0; i < _strips.Length; i++)
            {
                _strips[i] = new DrawingVisual();
                RenderOptions.SetEdgeMode(_strips[i], EdgeMode.Aliased);
                AddVisualChild(_strips[i]);
            }
        }

        protected override int VisualChildrenCount { get { return _strips.Length; } }
        protected override Visual GetVisualChild(int index) { return _strips[index]; }

        public void SetCutout(double width, double height, Rect selection)
        {
            // An empty selection leaves the first strip covering the entire image.
            if (selection.IsEmpty) selection = new Rect(0, height, 0, 0);
            SetStrip(0, new Rect(0, 0, width, selection.Top));
            SetStrip(1, new Rect(0, selection.Top, selection.Left, selection.Height));
            SetStrip(2, new Rect(selection.Right, selection.Top, System.Math.Max(0, width - selection.Right), selection.Height));
            SetStrip(3, new Rect(0, selection.Bottom, width, System.Math.Max(0, height - selection.Bottom)));
        }

        private void SetStrip(int index, Rect bounds)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) bounds = Rect.Empty;
            if (_bounds[index] == bounds) return;
            _bounds[index] = bounds;
            using (DrawingContext dc = _strips[index].RenderOpen())
            {
                if (!bounds.IsEmpty) dc.DrawRectangle(Shade, null, bounds);
            }
        }
    }
}
