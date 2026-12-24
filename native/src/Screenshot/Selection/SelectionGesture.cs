using System;
using System.Windows;

namespace DshScreenKit
{
    internal enum Gesture { None, Select, Move, Resize, Annotate, TextScale, TextRotate, TextMove, AnnotateResize, AnnotateMove }

    internal sealed class SelectionGesture
    {
        public Gesture Kind { get; private set; }
        public ScreenshotHandle Handle { get; private set; }
        public Int32Rect Previous { get; private set; }
        public int StartX { get; private set; }
        public int StartY { get; private set; }
        public int X { get; private set; }
        public int Y { get; private set; }

        public Int32Rect DragRect { get { return SelectionGeometry.Between(StartX, StartY, X, Y); } }

        public void Begin(Gesture kind, int x, int y)
        {
            Kind = kind;
            StartX = x;
            StartY = y;
            Track(x, y);
        }

        public void BeginSelection(Gesture kind, Int32Rect previous, int x, int y, ScreenshotHandle handle = ScreenshotHandle.None)
        {
            Previous = previous;
            Handle = handle;
            Begin(kind, x, y);
        }

        public void Track(int x, int y) { X = x; Y = y; }

        public Int32Rect Adjust(int x, int y, int width, int height)
        {
            int dx = x - StartX, dy = y - StartY;
            if (Kind == Gesture.Resize) return SelectionGeometry.Resize(Previous, Handle, dx, dy, width, height);
            if (Kind == Gesture.Move) return SelectionGeometry.Move(Previous, dx, dy, width, height);
            throw new InvalidOperationException("No adjustable selection");
        }

        public void End()
        {
            Kind = Gesture.None;
            Handle = ScreenshotHandle.None;
        }
    }
}
