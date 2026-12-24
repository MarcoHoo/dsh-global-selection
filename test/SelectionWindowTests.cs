using System;
using System.IO;
using System.Threading;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DshScreenKit
{
    // Own message-only window. No foreground app, global input or clipboard.
    internal static class SelectionWindowTests
    {
        private static void Check(bool condition, string description)
        {
            if (!condition) throw new Exception(description);
        }

        internal static void Run()
        {
            Check(AppRules.IsChromiumFrame("Chrome_WidgetWin_1") && AppRules.IsChromiumFrame("Chrome_WidgetWin_0")
                && !AppRules.IsChromiumFrame("Chrome_RenderWidgetHostHWND") && !AppRules.IsChromiumFrame(null),
                "only Chromium frames use the extended search");
            Check(UiaCapture.ParentLimit(true, false) >= 23 && UiaCapture.ParentLimit(true, true) >= 23 &&
                UiaCapture.ParentLimit(true, false) <= 24 && UiaCapture.ParentLimit(true, true) <= 24 &&
                UiaCapture.ParentLimit(false, true) == 6 &&
                UiaCapture.ParentLimit(false, false) == 3, "nested document and bounded native parent limits");
            Check(SelectionRequest.CheckHit(1) == null, "client area");
            for (int hit = 2; hit <= 21; hit++)
                Check(SelectionRequest.CheckHit(hit).Status == SelectionStatus.Blocked, "non-client " + hit);
            Check(UiaCapture.IsTimeout(new TimeoutException()), "provider timeout is still a fault");
            using (var ready = new ManualResetEventSlim())
            using (var finished = new ManualResetEventSlim())
            {
                IntPtr handle = IntPtr.Zero;
                Dispatcher owner = null;
                var thread = new Thread(() =>
                {
                    owner = Dispatcher.CurrentDispatcher;
                    var options = new HwndSourceParameters("ScreenKit selection test") {
                        ParentWindow = new IntPtr(-3), WindowStyle = 0
                    };
                    using (var source = new HwndSource(options))
                    {
                        source.AddHook(delegate(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
                        {
                            if (msg != 0x0084) return IntPtr.Zero;
                            if (!finished.IsSet) { Thread.Sleep(220); finished.Set(); }
                            handled = true;
                            return new IntPtr(1);
                        });
                        handle = source.Handle;
                        ready.Set();
                        Dispatcher.Run();
                    }
                }) { IsBackground = true };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                try
                {
                    Check(ready.Wait(5000), "message-only test window");
                    var point = new Native.POINT(1, 1);
                    var miss = SelectionRequest.CheckHit(Native.HitTestAt(handle, point));
                    Check(miss != null && miss.Status == SelectionStatus.ProviderError, "brief hit-test timeout is not fatal");
                    using (var stream = new MemoryStream())
                    {
                        SelectionWorkerProtocol.WriteResult(stream, miss);
                        stream.Position = 0;
                        var reply = SelectionWorkerProtocol.ReadResult(stream);
                        Check(reply.Status == SelectionStatus.ProviderError && reply.Path == "hit-test-failed" &&
                            !new ApplicationCircuitBreaker().Record("fixture", reply.Status), "hit-test status through IPC");
                    }
                    Check(finished.Wait(3000) && Native.HitTestAt(handle, point) == 1, "next hit test succeeds");
                }
                finally
                {
                    if (owner != null) owner.BeginInvokeShutdown(DispatcherPriority.Normal);
                    Check(thread.Join(3000), "test window closed");
                }
            }
            Console.WriteLine("PASS deep Chromium paths, non-client rejection, real slow WM_NCHITTEST and recovery");
        }
    }
}
