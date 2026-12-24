// Synthetic reader faults. Never load an accessibility provider in a real PDF viewer.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace DshScreenKit
{
    internal static class SelectionSafetyTests
    {
        internal const string Fixture = "--fixture-selection";

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        internal static int FakeWorker()
        {
            Stream input = Console.OpenStandardInput(), output = Console.OpenStandardOutput();
            while (true)
            {
                var request = SelectionRequest.Decode(SelectionWorker.Read(input, 8192));
                if (request.ProcessName == "stuck" || request.ProcessName == "FoxitPDFEditor") Thread.Sleep(Timeout.Infinite);
                if (request.ProcessName == "crash") return 3;
                SelectionWorker.Write(output, new UiaCaptureResult {
                    Path = "focused", Text = "fixture\n中文🎯", SelectionKnown = true
                });
            }
        }

        internal static void Run()
        {
            string[] programs = RunningPrograms.Read();
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in programs)
                Check(name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                    CapturePolicy.Normalize(name).Length != 0 && unique.Add(name), "unique process names only");
            using (var self = Process.GetCurrentProcess())
                Check(unique.Contains(self.ProcessName + ".exe"), "running program in current session");

            string file = Path.Combine(Path.GetTempPath(), "screenkit-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var policy = new CapturePolicy(file);
                Func<string, string, string, string> change = (action, app, value) => policy.Update(new Dictionary<string, object> {
                    { "revision", policy.Snapshot()["revision"] }, { "action", action }, { "app", app }, { "value", value }
                });
                Check(policy.Protect && policy.Mode == "compatible" && policy.BlockReason("other", false) == null &&
                    policy.BlockReason("other", true) == null, "new installations use compatibility with protection");
                Check(change("mode", "", "safe") == null, "switch to safety first");
                policy = new CapturePolicy(file);
                Check(policy.Protect && policy.Mode == "safe" && policy.BlockReason("wps", false) == null &&
                    policy.BlockReason("chrome", false) == null && policy.BlockReason("360-unrelated", false) != null &&
                    policy.BlockReason("other", false) != null && policy.BlockReason("other", true) == null, "saved safety-first mode survives restart");
                const string group = CapturePolicy.WpsGroup;
                Check(change("set", ":other", "off") == "invalid" &&
                    change("resume", group, "") == "invalid", "no other groups or group pauses");
                Check(change("set", "et.exe", "auto") == null && change("set", group, "off") == null, "disable WPS");
                policy = new CapturePolicy(file);
                foreach (var name in new[] { "wps", "ET.EXE", "wpp", "wpsoffice", "wpspdf", "kwps", "ket", "kwpp" })
                    Check(policy.BlockReason(name, false) != null && policy.BlockReason(name, true) != null, "WPS group " + name);
                Check(policy.BlockReason("notepad", false) == null && policy.BlockReason("not-wps", true) == null,
                    "WPS exclusions are exact");
                Check(change("set", group, "manual") == null && policy.BlockReason("et", false) != null &&
                    policy.BlockReason("et", true) == null, "manual group outranks automatic app");
                Check(change("set", "et", "off") == null && change("set", group, "auto") == null &&
                    policy.BlockReason("et", true) != null && policy.BlockReason("wps", false) == null, "specific exclusion");
                Check(policy.Pause("wps") && policy.BlockReason("wps", true) != null && policy.BlockReason("wpp", false) == null &&
                    change("remove", group, "") == null && policy.BlockReason("wps", true) != null &&
                    change("resume", "wps", "") == null && policy.BlockReason("wps", false) == null, "process pause independent of group");
                Check(policy.BlockReason("et", true) != null && change("remove", "et", "") == null &&
                    policy.BlockReason("et", false) == null, "group removal preserves individual rules");
                string[] viewers = { "FoxitPDFEditor", "FoxitPDFReader", "FoxitReader", "FoxitPhantomPDF",
                    "FoxitPDFEditor64", "FoxitPDFReader64" };
                Check(!Json.Serialize(policy.Snapshot()["catalog"]).ToLowerInvariant().Contains("foxit"), "no Foxit exclusion");
                foreach (string name in viewers)
                {
                    Check(policy.BlockReason(name, false) != null && policy.BlockReason(name, true) == null,
                        "safe mode treats " + name + " as an unknown application");
                    Check(change("set", name + ".exe", "auto") == null && policy.BlockReason(name, false) == null,
                        "explicit automatic capture for " + name);
                    Check(change("set", name, "manual") == null && policy.BlockReason(name, false) != null &&
                        policy.BlockReason(name, true) == null, "manual rule for " + name);
                    Check(change("set", name, "off") == null && policy.BlockReason(name, true) != null &&
                        change("remove", name, "") == null, "disable and remove " + name);
                    Check(!AppRules.CanUseClipboardFallback(CaptureTrigger.Drag, name, "test") &&
                        AppRules.CanUseClipboardFallback(CaptureTrigger.Hotkey, name, "test") ==
                        AppRules.CanUseClipboardFallback(CaptureTrigger.Hotkey, "other", "test"), "ordinary clipboard rules");
                }
                Check(change("set", "FoxitPDFEditor", "auto") == null, "enable synthetic editor");
                using (var reader = new SelectionWorker(Fixture))
                {
                    var timeout = reader.Query(new SelectionRequest { ProcessName = "FoxitPDFEditor" }, 1200).Result;
                    Check(timeout.Path == "timeout" && timeout.Text == "" && policy.Pause("FoxitPDFEditor") &&
                        !policy.Pause("foxitpdfeditor.exe"), "a blocked editor triggers a single persistent pause");
                }
                policy = new CapturePolicy(file);
                Check(policy.BlockReason("FoxitPDFEditor", false) == "application auto-paused" &&
                    policy.BlockReason("FoxitPDFEditor", true) == "application auto-paused" &&
                    policy.BlockReason("FoxitPDFReader", true) == null, "pause is per executable and outranks auto");
                Check(change("resume", "FoxitPDFEditor.exe", "") == null && policy.BlockReason("FoxitPDFEditor", false) == null &&
                    change("remove", "FoxitPDFEditor", "") == null, "resume restores original rule");
                foreach (string mode in new[] { "balanced", "compatible" })
                {
                    Check(change("mode", "", mode) == null, "mode " + mode);
                    foreach (string name in viewers)
                        Check(policy.BlockReason(name, false) == null && policy.BlockReason(name, true) == null,
                            "ordinary automatic reads for " + name + " in " + mode);
                }
                Console.WriteLine("PASS Foxit follows app rules, synthetic timeout, persistence and resume");
                Check(change("set", @"C:\tmp\x.exe", "off") == "invalid", "no paths");
                Check(change("set", "Other.exe", "manual") == null && policy.BlockReason("other", false) != null &&
                    policy.BlockReason("OTHER", true) == null, "normalized manual rule");
                Check(change("set", "other", "off") == null && policy.BlockReason("other", true) != null, "disable manual");
                Check(change("remove", "other", "") == null && change("set", "stuck", "auto") == null, "remove and add");
                var stale = new Dictionary<string, object> { { "revision", policy.Snapshot()["revision"] }, { "action", "reset" } };
                Check(policy.Pause("stuck") && !policy.Pause("STUCK.exe") && policy.Update(stale) == "changed", "one notice and stale write");
                policy = new CapturePolicy(file);
                Check(policy.Mode == "compatible" && policy.BlockReason("stuck", true) != null &&
                    policy.BlockReason("other", false) == null && !File.ReadAllText(file).Contains("fixture"), "persistent isolated pause");
                Check(change("mode", "", "safe") == null && change("resume", "stuck", "") == null &&
                    policy.BlockReason("stuck", false) == null && change("protect", "", "false") == null &&
                    !policy.Pause("stuck"), "explicit resume and protection switch");
                Check(change("mode", "", "balanced") == null, "switch to balanced");
                policy = new CapturePolicy(file);
                Check(policy.Mode == "balanced" && !policy.Protect && change("reset", "", "") == null,
                    "preserve custom settings until reset");
                policy = new CapturePolicy(file);
                Check(policy.Mode == "compatible" && policy.Protect && policy.BlockReason("other", false) == null,
                    "reset restores compatibility and protection across restart");
                File.WriteAllText(file, "{");
                policy = new CapturePolicy(file);
                Check(policy.BlockReason("chrome", true) != null && change("mode", "", "balanced") == "storage" &&
                    change("reset", "", "") == null && policy.Protect && policy.Mode == "compatible" && policy.BlockReason("stuck", false) == null &&
                    policy.BlockReason("chrome", false) == null, "corrupt file recovery");
                Console.WriteLine("PASS defaults, rules, persistent pause, revisions, reset and recovery");
            }
            finally { if (File.Exists(file)) File.Delete(file); }

            // Also exercise the production child's entrypoint with a stale window.
            var good = new SelectionRequest { ProcessName = "fixture" };
            using (var real = new SelectionWorker())
                Check(real.Query(good, 3000).Result.Path == "stale", "production protocol");
            var worker = new SelectionWorker(Fixture);
            try
            {
                var first = worker.Query(good, 3000).Result;
                Check(first.Text == "fixture\n中文🎯" && first.SelectionKnown, "IPC framing and Unicode");
                using (var child = Process.GetProcessById(worker.WorkerId))
                {
                    var blocked = worker.Query(new SelectionRequest { ProcessName = "stuck" }, 350);
                    Check(worker.Query(good, 1000).Result.Path == "busy" && !blocked.IsCompleted, "no concurrent query");
                    Check(blocked.Wait(2000) && blocked.Result.Path == "timeout" && child.WaitForExit(2000), "timeout reaps child");
                    Check(SpinWait.SpinUntil(() => !worker.Busy, 1000) && worker.Query(good, 3000).Result.Text == first.Text
                        && worker.WorkerId != child.Id, "fresh worker after timeout");
                }
                Check(worker.Query(new SelectionRequest { ProcessName = "crash" }, 2000).Result.Path == "worker-error",
                    "broken pipe is not a clean miss");
                Check(worker.Query(good, 3000).Result.Text == first.Text, "recovery after crash");
                using (var child = Process.GetProcessById(worker.WorkerId))
                {
                    var blocked = worker.Query(new SelectionRequest { ProcessName = "stuck" }, 3000);
                    worker.Dispose();
                    Check(child.WaitForExit(2000) && blocked.Wait(2000) && blocked.Result.Path == "cancelled", "shutdown while blocked");
                }
            }
            finally { worker.Dispose(); }
            Console.WriteLine("PASS production IPC, busy, timeout, reader reaping, crash recovery and shutdown");
        }
    }
}
