using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow
    {
        private bool CurrentRect(out int x, out int y, out int w, out int h)
        {
            x = y = w = h = 0;
            if (_hasSelection) { x = _selection.X; y = _selection.Y; w = _selection.Width; h = _selection.Height; return w > 0 && h > 0; }
            if (_drag.Kind == Gesture.Select)
            {
                Int32Rect drag = _drag.DragRect;
                x = drag.X; y = drag.Y; w = drag.Width; h = drag.Height;
                return w > 0 && h > 0;
            }
            return false;
        }

        // Mouse input may arrive much faster than the display refreshes. Retain
        // the latest physical coordinates and lay out the selection once per frame.
        private void QueueSelectionFrame()
        {
            _lastDragTick = Environment.TickCount;
            _selectionDirty = true;
            if (_watchingFrames) return;
            _watchingFrames = true;
            CompositionTarget.Rendering += OnSelectionFrame;
        }

        private void CancelSelectionFrame()
        {
            if (!_watchingFrames) return;
            CompositionTarget.Rendering -= OnSelectionFrame;
            _watchingFrames = _selectionDirty = false;
        }

        private void OnSelectionFrame(object sender, EventArgs e)
        {
            // WPF can raise extra callbacks during layout. A short idle grace
            // period keeps its display clock active between pointer packets.
            if (_closing || !_selectionDirty)
            {
                if (_closing || unchecked(Environment.TickCount - _lastDragTick) >= 50) CancelSelectionFrame();
                return;
            }
            _selectionDirty = false;
            UpdateSelectionVisual();
            if (ToolbarVisible) PositionToolbar();
        }

        private void UpdateSelectionVisual()
        {
            int x, y, w, h;
            bool show = CurrentRect(out x, out y, out w, out h);
            Rect rd = show ? RectDip(x, y, w, h) : Rect.Empty;
            _mask.SetCutout(RootW, RootH, rd);
            if (!show)
            {
                _outline.Visibility = Visibility.Collapsed;
                for (int i = 0; i < 8; i++) _handleEls[i].Visibility = Visibility.Collapsed;
                _infoChip.Visibility = Visibility.Collapsed;
                return;
            }
            Canvas.SetLeft(_outline, rd.X); Canvas.SetTop(_outline, rd.Y);
            _outline.Width = rd.Width; _outline.Height = rd.Height;
            _outline.Visibility = Visibility.Visible;
            if (_hasSelection)
            {
                for (int i = 0; i < 8; i++)
                {
                    Point center = SelectionHandles.Center(rd, i);
                    Ellipse e = _handleEls[i];
                    Canvas.SetLeft(e, center.X - 5); Canvas.SetTop(e, center.Y - 5);
                    e.Visibility = Visibility.Visible;
                }
            }

            if (w != _labelWidth || h != _labelHeight)
            {
                _labelWidth = w; _labelHeight = h;
                _infoText.Text = w + " × " + h + " px" + RecordingHint();
                _infoChip.InvalidateMeasure();
            }
            _infoChip.Visibility = Visibility.Visible;
            Rect display = _videoMode ? SelectionMonitor() : new Rect(0, 0, RootW, RootH);
            _infoChip.MaxWidth = Math.Max(1, display.Width - 8);
            _infoText.TextWrapping = TextWrapping.Wrap;
            if (!_infoChip.IsMeasureValid)
                _infoChip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double iw = _infoChip.DesiredSize.Width, ih = _infoChip.DesiredSize.Height;
            double ix = rd.Left;
            double iy = rd.Top - ih - 5;
            if (iy < display.Top + 4) iy = rd.Top + 5;
            if (ix + iw > display.Right - 4) ix = display.Right - iw - 4;
            Canvas.SetLeft(_infoChip, Math.Max(display.Left + 4, ix));
            Canvas.SetTop(_infoChip, Math.Max(display.Top + 4, iy));
        }

        // ------------------------------------------------------------------
        // hit-testing helpers
        // ------------------------------------------------------------------
        private ScreenshotHandle HitHandle(int px, int py)
        {
            if (!_hasSelection) return ScreenshotHandle.None;
            return SelectionHandles.Hit(_selection, px, py, PxPerDip);
        }

        private static Cursor HandleCursor(ScreenshotHandle h)
        {
            switch (h)
            {
                case ScreenshotHandle.NW: case ScreenshotHandle.SE: return Cursors.SizeNWSE;
                case ScreenshotHandle.NE: case ScreenshotHandle.SW: return Cursors.SizeNESW;
                case ScreenshotHandle.N: case ScreenshotHandle.S: return Cursors.SizeNS;
                case ScreenshotHandle.E: case ScreenshotHandle.W: return Cursors.SizeWE;
            }
            return Cursors.Arrow;
        }

        private bool PointInSelection(int px, int py)
        {
            return _hasSelection && SelectionGeometry.Contains(_selection, px, py);
        }

        private void DipToPixel(Point pos, out int px, out int py)
        {
            SelectionGeometry.ToPixels(pos, _snapshot.PixelWidth, _snapshot.PixelHeight, RootW, RootH, out px, out py);
        }

        private void AdjustSelection(int x, int y)
        {
            _selection = _drag.Adjust(x, y, _snapshot.PixelWidth, _snapshot.PixelHeight);
        }

        private void NudgeSelection(Key key, bool ctrl, bool shift)
        {
            if (!_hasSelection) return;
            _selection = SelectionGeometry.Nudge(_selection, key, ctrl, shift, _snapshot.PixelWidth, _snapshot.PixelHeight);
            int l = _selection.X, t = _selection.Y;
            Log.Info("screenshot: selection nudged " + _selection.Width + "x" + _selection.Height + " at " + l + "," + t);
            UpdateSelectionVisual(); if (ToolbarVisible) PositionToolbar();
        }
    }
}
