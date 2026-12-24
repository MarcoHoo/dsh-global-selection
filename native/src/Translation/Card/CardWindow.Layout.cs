using System;
using System.Windows;
using System.Windows.Controls.Primitives;

namespace DshScreenKit
{
    internal sealed partial class CardWindow
    {
        // ------------------------------------------------------------------
        // geometry
        // ------------------------------------------------------------------
        private void PlaceSavedPosition()
        {
            if (_hwnd == IntPtr.Zero || !_savedHasPosition) return;
            try
            {
                Native.RECT wr;
                if (!Native.GetWindowRect(_hwnd, out wr)) return;
                Native.POINT refPt = new Native.POINT
                {
                    X = _savedLeft + Math.Max(1, _savedWidth) / 2,
                    Y = _savedTop + Math.Max(1, _savedHeight) / 2
                };
                Native.RECT work, mon;
                uint dpi;
                if (!Native.TryGetWorkArea(refPt, out work, out mon, out dpi))
                {
                    work.Left = 0; work.Top = 0; work.Right = 3840; work.Bottom = 2100;
                }
                int x = _savedLeft, y = _savedTop;
                if (x + wr.Width > work.Right) x = work.Right - wr.Width;
                if (x < work.Left) x = work.Left;
                if (y + wr.Height > work.Bottom) y = work.Bottom - wr.Height;
                if (y < work.Top) y = work.Top;
                Native.SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0,
                    Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            }
            catch (Exception ex) { Log.Exception("card saved position", ex); }
        }

        public void Reposition()
        {
            if (_hwnd == IntPtr.Zero || _resizing || _resetting) return;
            try
            {
                Native.RECT wr;
                if (!Native.GetWindowRect(_hwnd, out wr)) return;
                int w = wr.Width, h = wr.Height;
                if (w <= 0 || h <= 0) return;

                int dpi = Native.DpiForWindowSafe(_hwnd);
                if (dpi < 48) dpi = 96;
                double s = dpi / 96.0;

                Native.RECT work, mon;
                uint mdpi;
                Native.POINT refPt = _freeLayout
                    ? new Native.POINT { X = wr.Left + w / 2, Y = wr.Top + h / 2 }
                    : _anchor;
                if (!Native.TryGetWorkArea(refPt, out work, out mon, out mdpi))
                {
                    work.Left = 0; work.Top = 0; work.Right = 3840; work.Bottom = 2100;
                }

                // Once the user has moved/resized the card it owns its position.
                // Content changes (loading → streaming → done) may still grow an
                // auto-height card, so only clamp the window inside the current
                // monitor's work area instead of snapping back to the selection.
                if (_freeLayout)
                {
                    int fx = wr.Left, fy = wr.Top;
                    if (fx + w > work.Right) fx = work.Right - w;
                    if (fx < work.Left) fx = work.Left;
                    if (fy + h > work.Bottom) fy = work.Bottom - h;
                    if (fy < work.Top) fy = work.Top;
                    if (fx != wr.Left || fy != wr.Top)
                    {
                        Native.SetWindowPos(_hwnd, IntPtr.Zero, fx, fy, 0, 0,
                            Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                    }
                    return;
                }

                int shadow = (int)Math.Round(CardView.ShadowMargin * s);
                int cardW = w - 2 * shadow;
                int cardH = h - 2 * shadow;
                if (cardW <= 0 || cardH <= 0) return;
                int edge = (int)Math.Round(10 * s);
                int gapDown = (int)Math.Round(20 * s);
                int gapUp = (int)Math.Round(14 * s);

                if (!_placed)
                {
                    int spaceBelow = work.Bottom - edge - (_anchor.Y + gapDown);
                    // Prefer below; flip above when less than ~350 DIP is available.
                    _flipY = spaceBelow < (int)Math.Round(350 * s);
                    _placed = true;
                }

                int cardLeft = _anchor.X - (int)Math.Round(26 * s);
                if (cardLeft < work.Left + edge) cardLeft = work.Left + edge;
                if (cardLeft + cardW > work.Right - edge) cardLeft = work.Right - edge - cardW;

                int cardTop;
                if (_flipY) cardTop = _anchor.Y - gapUp - cardH;
                else cardTop = _anchor.Y + gapDown;
                if (cardTop < work.Top + edge) cardTop = work.Top + edge;
                if (cardTop + cardH > work.Bottom - edge) cardTop = work.Bottom - edge - cardH;
                if (cardTop < work.Top + edge) cardTop = work.Top + edge;

                int x = cardLeft - shadow;
                int y = cardTop - shadow;
                Native.SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0,
                    Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            }
            catch (Exception ex) { Log.Exception("card reposition", ex); }
        }

        // ------------------------------------------------------------------
        // user layout: drag header, resize grip, double-click reset
        // ------------------------------------------------------------------
        private void OnHeaderDragRequested()
        {
            if (!_open || _resizing || _resetting) return;
            Native.RECT before = Native.GetWindowRectSafe(_hwnd);
            _moving = true;
            try
            {
                try { DragMove(); }
                catch (InvalidOperationException) { return; }
            }
            catch (Exception ex)
            {
                Log.Exception("card drag", ex);
            }
            finally
            {
                _moving = false;
            }
            if (!_open) return;
            Native.RECT after = Native.GetWindowRectSafe(_hwnd);
            if (after.Left != before.Left || after.Top != before.Top)
            {
                _freeLayout = true;
                Reposition();
                RememberPosition();
                Log.Info("card moved to " + after.Left + "," + after.Top);
            }
        }

        private void OnResizeStarted(object sender, DragStartedEventArgs e)
        {
            if (!_open || _resizing || _resetting) return;
            try
            {
                Native.RECT wr;
                if (!Native.GetWindowRect(_hwnd, out wr)) return;
                Native.POINT refPt = new Native.POINT { X = wr.Left + wr.Width / 2, Y = wr.Top + wr.Height / 2 };
                Native.RECT work, mon;
                uint dpi;
                if (!Native.TryGetWorkArea(refPt, out work, out mon, out dpi))
                {
                    work.Left = 0; work.Top = 0; work.Right = 3840; work.Bottom = 2100;
                }
                double s = Native.DpiForWindowSafe(_hwnd) / 96.0;
                if (s < 0.5) s = 1.0;
                _resizeMaxWidth = Math.Max(CardView.MinWindowWidth, (work.Right - wr.Left) / s);
                _resizeMaxHeight = Math.Max(CardView.MinWindowHeight, (work.Bottom - wr.Top) / s);
                _resizing = true;
                _freeLayout = true;
                MinWidth = CardView.MinWindowWidth;
                MinHeight = CardView.MinWindowHeight;
                MaxWidth = double.PositiveInfinity;
                MaxHeight = double.PositiveInfinity;
                if (SizeToContent != SizeToContent.Manual)
                {
                    double curW = ActualWidth;
                    double curH = ActualHeight;
                    SizeToContent = SizeToContent.Manual;
                    Width = curW;
                    Height = curH;
                }
            }
            catch (Exception ex)
            {
                _resizing = false;
                Log.Exception("card resize start", ex);
            }
        }

        private void OnResizeDelta(object sender, DragDeltaEventArgs e)
        {
            if (!_resizing) return;
            try
            {
                Width = Math.Min(Math.Max(Width + e.HorizontalChange, CardView.MinWindowWidth), _resizeMaxWidth);
                Height = Math.Min(Math.Max(Height + e.VerticalChange, CardView.MinWindowHeight), _resizeMaxHeight);
            }
            catch (Exception ex) { Log.Exception("card resize delta", ex); }
        }

        private void OnResizeCompleted(object sender, DragCompletedEventArgs e)
        {
            if (!_resizing) return;
            _resizing = false;
            try
            {
                _freeLayout = true;
                Reposition();
                RememberSize();
                _savedSourceHeight = _view.SourceHeight;
                Native.RECT wr = Native.GetWindowRectSafe(_hwnd);
                Log.Info("card resized to " + wr.Width + "x" + wr.Height);
            }
            catch (Exception ex) { Log.Exception("card resize complete", ex); }
        }

        private void OnSourceResizeCompleted(object sender, EventArgs e)
        {
            if (!_open) return;
            try
            {
                _savedSourceHeight = _view.SourceHeight;
                Reposition();
                Log.Info("source height adjusted: box=" + _view.SourceBoxHeight.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                    + "dip body=" + _view.BodyHeight.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "dip");
            }
            catch (Exception ex) { Log.Exception("source height complete", ex); }
        }

        private void OnSourceHeightReset(object sender, EventArgs e)
        {
            _savedSourceHeight = double.NaN;
            if (!_open) return;
            try
            {
                Reposition();
                Log.Info("source height reset to default");
            }
            catch (Exception ex) { Log.Exception("source height reset", ex); }
        }

        private void RememberPosition()
        {
            Native.RECT wr = Native.GetWindowRectSafe(_hwnd);
            if (wr.Width <= 0 || wr.Height <= 0) return;
            _savedHasPosition = true;
            _savedLeft = wr.Left;
            _savedTop = wr.Top;
        }

        private void RememberSize()
        {
            Native.RECT wr = Native.GetWindowRectSafe(_hwnd);
            if (wr.Width <= 0 || wr.Height <= 0) return;
            _savedHasPosition = true;
            _savedHasSize = true;
            _savedLeft = wr.Left;
            _savedTop = wr.Top;
            _savedWidth = wr.Width;
            _savedHeight = wr.Height;
        }

        private void ResetLayout()
        {
            if (!_open) return;
            try
            {
                _freeLayout = false;
                _placed = false;
                _resizing = false;
                _moving = false;
                _resetting = true;
                _savedHasPosition = false;
                _savedHasSize = false;
                _savedSourceHeight = double.NaN;
                _view.SetSourceHeight(double.NaN);
                MinWidth = 0;
                MinHeight = 0;
                MaxWidth = double.PositiveInfinity;
                SizeToContent = SizeToContent.Height;
                MaxHeight = CardView.ShadowMargin * 2 + 520;
                Width = CardView.WindowWidth;
                Height = double.NaN;
                UpdateLayout();
                _resetTimer.Stop();
                _resetTimer.Start();
                Log.Info("card layout reset to automatic");
            }
            catch (Exception ex) { Log.Exception("card layout reset", ex); }
        }

        public Native.RECT CardRectPhysical()
        {
            Native.RECT r = Native.GetWindowRectSafe(_hwnd);
            if (_hwnd == IntPtr.Zero) return r;
            double s = Native.DpiForWindowSafe(_hwnd) / 96.0;
            int shadow = (int)Math.Round(CardView.ShadowMargin * s);
            r.Left += shadow; r.Top += shadow; r.Right -= shadow; r.Bottom -= shadow;
            return r;
        }
    }
}
