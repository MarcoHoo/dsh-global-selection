// Program.cs - entry point, single instance guard, global exception logging.
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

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

    internal sealed class LaunchArgs
    {
        public string IconPath = "";
        public string DshExe = "";
        public string LogPath = "";
        public string RenderPreviewsDir = "";
        public bool Dev;

        public static LaunchArgs Parse(string[] args)
        {
            LaunchArgs a = new LaunchArgs();
            if (args == null) return a;
            for (int i = 0; i < args.Length; i++)
            {
                string raw = args[i] ?? "";
                string key = raw;
                string val = null;
                int eq = raw.IndexOf('=');
                if (raw.StartsWith("--", StringComparison.Ordinal) && eq > 2)
                {
                    key = raw.Substring(0, eq);
                    val = raw.Substring(eq + 1);
                }
                switch (key)
                {
                    case "--icon":
                        a.IconPath = val ?? Next(args, ref i);
                        break;
                    case "--dsh-exe":
                        a.DshExe = val ?? Next(args, ref i);
                        break;
                    case "--log":
                        a.LogPath = val ?? Next(args, ref i);
                        break;
                    case "--render-previews":
                        a.RenderPreviewsDir = val ?? Next(args, ref i);
                        break;
                    case "--dev":
                        a.Dev = true;
                        break;
                    default:
                        break;
                }
            }
            return a;
        }

        private static string Next(string[] args, ref int i)
        {
            if (i + 1 < args.Length) { i++; return args[i] ?? ""; }
            return "";
        }
    }

    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (SelectionWorker.IsWorker(args)) return SelectionWorker.Run(args);
            if (args.Length == 1 && args[0] == RecordingEncoder.Argument) return RecordingEncoder.Run();
            LaunchArgs a = LaunchArgs.Parse(args);

            // Developer-only offscreen gallery; does not touch the mutex or stdio.
            if (!string.IsNullOrEmpty(a.RenderPreviewsDir))
            {
                try
                {
                    return PreviewRenderer.RenderAll(a.RenderPreviewsDir);
                }
                catch (Exception ex)
                {
                    try
                    {
                        Directory.CreateDirectory(a.RenderPreviewsDir);
                        File.WriteAllText(Path.Combine(a.RenderPreviewsDir, "preview-error.txt"), ex.ToString());
                    }
                    catch { }
                    return 1;
                }
            }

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
