using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DshScreenKit
{
    internal static class ScreenshotModuleTests
    {
        private static void Check(bool ok, string operation)
        {
            if (!ok) throw new InvalidOperationException(operation);
        }

        public static void Run()
        {
            var screen = new Native.RECT { Left = -3840, Top = -1080, Right = 1920, Bottom = 2160 };
            var area = SelectionGeometry.Between(2111, 1556, 259, 228);
            var absolute = ScreenshotSession.ScreenArea(screen, area);
            Check(absolute.X == -3581 && absolute.Y == -852 && absolute.Width == 1852 && absolute.Height == 1328, "negative origin");
            foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2, 2.5, 3 })
            {
                double width = screen.Width / scale, height = screen.Height / scale + .25;
                var dip = SelectionGeometry.ToDip(area, screen.Width, screen.Height, width, height);
                int x, y;
                SelectionGeometry.ToPixels(dip.TopLeft, screen.Width, screen.Height, width, height, out x, out y);
                Check(x == area.X && y == area.Y, "DIP top left");
                SelectionGeometry.ToPixels(dip.BottomRight, screen.Width, screen.Height, width, height, out x, out y);
                Check(x == 2111 && y == 1556 && !SelectionGeometry.Contains(area, x, y), "DIP right edge");
                SelectionGeometry.ToPixels(new Point(-100, height + 500), screen.Width, screen.Height, width, height, out x, out y);
                Check(x == 0 && y == screen.Height, "clamped edges");
                for (int i = 0; i < 8; ++i)
                {
                    var center = SelectionHandles.Center(new Rect(area.X, area.Y, area.Width, area.Height), i);
                    var hit = SelectionHandles.Hit(area, (int)center.X, (int)center.Y, scale);
                    Check((int)hit == i + 1, "eight resize handles");
                    var drag = new SelectionGesture();
                    drag.BeginSelection(Gesture.Resize, area, (int)center.X, (int)center.Y, hit);
                    foreach (int offset in new[] { -9000, -10, 0, 20, 9000 })
                    {
                        var resized = drag.Adjust((int)center.X + offset, (int)center.Y + offset, screen.Width, screen.Height);
                        Check(resized.Width >= 1 && resized.Height >= 1 && resized.X >= 0 && resized.Y >= 0 &&
                            resized.X + resized.Width <= screen.Width && resized.Y + resized.Height <= screen.Height, "clamp crossing edges");
                    }
                    drag.End();
                    Check(drag.Previous == area && drag.Kind == Gesture.None, "restore drag");
                }
            }
            var top = SelectionGeometry.Move(area, -5000, -5000, screen.Width, screen.Height);
            Check(top.Width == area.Width && top.Height == area.Height && top.X == 0 && top.Y == 0, "clamped move");
            Check(SelectionGeometry.Nudge(top, Key.Right, true, false, screen.Width, screen.Height).Width == top.Width + 1, "keyboard resize");
            VerifyAnnotations();
            VerifySession();
            Console.WriteLine("PASS virtual desktop, seven DPI scales, gestures, annotation history and capture handoff");
        }

        private static void VerifyAnnotations()
        {
            var rect = AnnotationStroke.Start(ScreenshotTool.Rectangle, Colors.Red, 4, false, 25, 30);
            AnnotationStroke.Update(rect, 87, 83, true);
            double preview = rect.Y2;
            Check(AnnotationStroke.Finish(rect, 87, 83, true) && rect.Y2 == preview && rect.Y2 == 92, "keep constrained shape");
            var line = AnnotationStroke.Start(ScreenshotTool.Line, Colors.Blue, 3, false, 0, 0);
            Check(AnnotationStroke.Finish(line, 81, 73, true) && Math.Abs(line.X2 - line.Y2) < .0001, "snap line");
            Check(AnnotationHitTest.Body(line, 41, 41, 1) && !AnnotationHitTest.Body(line, 75, 3, 1), "line distance");
            var copy = AnnotationTransform.Clone(rect);
            AnnotationTransform.Move(rect, copy, -300, -250, 500, 500);
            Check(rect.X1 == 0 && rect.Y1 == 0, "keep annotation in bounds");
            AnnotationTransform.Restore(copy, rect);
            Check(rect.X1 == 25 && rect.Y1 == 30, "cancel annotation move");
            Check(TextTransform.Scale(new Point(40, 50), 120, 50, 40, 24, 10, 120) == 48, "scale from center");
            Check(TextTransform.Rotate(new Point(), 0, 40, 0, 110, true) == -165, "rotation snap and wrap");
            var history = new AnnotationHistory();
            history.Commit(line);
            Check(history.DeleteLast() && history.CanUndo && history.Undo() && history.Items[0] == line, "undo final deletion");
            history.Commit(rect);
            Check(history.Undo() && history.Redo() && history.Items[1] == rect, "redo in order");
            int index = history.BeginTextEdit(line);
            history.CancelTextEdit(line, index);
            Check(history.Items[0] == line && history.Items[1] == rect, "cancel edit in place");
            history.Undo();
            history.Commit(line);
            Check(history.RedoCount == 0, "invalidate redo after commit");
            for (int i = 0; i < 110; i++) history.Commit(AnnotationTransform.Clone(rect));
            Check(history.Items.Count == 100 && history.Clear() && !history.CanUndo, "bounded undo");
        }

        private static void VerifySession()
        {
            int suspend = 0, resume = 0;
            var gate = new ScreenshotSession(() => suspend++, () => resume++);
            gate.Begin();
            gate.RecordingFinished();
            Check(resume == 0 && gate.Active, "preparation failure keeps editor");
            gate.EditorClosed(true);
            gate.EditorClosed(false);
            Check(resume == 0 && gate.Active, "retain through encoding");
            gate.RecordingFinished();
            gate.RecordingFinished();
            Check(resume == 1 && !gate.Active, "resume exactly once");
            gate.Begin();
            gate.EditorClosed(false);
            gate.Dispose();
            Check(suspend == 2 && resume == 2 && !gate.Active, "capture cancellation");
            gate.Begin();
            gate.EditorClosed(true);
            gate.Dispose();
            Check(resume == 3 && !gate.Active, "release on shutdown");
            var failure = new ScreenshotSession(delegate { throw new InvalidOperationException(); }, () => resume++);
            try { failure.Begin(); } catch (InvalidOperationException) { }
            Check(resume == 4 && !failure.Active, "failed startup");
        }
    }
}
