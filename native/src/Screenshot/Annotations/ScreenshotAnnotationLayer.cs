// ScreenshotAnnotation.cs - M2 annotation model, vector renderer and the live overlay layer.
// All coordinates and stroke widths are in virtual-desktop physical pixels so the on-screen
// preview and the exported PNG use the same geometry.
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    /// <summary>Full-virtual-screen element that draws all annotations in physical snapshot pixels.</summary>
    internal sealed class ScreenshotAnnotationLayer : FrameworkElement
    {
        public IList<ScreenshotAnnotation> Annotations = new List<ScreenshotAnnotation>();
        public BitmapSource Snapshot;
        public ScreenshotAnnotation Preview;
        public int PixelWidth = 1;
        public int PixelHeight = 1;

        public ScreenshotAnnotationLayer()
        {
            IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if ((Annotations.Count == 0 && Preview == null) ||
                ActualWidth <= 1 || ActualHeight <= 1 || PixelWidth < 1 || PixelHeight < 1) return;
            dc.PushTransform(new ScaleTransform(ActualWidth / PixelWidth, ActualHeight / PixelHeight));
            for (int i = 0; i < Annotations.Count; i++)
                dc.DrawDrawing(Annotations[i].GetDrawing(Snapshot));
            if (Preview != null)
            {
                if (Preview.Kind == ScreenshotTool.Blur || Preview.Kind == ScreenshotTool.Mosaic)
                    dc.DrawDrawing(Preview.GetDrawing(Snapshot));
                else
                    ScreenshotAnnotationRenderer.DrawOne(dc, Preview, Snapshot);
            }
            dc.Pop();
        }
    }
}
