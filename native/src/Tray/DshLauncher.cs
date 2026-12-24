using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;

namespace DshScreenKit
{
    // ---------------------------------------------------------------------
    // "Open DeepSeek Harness" helper for the tray.
    // ---------------------------------------------------------------------
    internal static class DshLauncher
    {
        public static bool Open(string dshExe)
        {
            try
            {
                string exeName = null;
                if (!string.IsNullOrEmpty(dshExe))
                {
                    try { exeName = System.IO.Path.GetFileNameWithoutExtension(dshExe); } catch { }
                }
                List<string> names = new List<string>();
                if (!string.IsNullOrEmpty(exeName)) names.Add(exeName);
                if (!names.Contains("DeepSeek Harness")) names.Add("DeepSeek Harness");

                foreach (string name in names)
                {
                    Process[] procs;
                    try { procs = Process.GetProcessesByName(name); } catch { continue; }
                    foreach (Process p in procs)
                    {
                        try
                        {
                            IntPtr h = p.MainWindowHandle;
                            if (h == IntPtr.Zero) continue;
                            if (Native.IsIconic(h)) Native.ShowWindow(h, Native.SW_RESTORE);
                            else Native.ShowWindow(h, Native.SW_SHOW);
                            bool ok = Native.SetForegroundWindow(h);
                            if (!ok)
                            {
                                try { Native.AllowSetForegroundWindow(0xFFFFFFFF); } catch { }
                                ok = Native.SetForegroundWindow(h);
                            }
                            if (!ok)
                            {
                                try { Native.BringWindowToTop(h); Native.SwitchToThisWindow(h, true); } catch { }
                            }
                            Log.Info("open-dsh: focused existing window pid=" + p.Id + " ok=" + ok);
                            return true;
                        }
                        catch (Exception ex) { Log.Exception("open-dsh window", ex); }
                        finally { try { p.Dispose(); } catch { } }
                    }
                }
                if (!string.IsNullOrEmpty(dshExe) && File.Exists(dshExe))
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = dshExe;
                    psi.UseShellExecute = true;
                    try { psi.WorkingDirectory = System.IO.Path.GetDirectoryName(dshExe); } catch { }
                    try { Process.Start(psi); Log.Info("open-dsh: launched --dsh-exe"); return true; } catch (Exception ex) { Log.Exception("open-dsh launch", ex); }
                }
                Log.Warn("open-dsh: no running DeepSeek Harness window and no launchable --dsh-exe");
            }
            catch (Exception ex) { Log.Exception("open-dsh", ex); }
            return false;
        }
    }
}
