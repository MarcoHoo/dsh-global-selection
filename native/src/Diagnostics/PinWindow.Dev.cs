using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace DshScreenKit
{
    internal sealed partial class PinWindow
    {
        // ------------------------------------------------------------------
        // dev / test helpers
        // ------------------------------------------------------------------
        public void DevDragBegin(int cursorX, int cursorY) { BeginDrag(cursorX, cursorY); }

        public void DevDragMove(int cursorX, int cursorY) { if (_dragging) ContinueDrag(cursorX, cursorY); }
        public void DevDragEnd() { _dragging = false; }
        public void DevResetSizeAndOpacity() { ResetSizeAndOpacity(); }

        public bool DevKey(string chord)
        {
            if (string.IsNullOrEmpty(chord)) return false;
            string s = chord.Trim().ToLowerInvariant();
            bool ctrl = false;
            if (s.StartsWith("ctrl+", StringComparison.Ordinal)) { ctrl = true; s = s.Substring(5); }
            Key key = Key.None;
            switch (s)
            {
                case "1": key = Key.D1; break;
                case "2": key = Key.D2; break;
                case "3": key = Key.D3; break;
                case "4": key = Key.D4; break;
                case "esc": case "escape": key = Key.Escape; break;
                case "w": key = Key.W; break;
                case "+": case "plus": case "=": key = Key.OemPlus; break;
                case "-": case "minus": key = Key.OemMinus; break;
            }
            if (key == Key.None) return false;
            return HandleKey(key, ctrl);
        }

        public void DevWheel(int delta, bool ctrl) { ApplyWheel(delta, ctrl); }

        public Dictionary<string, object> DevState()
        {
            Native.RECT actual = Native.GetWindowRectSafe(_hwnd);
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = Id;
            d["source"] = PinSource;
            d["leftPx"] = _leftPx; d["topPx"] = _topPx;
            d["widthPx"] = _widthPx; d["heightPx"] = _heightPx;
            d["actualLeftPx"] = actual.Left; d["actualTopPx"] = actual.Top;
            d["actualWidthPx"] = actual.Width; d["actualHeightPx"] = actual.Height;
            d["scale"] = _scale; d["opacity"] = _pinOpacity; d["windowOpacity"] = Opacity;
            d["scaleText"] = _scaleText.Text; d["zooming"] = _zooming;
            d["rotationDeg"] = _rotationDeg;
            d["flipH"] = _flipH; d["flipV"] = _flipV;
            d["clickThrough"] = _clickThrough;
            d["visible"] = IsVisible;
            d["hwnd"] = _hwnd.ToInt64();
            d["logicalW"] = _logical.PixelWidth; d["logicalH"] = _logical.PixelHeight;
            d["shadowPadPx"] = ShadowPadPx;
            d["selected"] = _selected;
            d["historyFile"] = HistoryFilePath ?? "";
            d["glowColor"] = _shadow != null ? _shadow.Color.ToString() : "";
            d["glowOpacity"] = _shadow != null ? _shadow.Opacity : 0;
            d["borderColor"] = _borderBrush != null ? _borderBrush.Color.ToString() : "";
            IntPtr hit = IntPtr.Zero;
            try { hit = Native.RootWindowAt(_leftPx + _widthPx / 2, _topPx + _heightPx / 2); } catch { }
            d["hitHwnd"] = hit.ToInt64();
            d["hitIsThis"] = (hit == _hwnd && _hwnd != IntPtr.Zero);
            long ex = 0;
            try { ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64(); } catch { }
            d["exStyle"] = ex;
            d["layered"] = (ex & Native.WS_EX_LAYERED) != 0;
            d["transparent"] = (ex & Native.WS_EX_TRANSPARENT) != 0;
            d["dragging"] = _dragging;
            d["mouseCaptured"] = IsMouseCaptured;
            d["active"] = IsActive;
            return d;
        }
    }
}
