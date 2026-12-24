using System;
using System.Windows;
using System.Windows.Input;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow
    {
        // Text handle gesture state
        private double _textGestureStartFont;
        private double _textGestureCenterX, _textGestureCenterY;
        private double _textGestureStartDist = 1.0;
        private double _textGestureStartPointerAngle;
        private double _textGestureStartAngle;
        private double _textGestureStartX, _textGestureStartY;
        private double _textMoveStartX, _textMoveStartY;



        private int HitTextHandle(int px, int py)
        {
            if (!_textEditing || _textBox == null || _textEditRoot == null) return TextTransform.TextHitNone;
            double W = _textBoxWidthPx;
            double H = Math.Max(1.0, _textBox.Height * PxPerDip);
            return TextTransform.Hit(_textAtPx, W, H, _textAngleDeg, px, py, PxPerDip);
        }

        private bool TryBeginTextHandleGesture(int px, int py)
        {
            int hit = HitTextHandle(px, py);
            if (hit == TextTransform.TextHitNone) return false;
            if (hit == TextTransform.TextHitClose)
            {
                Log.Info("screenshot: text close handle");
                CancelActiveText();
                return true;
            }
            double W = _textBoxWidthPx;
            double H = Math.Max(1.0, _textBox.Height * PxPerDip);
            double cx = _textAtPx.X + W / 2.0, cy = _textAtPx.Y + H / 2.0;
            if (hit == TextTransform.TextHitRotate)
            {
                _drag.Begin(Gesture.TextRotate, px, py);
                _textGestureCenterX = cx; _textGestureCenterY = cy;
                _textGestureStartPointerAngle = Math.Atan2(py - cy, px - cx) * 180.0 / Math.PI;
                _textGestureStartAngle = _textAngleDeg;
                return true;
            }
            if (hit == TextTransform.TextHitEdge)
            {
                _drag.Begin(Gesture.TextMove, px, py);
                _textGestureStartX = px; _textGestureStartY = py;
                _textMoveStartX = _textAtPx.X; _textMoveStartY = _textAtPx.Y;
                return true;
            }
            _drag.Begin(Gesture.TextScale, px, py);
            _textGestureStartFont = _textFontSizePx;
            _textGestureCenterX = cx; _textGestureCenterY = cy;
            double gdx = px - cx, gdy = py - cy;
            _textGestureStartDist = Math.Max(1.0, Math.Sqrt(gdx * gdx + gdy * gdy));
            return true;
        }

        private void UpdateTextScale(int px, int py)
        {
            double newFont = TextTransform.Scale(new Point(_textGestureCenterX, _textGestureCenterY),
                px, py, _textGestureStartDist, _textGestureStartFont, MinFontPx, MaxFontPx);
            if (Math.Abs(newFont - _textFontSizePx) > 0.01)
            {
                _textFontSizePx = newFont;
                if (_textBox != null)
                {
                    _textBox.FontSize = Math.Max(1.0, newFont / PxPerDip);
                    ApplyTextStyleToEditor(); // auto width + height + live preview
                    // Scaling is centred on the input box's geometric centre: keep the centre fixed,
                    // expanding/shrinking equally on both sides instead of anchoring at the top-left.
                    _textAtPx = new Point(_textGestureCenterX - _textBoxWidthPx / 2.0,
                        _textGestureCenterY - (_textBox.Height * PxPerDip) / 2.0);
                    LayoutTextEditChrome();
                }
                SetTextSizeComboText();
                LayoutTextEditChrome();
            }
        }

        private void UpdateTextRotate(int px, int py)
        {
            _textAngleDeg = TextTransform.Rotate(new Point(_textGestureCenterX, _textGestureCenterY),
                px, py, _textGestureStartPointerAngle, _textGestureStartAngle, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            LayoutTextEditChrome();
        }

        private void UpdateTextMove(int px, int py)
        {
            double dx = px - _textGestureStartX, dy = py - _textGestureStartY;
            _textAtPx = new Point(_textMoveStartX + dx, _textMoveStartY + dy);
            LayoutTextEditChrome();
        }
    }
}
