using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow
    {
        private readonly AnnotationHistory _history = new AnnotationHistory();
        private IList<ScreenshotAnnotation> _annotations { get { return _history.Items; } }
        private ScreenshotAnnotation _preview;
        private readonly Border[] _annotationHandleEls = new Border[8];
        private ScreenshotAnnotation _annotationTransformStart;
        private int _annotationHandleIndex = -1;



        private void DeleteActiveAnnotation()
        {
            if (_drag.Kind != Gesture.None || ActiveAnnotation == null || !_history.DeleteLast()) return;
            _annotationTransformStart = null;
            _annotationHandleIndex = -1;
            RefreshHistoryControls("delete");
        }

        private void Undo() { if (_history.Undo()) RefreshHistoryControls("undo"); }
        private void Redo() { if (_history.Redo()) RefreshHistoryControls("redo"); }

        private void ClearAllAnnotations()
        {
            if (!_history.Clear()) return;
            _preview = null;
            _annotationTransformStart = null;
            _annotationHandleIndex = -1;
            _annotationLayer.Preview = null;
            RefreshHistoryControls("clear");
        }

        private void RefreshHistoryControls(string action)
        {
            Log.Info("screenshot: " + action + " total=" + _annotations.Count + " redo=" + _history.RedoCount);
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
            ResetStatus();
            RebuildToolbar();
        }

        // ------------------------------------------------------------------
        // last drawn annotation: geometry, handles and hit-testing
        // ------------------------------------------------------------------
        private ScreenshotAnnotation ActiveAnnotation
        {
            get
            {
                if (_videoMode || _textEditing || _preview != null || _annotations.Count == 0) return null;
                ScreenshotAnnotation last = _annotations[_annotations.Count - 1];
                return (last.Kind == ScreenshotTool.Text || last.Kind == ScreenshotTool.Eraser) ? null : last;
            }
        }

        private void UpdateAnnotationSelectionVisual()
        {
            for (int i = 0; i < 8; i++) if (_annotationHandleEls[i] != null) _annotationHandleEls[i].Visibility = Visibility.Collapsed;
            ScreenshotAnnotation a = ActiveAnnotation;
            if (a == null) return;
            Point[] pts = AnnotationTransform.Handles(a);
            double kx = RootW / _snapshot.PixelWidth, ky = RootH / _snapshot.PixelHeight;
            int n = Math.Min(pts.Length, 8);
            for (int i = 0; i < n; i++)
            {
                Border h = _annotationHandleEls[i];
                Canvas.SetLeft(h, pts[i].X * kx - 5.0);
                Canvas.SetTop(h, pts[i].Y * ky - 5.0);
                h.Visibility = Visibility.Visible;
            }
        }

        private ScreenshotAnnotation HitTextAnnotation(int px, int py)
        {
            if (_videoMode) return null;
            for (int i = _annotations.Count - 1; i >= 0; i--)
            {
                ScreenshotAnnotation a = _annotations[i];
                if (AnnotationHitTest.Text(a, px, py, PxPerDip)) return a;
            }
            return null;
        }

        private bool TryBeginAnnotationHandleGesture(int px, int py)
        {
            ScreenshotAnnotation a = ActiveAnnotation;
            int hit = AnnotationHitTest.Handle(ActiveAnnotation, px, py, PxPerDip);
            if (a == null || hit < 0) return false;
            _annotationTransformStart = AnnotationTransform.Clone(a);
            _annotationHandleIndex = hit;
            _drag.Begin(Gesture.AnnotateResize, px, py);
            return true;
        }

        private bool TryBeginAnnotationMoveGesture(int px, int py)
        {
            ScreenshotAnnotation a = ActiveAnnotation;
            if (a == null || !AnnotationHitTest.Body(a, px, py, PxPerDip)) return false;
            _annotationTransformStart = AnnotationTransform.Clone(a);
            _drag.Begin(Gesture.AnnotateMove, px, py);
            return true;
        }

        private void UpdateAnnotationResize(int px, int py)
        {
            ScreenshotAnnotation active = ActiveAnnotation;
            if (active == null || _annotationTransformStart == null) return;
            AnnotationTransform.Resize(active, _annotationTransformStart, _annotationHandleIndex,
                px - _drag.StartX, py - _drag.StartY, _snapshot.PixelWidth, _snapshot.PixelHeight);
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
        }

        private void UpdateAnnotationMove(int px, int py)
        {
            ScreenshotAnnotation active = ActiveAnnotation;
            if (active == null || _annotationTransformStart == null) return;
            AnnotationTransform.Move(active, _annotationTransformStart,
                px - _drag.StartX, py - _drag.StartY, _snapshot.PixelWidth, _snapshot.PixelHeight);
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
        }

        private void RestoreAnnotationTransform()
        {
            ScreenshotAnnotation a = ActiveAnnotation;
            if (a != null && _annotationTransformStart != null) AnnotationTransform.Restore(_annotationTransformStart, a);
            _annotationTransformStart = null; _annotationHandleIndex = -1;
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
        }

        // ------------------------------------------------------------------
        // annotation gestures
        // ------------------------------------------------------------------
        private void BeginAnnotation(int px, int py)
        {
            ScreenshotAnnotation a = AnnotationStroke.Start(_tool, _currentColor, _strokeWidth, _shapeFilled, px, py);
            _preview = a;
            _annotationLayer.Preview = a;
            _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
            _drag.Begin(Gesture.Annotate, px, py);
        }

        private void UpdateAnnotationPreview(int px, int py)
        {
            if (_preview == null) return;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            AnnotationStroke.Update(_preview, px, py, shift);
            _annotationLayer.InvalidateVisual();
        }

        private void FinishAnnotationPreview(int px, int py)
        {
            if (_preview == null) return;
            ScreenshotAnnotation a = _preview;
            bool keep = AnnotationStroke.Finish(a, px, py, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            _preview = null; _annotationLayer.Preview = null;
            if (keep)
            {
                _history.Commit(a);
                Log.Info("screenshot: annotation added kind=" + a.Kind + " total=" + _annotations.Count);

                _annotationLayer.InvalidateVisual();
                RebuildToolbar();
            }
            else _annotationLayer.InvalidateVisual();
            UpdateAnnotationSelectionVisual();
        }
    }
}
