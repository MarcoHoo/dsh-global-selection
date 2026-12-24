// Program.cs - entry point, single instance guard, global exception logging.
using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (SelectionWorkerHost.IsWorker(args)) return SelectionWorkerHost.Run(args);
            if (args.Length == 1 && args[0] == RecordingEncoder.Argument) return RecordingEncoder.Run();
            LaunchArgs a = LaunchArgs.Parse(args);

            if (!string.IsNullOrEmpty(a.RenderPreviewsDir))
                return PreviewRenderer.Run(a.RenderPreviewsDir);

            Log.Init(a.LogPath);

            Mutex mutex = null;
            bool createdNew = true;
            try
            {
                // --dev runs an isolated test helper alongside the installed one.
                string mutexName = "Local\\" + PluginIdentity.Id + (a.Dev ? "-dev" : "");
                mutex = new Mutex(true, mutexName, out createdNew);
            }
            catch (Exception ex)
            {
                Log.Exception("single-instance mutex", ex);
                createdNew = true;
            }
            if (!createdNew)
            {
                Log.Info("another instance owns the " + PluginIdentity.Id + " mutex, exiting quietly");
                try { if (mutex != null) mutex.Dispose(); } catch { }
                return 0;
            }

            AppHost host = null;
            int exitCode = 0;
            try
            {
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    Log.Exception("dispatcher unhandled", e.Exception);
                    try { if (host != null) host.Bridge.SendLog("error", "unhandled UI error (handled)"); } catch { }
                    e.Handled = true;
                };

                Stream stdin = Console.OpenStandardInput();
                Stream stdout = Console.OpenStandardOutput();
                host = new AppHost(stdin, stdout, Dispatcher.CurrentDispatcher, a.IconPath, a.DshExe, a.Dev);
                host.AttachApplication(app);
                host.Start();
                app.Run();
            }
            catch (Exception ex)
            {
                Log.Exception("fatal", ex);
                exitCode = 1;
                try { if (host != null) host.Bridge.SendLog("error", "helper fatal error"); } catch { }
                try { Thread.Sleep(120); } catch { }
            }
            finally
            {
                try { if (host != null) host.Dispose(); } catch { }
                try { if (mutex != null) mutex.ReleaseMutex(); } catch { }
                try { if (mutex != null) mutex.Dispose(); } catch { }
            }
            return exitCode;
        }
    }
}
