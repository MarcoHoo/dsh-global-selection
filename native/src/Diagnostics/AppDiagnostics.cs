using System;
using System.Threading;
using System.Threading.Tasks;

namespace DshScreenKit
{
    internal static class AppDiagnostics
    {
        private static int _installed;

        public static void Install()
        {
            if (Interlocked.Exchange(ref _installed, 1) != 0) return;
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Log.Exception("AppDomain unhandled", e.ExceptionObject as Exception);
            };
            TaskScheduler.UnobservedTaskException += delegate(object s, UnobservedTaskExceptionEventArgs e)
            {
                Log.Exception("unobserved task", e.Exception);
                e.SetObserved();
            };
        }
    }
}
