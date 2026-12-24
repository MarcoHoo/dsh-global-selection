// On-demand suggestions for process rules. No window messages or selection probes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace DshScreenKit
{
    internal static class RunningPrograms
    {
        internal static string[] Read()
        {
            int session;
            using (var self = Process.GetCurrentProcess()) session = self.SessionId;

            // One sweep for ranking, including minimized windows. Don't query titles,
            // modules or MainWindowHandle (which scans windows once per process).
            var visible = new HashSet<uint>();
            Native.EnumWindows(delegate(IntPtr window, IntPtr unused) {
                if (Native.IsWindowVisible(window)) visible.Add(Native.PidOfWindow(window));
                return true;
            }, IntPtr.Zero);

            var names = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var process in Process.GetProcesses())
            {
                using (process)
                {
                    try
                    {
                        if (process.SessionId != session) continue;
                        string name = process.ProcessName + ".exe";
                        if (CapturePolicy.Normalize(name).Length == 0) continue;
                        bool hasWindow;
                        names.TryGetValue(name, out hasWindow);
                        names[name] = hasWindow || visible.Contains((uint)process.Id);
                    }
                    catch (InvalidOperationException) { } // Exited during enumeration.
                    catch (System.ComponentModel.Win32Exception) { } // Inaccessible.
                }
            }
            return names.Keys.OrderByDescending(n => names[n])
                .ThenBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }
}
