using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace DshScreenKit
{
    // No accessibility queries, application lookups, or synchronous UI work
    // in this callback. Post at most one move for a left-button gesture.
    internal sealed class MouseHook : IDisposable
    {
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private readonly Native.LowLevelMouseProc _proc;
        private readonly Action<int, Native.POINT, uint> _receive;
        private readonly MouseMoveFilter _movement;
        private IntPtr _hook;
        private bool _suspended;
        private int _epoch;
        internal bool TrackMovement;

        internal MouseHook(int threshold, Action<int, Native.POINT, uint> receive)
        {
            _movement = new MouseMoveFilter(threshold);
            _receive = receive;
            _proc = Hook;
            try
            {
                _hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _proc, Native.GetModuleHandle(null), 0);
                if (_hook == IntPtr.Zero) Log.Warn("SetWindowsHookEx(WH_MOUSE_LL) failed win32=" + Marshal.GetLastWin32Error());
                else Log.Info("mouse hook installed");
            }
            catch (Exception ex) { Log.Exception("mouse hook install", ex); }
        }

        internal void Suspend(bool value)
        {
            _epoch++;
            _suspended = value;
            _movement.Reset();
        }

        private IntPtr Hook(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0 && !_suspended)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    if ((msg == Native.WM_MOUSEMOVE && _movement.Watching) ||
                        msg == Native.WM_LBUTTONDOWN || msg == Native.WM_LBUTTONUP ||
                        msg == Native.WM_RBUTTONDOWN || msg == Native.WM_MBUTTONDOWN || msg == Native.WM_XBUTTONDOWN ||
                        msg == Native.WM_MOUSEWHEEL || msg == Native.WM_MOUSEHWHEEL)
                    {
                        var info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                        if (msg == Native.WM_LBUTTONDOWN && TrackMovement) _movement.Begin(info.pt);
                        else if (msg == Native.WM_LBUTTONUP || !TrackMovement) _movement.Reset();
                        if (msg != Native.WM_MOUSEMOVE || _movement.Crossed(info.pt))
                            Post(msg, info.pt, info.time, _epoch);
                    }
                }
                catch { }
            }
            return Native.CallNextHookEx(_hook, code, wParam, lParam);
        }

        private void Post(int message, Native.POINT point, uint time, int epoch)
        {
            _dispatcher.BeginInvoke(new Action(delegate
            {
                if (_suspended || epoch != _epoch) return;
                try { _receive(message, point, time); }
                catch (Exception ex) { Log.Exception("mouse message", ex); }
            }), DispatcherPriority.Input);
        }

        public void Dispose()
        {
            Suspend(true);
            if (_hook == IntPtr.Zero) return;
            try { Native.UnhookWindowsHookEx(_hook); } catch { }
            _hook = IntPtr.Zero;
        }
    }
}
