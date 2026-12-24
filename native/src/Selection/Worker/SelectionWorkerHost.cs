using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace DshScreenKit
{
    internal static class SelectionWorkerHost
    {
        internal const string Argument = "--selection-worker";
        private static readonly ISelectionProvider Wps = new WpsSelectionProvider();
        private static readonly ISelectionProvider Uia = new UiaSelectionProvider();

        private static SelectionResult Inspect(SelectionRequest request)
        {
            if (!request.IsForeground()) return SelectionResult.Miss(SelectionStatus.Stale);
            request.WindowClass = Native.ClassNameOf(request.Frame);
            if (AppRules.IsShellSurfaceForClicks(request.ProcessName, request.WindowClass))
                return SelectionResult.Miss(SelectionStatus.Stale);
            var provider = AppRules.IsWpsProcess(request.ProcessName) ? Wps : Uia;
            return provider.Read(request);
        }

        internal static bool IsWorker(string[] args) { return args.Length == 2 && args[0] == Argument; }

        internal static int Run(string[] args)
        {
            try
            {
                // A provider may block forever, including while a pipe is closing.
                // Watch the original process handle independently of the read loop.
                using (Process parent = Process.GetProcessById(int.Parse(args[1])))
                {
                    parent.EnableRaisingEvents = true;
                    parent.Exited += delegate { Environment.Exit(0); };
                    if (parent.HasExited) return 0;
                    Stream input = Console.OpenStandardInput(), output = Console.OpenStandardOutput();
                    bool firstFrame = true;
                    while (true)
                    {
                        var request = SelectionWorkerProtocol.ReadRequest(input, firstFrame);
                        firstFrame = false;
                        SelectionResult result;
                        try
                        {
                            // UIA runs on MTA. WPS COM has a dedicated STA inside this worker.
                            result = Task.Run(() => Inspect(request)).GetAwaiter().GetResult();
                        }
                        catch (TimeoutException) { result = SelectionResult.Miss(SelectionStatus.Timeout); }
                        catch { result = SelectionResult.Miss(SelectionStatus.ProviderError); }
                        SelectionWorkerProtocol.WriteResult(output, result);
                        if (result.Status == SelectionStatus.Timeout) return 0;
                    }
                }
            }
            catch (EndOfStreamException) { return 0; }
            catch { return 1; }
        }
    }
}
