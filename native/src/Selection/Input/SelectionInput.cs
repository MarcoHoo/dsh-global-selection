using System;

namespace DshScreenKit
{
    // Route button and wheel messages even when automatic capture is off:
    // tray dismissal, pin selection and the existing popup still need them.
    internal sealed class SelectionInput : IDisposable
    {
        private readonly MouseHook _hook;
        private readonly ToolbarController _toolbar;
        private readonly SelectionCoordinator _coordinator;
        private readonly SelectionGestureDetector _gesture;
        private bool _suspended;

        internal Action OutsideMouseDown;
        internal Action<int, int> MouseDownObserver;
        internal SelectionGestureDetector Gesture { get { return _gesture; } }

        internal SelectionInput(ToolbarController toolbar, SelectionCoordinator coordinator)
        {
            _toolbar = toolbar;
            _coordinator = coordinator;
            int threshold = Math.Max(Native.GetSystemMetrics(Native.SM_CXDRAG), 4);
            _gesture = new SelectionGestureDetector(threshold);
            _hook = new MouseHook(threshold, Receive);
        }

        internal void Configure(bool track)
        {
            if (track != _hook.TrackMovement) _gesture.Reset();
            _hook.TrackMovement = track;
        }

        internal void Suspend(bool value)
        {
            _suspended = value;
            _hook.Suspend(value);
            _gesture.Reset();
        }

        internal void Receive(int message, Native.POINT point, uint time)
        {
            if (_suspended) return;
            if (message == Native.WM_MOUSEMOVE) { _gesture.Move(point); return; }
            if (message == Native.WM_LBUTTONUP)
            {
                var trigger = _gesture.LeftUp();
                if (_hook.TrackMovement && trigger.HasValue)
                    _coordinator.Start(point, trigger.Value, _gesture.Origin, _gesture.DownWindow);
                return;
            }
            if (message == Native.WM_MOUSEWHEEL || message == Native.WM_MOUSEHWHEEL)
            {
                if (!_toolbar.IsOwnPoint(point.X, point.Y)) _toolbar.HideToolbar();
                return;
            }
            try { if (MouseDownObserver != null) MouseDownObserver(point.X, point.Y); }
            catch (Exception ex) { Log.Exception("mouse down observer", ex); }

            bool own = _toolbar.IsOwnPoint(point.X, point.Y);
            if (message == Native.WM_LBUTTONDOWN)
            {
                _coordinator.LastSkip = "";
                _gesture.LeftDown(point, time, own, _hook.TrackMovement && !own ? Native.WindowFromPoint(point) : IntPtr.Zero,
                    Native.GetDoubleClickTime(), Math.Max(Native.GetSystemMetrics(Native.SM_CXDOUBLECLK), 6),
                    Math.Max(Native.GetSystemMetrics(Native.SM_CYDOUBLECLK), 6));
            }
            else if (!own) _gesture.Reset();
            if (own) return;
            try { if (OutsideMouseDown != null) OutsideMouseDown(); }
            catch (Exception ex) { Log.Exception("outside mouse down", ex); }
            _toolbar.ClosePopups();
        }

        public void Dispose()
        {
            _suspended = true;
            _hook.Dispose();
        }
    }
}
