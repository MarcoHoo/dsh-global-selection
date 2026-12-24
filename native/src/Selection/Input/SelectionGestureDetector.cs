using System;

namespace DshScreenKit
{
    // The native hook sees mouse-down before the dispatcher does. Track the
    // threshold here so a fast drag returning to the origin is still a drag.
    internal sealed class MouseMoveFilter
    {
        private readonly int _threshold;
        private Native.POINT _origin;
        internal bool Watching { get; private set; }

        internal MouseMoveFilter(int threshold) { _threshold = Math.Max(4, threshold); }

        internal void Begin(Native.POINT origin) { _origin = origin; Watching = true; }
        internal void Reset() { Watching = false; }

        internal bool Crossed(Native.POINT point)
        {
            if (!Watching) return false;
            long dx = (long)point.X - _origin.X, dy = (long)point.Y - _origin.Y;
            if (Math.Abs(dx) < _threshold && Math.Abs(dy) < _threshold &&
                dx * dx + dy * dy < (long)_threshold * _threshold) return false;
            Watching = false;
            return true;
        }
    }

    internal sealed class SelectionGestureDetector
    {
        private readonly MouseMoveFilter _movement;
        private Native.POINT _lastClick;
        private uint _lastTime;
        internal bool Down { get; private set; }
        internal bool Own { get; private set; }
        internal bool Dragging { get; private set; }
        internal int ClickCount { get; private set; }
        internal Native.POINT Origin { get; private set; }
        internal IntPtr DownWindow { get; private set; }

        internal SelectionGestureDetector(int threshold) { _movement = new MouseMoveFilter(threshold); }

        internal void Reset()
        {
            Down = Own = Dragging = false;
            ClickCount = 0;
            _movement.Reset();
        }

        internal void LeftDown(Native.POINT point, uint time, bool own, IntPtr window,
            uint doubleClickTime, int width, int height)
        {
            Down = true;
            Own = own;
            Dragging = false;
            Origin = point;
            DownWindow = window;
            if (own) { ClickCount = 0; _movement.Reset(); return; }
            _movement.Begin(point);
            bool next = ClickCount > 0 && unchecked(time - _lastTime) <= doubleClickTime &&
                Math.Abs((long)point.X - _lastClick.X) <= width && Math.Abs((long)point.Y - _lastClick.Y) <= height;
            ClickCount = next ? ClickCount + 1 : 1;
            _lastTime = time;
            _lastClick = point;
        }

        internal void Move(Native.POINT point)
        {
            if (_movement.Crossed(point)) Dragging = true;
        }

        internal CaptureTrigger? LeftUp()
        {
            if (!Down) return null;
            bool own = Own, drag = Dragging;
            Down = Own = Dragging = false;
            _movement.Reset();
            if (own) return null;
            if (drag) { ClickCount = 0; return CaptureTrigger.Drag; }
            return ClickCount >= 2 ? (CaptureTrigger?)CaptureTrigger.Click : null;
        }
    }
}
