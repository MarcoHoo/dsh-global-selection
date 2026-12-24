// Only fixture processes and synthetic input are used. No global hook or SendInput.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace DshScreenKit
{
    internal static class SelectionTests
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (SelectionWorkerHost.IsWorker(args)) return SelectionWorkerHost.Run(args);
            if (args.Length == 2 && args[0] == SelectionSafetyTests.Fixture) return SelectionSafetyTests.FakeWorker();
            try
            {
                if (args.Length == 1 && args[0] == "--selection-baseline") { SelectionBaseline.Run(); return 0; }
                if (args.Length == 1 && args[0] == "--overwrite-test-clipboard") { ClipboardIntegrationTests.Run(); return 0; }
                Gestures();
                SelectionWindowTests.Run();
                Protocol();
                SelectionSafetyTests.Run();
                CoordinatorTests().GetAwaiter().GetResult();
                ClipboardTests.Run();
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        internal static void Check(bool condition, string what)
        {
            if (!condition) throw new Exception(what);
        }

        private static void Gestures()
        {
            var idle = new MouseMoveFilter(4);
            var start = new Native.POINT(-800, -5);
            for (int i = 0; i < 100000; i++)
                Check(!idle.Crossed(new Native.POINT(i, i)), "idle post");
            idle.Begin(start);
            Check(!idle.Crossed(new Native.POINT(-798, -7)), "tiny jitter");
            int posts = 0;
            for (int i = 0; i < 100000; i++)
                if (idle.Crossed(new Native.POINT(-800 + i, -5))) posts++;
            Check(posts == 1 && !idle.Crossed(start), "single drag threshold post");

            var gesture = new SelectionGestureDetector(4);
            Action<uint, bool> down = (time, own) => gesture.LeftDown(start, time, own, IntPtr.Zero, 500, 6, 6);
            down(uint.MaxValue - 20, false);
            Check(!gesture.LeftUp().HasValue, "single click");
            down(25, false);
            Check(gesture.LeftUp() == CaptureTrigger.Click && gesture.ClickCount == 2, "double click across tick wrap");
            down(45, false);
            Check(gesture.LeftUp() == CaptureTrigger.Click && gesture.ClickCount == 3, "triple click");
            down(48, true);
            gesture.Move(new Native.POINT(500, 10));
            Check(!gesture.LeftUp().HasValue && gesture.ClickCount == 0, "own window");
            down(50, false);
            gesture.Move(new Native.POINT(-797, -2));
            gesture.Move(start);
            Check(gesture.LeftUp() == CaptureTrigger.Drag, "return-to-origin drag");
            down(70, false);
            gesture.Reset();
            Check(!gesture.LeftUp().HasValue, "screenshot cancellation");
            Console.WriteLine("PASS 100000 idle moves = 0 posts, 100000 drag moves = 1 post, click and drag gestures");
        }

        private static void Protocol()
        {
            foreach (SelectionStatus status in Enum.GetValues(typeof(SelectionStatus)))
            {
                using (var pipe = new MemoryStream())
                {
                    var result = status == SelectionStatus.Success ? SelectionResult.FromText("多行\n🎯", "focused")
                        : SelectionResult.Miss(status);
                    SelectionWorkerProtocol.WriteResult(pipe, result);
                    pipe.Position = 0;
                    var read = SelectionWorkerProtocol.ReadResult(pipe);
                    Check(read.Status == status && read.Text == result.Text, "status " + status);
                }
            }
            foreach (var invalid in new byte[][] {
                new byte[4], BitConverter.GetBytes(-1), BitConverter.GetBytes(2097153),
                new byte[] { 3, 0, 0, 0, 123, 125 }, new byte[] { 2, 0, 0, 0, 123, 125 },
            })
            {
                bool rejected = false;
                try { SelectionWorkerProtocol.ReadResult(new MemoryStream(invalid)); }
                catch (Exception) { rejected = true; }
                Check(rejected, "invalid frame");
            }
            foreach (bool preamble in new[] { false, true })
            {
                using (var input = new MemoryStream())
                {
                    byte[] bom = new byte[] { 0xef, 0xbb, 0xbf };
                    if (preamble) input.Write(bom, 0, bom.Length);
                    var first = new SelectionRequest { ProcessName = "fixture", Pane = new string('a', 300) };
                    SelectionWorkerProtocol.WriteRequest(input, first);
                    SelectionWorkerProtocol.WriteRequest(input, new SelectionRequest { ProcessName = "next" });
                    input.Write(bom, 0, bom.Length);
                    SelectionWorkerProtocol.WriteRequest(input, first);
                    input.Position = 0;
                    Check(SelectionWorkerProtocol.ReadRequest(input, true).Pane == first.Pane, "first request length");
                    Check(SelectionWorkerProtocol.ReadRequest(input, false).ProcessName == "next", "following request");
                    bool rejected = false;
                    try { SelectionWorkerProtocol.ReadRequest(input, false); }
                    catch (InvalidDataException) { rejected = true; }
                    Check(rejected, "preamble inside stream");
                }
            }
            foreach (var invalid in new byte[][] {
                new byte[] { 0xef, 0xbb, 0xbf, 4 },
                new byte[] { 0xef, 0xbb, 0xbf, 1, 32, 0, 0 },
                new byte[] { 0xef, 0xbb, 0xbf, 0xef, 0xbb, 0xbf, 1 },
            })
            {
                bool rejected = false;
                try { SelectionWorkerProtocol.ReadRequest(new MemoryStream(invalid), true); }
                catch (EndOfStreamException) { rejected = true; }
                catch (InvalidDataException) { rejected = true; }
                Check(rejected, "invalid request with UTF-8 preamble");
            }
            Console.WriteLine("PASS selection outcomes, malformed packets and first-frame UTF-8 preamble");
        }

        private sealed class View : ISelectionDisplay
        {
            internal bool History;
            internal string Text = "";
            internal int Updates;
            public void Begin(Native.POINT point, CaptureTrigger trigger, string process)
            {
                History = trigger == CaptureTrigger.Hotkey;
                Text = "";
            }
            public void Complete(string text, string process) { History = true; Text = text; Updates++; }
        }

        private sealed class Reader : ISelectionReader
        {
            public int WorkerId { get { return 1; } }
            public bool Busy { get; set; }
            internal int Calls, Budget;
            internal Func<Task<SelectionResult>> Read;
            public Task<SelectionResult> Query(SelectionRequest request, int budget)
            {
                Calls++;
                Budget = budget;
                return Read();
            }
            public void Cancel() { }
            public void Dispose() { }
        }

        private sealed class Fallback : IClipboardFallback
        {
            public bool BlocksReadOnly { get; set; }
            internal int Calls;
            internal bool Timeout;
            public Task<SelectionResult> ReadAsync(SelectionRequest request, Func<bool> current)
            {
                Calls++;
                Check(current() && request.Trigger == CaptureTrigger.Hotkey, "fallback guard");
                return Task.FromResult(Timeout ? SelectionResult.Miss(SelectionStatus.Timeout) :
                    SelectionResult.FromText("fallback", "clipboard"));
            }
        }

        private static SelectionRequest Request(string process, CaptureTrigger trigger = CaptureTrigger.Hotkey)
        {
            return new SelectionRequest { Frame = new IntPtr(900), Pid = 1, ProcessName = process, Trigger = trigger };
        }

        private static void Change(CapturePolicy policy, string action, string app, string value)
        {
            Check(policy.Update(new Dictionary<string, object> {
                { "revision", policy.Snapshot()["revision"] }, { "app", app }, { "action", action }, { "value", value }
            }) == null, "policy update " + action);
        }

        private static async Task CoordinatorTests()
        {
            var config = new HelperConfig();
            var policy = new CapturePolicy(null);
            var reader = new Reader();
            var view = new View();
            var copy = new Fallback();
            bool active = true;
            var paused = new List<string>();
            using (var flow = new SelectionCoordinator(config, policy, view, () => true, reader, copy, r => active))
            {
                flow.AppPaused = paused.Add;
                foreach (SelectionStatus status in Enum.GetValues(typeof(SelectionStatus)))
                {
                    string name = "app" + status;
                    var result = status == SelectionStatus.Success ? SelectionResult.FromText("read", "point")
                        : SelectionResult.Miss(status);
                    reader.Read = () => Task.FromResult(result);
                    int calls = copy.Calls;
                    var pending = flow.CaptureAsync(Request(name));
                    Check(view.History && view.Text.Length == 0, "history available immediately");
                    var outcome = await pending;
                    bool fallback = status == SelectionStatus.Unsupported;
                    Check(outcome == (fallback ? SelectionStatus.Success : status), "outcome " + status);
                    Check(copy.Calls == calls + (fallback ? 1 : 0), "only unsupported can copy");
                    Check(view.Text == (fallback ? "fallback" : result.Text), "display " + status);
                    bool fault = status == SelectionStatus.Timeout || status == SelectionStatus.WorkerCrashed;
                    Check((policy.BlockReason(name, true) != null) == fault, "pause " + status);
                    if (fault)
                    {
                        int reads = reader.Calls;
                        await flow.CaptureAsync(Request(name));
                        Check(view.History && view.Text == "", "paused history");
                        await flow.CaptureAsync(Request(name, CaptureTrigger.Drag));
                        Check(!view.History && reads == reader.Calls, "no reads for paused app");
                    }
                }
                Check(paused.Count == 2, "notifications");
                var electron = Request("unlisted-editor", CaptureTrigger.Drag);
                electron.WindowClass = "Chrome_WidgetWin_1";
                int priorCopies = copy.Calls;
                foreach (var miss in new[] { SelectionRequest.CheckHit(int.MinValue),
                    SelectionResult.Miss(SelectionStatus.Busy, "uia-search-limit") })
                {
                    reader.Read = () => Task.FromResult(miss);
                    Check(await flow.CaptureAsync(electron) == miss.Status && !view.History && reader.Budget == 1250 &&
                        paused.Count == 2 && policy.BlockReason(electron.ProcessName, false) == null, "soft miss leaves app enabled");
                }
                reader.Read = () => Task.FromResult(SelectionResult.FromText("nested text", "focused+ancestor10"));
                Check(await flow.CaptureAsync(electron) == SelectionStatus.Success && view.Text == "nested text" &&
                    priorCopies == copy.Calls, "next drag succeeds without resume or clipboard");
                foreach (var webClass in new[] { "KCefContainerWindow", "CefBrowserWindow",
                    "Chrome_RenderWidgetHostHWND", "Chrome_WidgetWin_1" })
                {
                    int reads = reader.Calls, copiesBefore = copy.Calls;
                    foreach (var trigger in new[] { CaptureTrigger.Click, CaptureTrigger.Drag, CaptureTrigger.Hotkey })
                    {
                        var web = Request("wps", trigger);
                        web.WindowClass = webClass;
                        Check(await flow.CaptureAsync(web) == SelectionStatus.Blocked && flow.LastSkip == "WPS web editor" &&
                            view.History == (trigger == CaptureTrigger.Hotkey) && view.Text.Length == 0, "skip online WPS");
                    }
                    Check(reader.Calls == reads && copiesBefore == copy.Calls, "no web query or copy");
                }
                reader.Read = () => Task.FromResult(SelectionResult.Miss(SelectionStatus.Unsupported));
                int copies = copy.Calls;
                await flow.CaptureAsync(Request("test", CaptureTrigger.Drag));
                await flow.CaptureAsync(Request("test", CaptureTrigger.Click));
                await flow.CaptureAsync(Request("powershell"));
                await flow.CaptureAsync(Request("explorer"));
                var terminal = Request("custom"); terminal.WindowClass = "ConsoleWindowClass";
                await flow.CaptureAsync(terminal);
                foreach (var mode in new[] { "safe", "balanced" })
                {
                    Change(policy, "mode", "", mode);
                    await flow.CaptureAsync(Request("test"));
                }
                Check(copies == copy.Calls, "no automatic, terminal, shell, safe or balanced copies");
                Change(policy, "mode", "", "compatible");
                copy.Timeout = true;
                Check(await flow.CaptureAsync(Request("latency")) == SelectionStatus.Timeout &&
                    policy.BlockReason("latency", true) != null, "clipboard timeout pauses the originating application");
                copy.Timeout = false;
                reader.Read = () => Task.FromResult(SelectionResult.FromText("valid", "window"));
                await flow.CaptureAsync(Request("test", CaptureTrigger.Drag));
                Check(view.Text == "valid", "normal drag");
                config.AutoCapture = false;
                int queries = reader.Calls;
                await flow.CaptureAsync(Request("test", CaptureTrigger.Click));
                Check(reader.Calls == queries, "automatic capture disabled");
                config.AutoCapture = true;
                await StaleRequests(flow, reader, view, v => active = v);
                Check(paused.Contains("original") && policy.BlockReason("next", true) == null, "attribute timeout to source");
            }
            Console.WriteLine("PASS coordinator, history, policy, pauses, supersession and stale results");
            await WorkerFaults();
        }

        private static async Task StaleRequests(SelectionCoordinator flow, Reader reader, View view, Action<bool> foreground)
        {
            foreach (string scenario in new[] { "switch", "dismiss", "replace", "busy", "timeout" })
            {
                int updates = view.Updates;
                var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var pending = new TaskCompletionSource<SelectionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                reader.Read = () => { entered.TrySetResult(true); return pending.Task; };
                var first = flow.CaptureAsync(Request("original", CaptureTrigger.Drag));
                Check(await Task.WhenAny(entered.Task, Task.Delay(2000)) == entered.Task, "first read started");
                if (scenario == "switch" || scenario == "timeout") foreground(false);
                if (scenario == "dismiss") flow.Invalidate();
                if (scenario == "busy")
                {
                    int calls = reader.Calls;
                    Check(await flow.CaptureAsync(Request("next")) == SelectionStatus.Busy &&
                        view.History && reader.Calls == calls, "no delayed manual copy behind a stalled request");
                }
                Task<SelectionStatus> last = null;
                if (scenario == "replace")
                {
                    reader.Read = () => Task.FromResult(SelectionResult.FromText("latest", "point"));
                    var middle = flow.CaptureAsync(Request("original", CaptureTrigger.Drag));
                    last = flow.CaptureAsync(Request("original", CaptureTrigger.Drag));
                    Check(await middle == SelectionStatus.Cancelled, "coalesce intermediate drag");
                }
                pending.SetResult(scenario == "timeout" ? SelectionResult.Miss(SelectionStatus.Timeout) :
                    SelectionResult.FromText("old", "focused"));
                Check(await first != SelectionStatus.Success, "discard old response");
                if (last != null)
                {
                    Check(await last == SelectionStatus.Success && view.Text == "latest", "latest drag only");
                    updates++;
                }
                Check(view.Updates == updates, "unexpected display after " + scenario);
                foreground(true);
            }
        }

        private static async Task WorkerFaults()
        {
            var policy = new CapturePolicy(null);
            var view = new View();
            var copy = new Fallback();
            var reader = new SelectionWorker(SelectionSafetyTests.Fixture);
            using (var flow = new SelectionCoordinator(new HelperConfig(), policy, view, () => true, reader, copy, r => true))
            {
                Check(await flow.CaptureAsync(Request("empty")) == SelectionStatus.Empty && copy.Calls == 0, "empty");
                await flow.CaptureAsync(Request("unsupported"));
                Check(copy.Calls == 1 && view.Text == "fallback", "unsupported");
                foreach (string app in new[] { "slow", "FoxitPDFEditor", "crash", "malformed" })
                {
                    Change(policy, "set", app, "auto");
                    bool timeout = app == "slow" || app == "FoxitPDFEditor";
                    var outcome = await flow.CaptureAsync(Request(app, CaptureTrigger.Drag));
                    Check(outcome == (timeout ? SelectionStatus.Timeout : SelectionStatus.WorkerCrashed), app + " fault");
                    Check(policy.BlockReason(app, true) != null && !view.History && copy.Calls == 1, "pause " + app);
                    await flow.CaptureAsync(Request(app));
                    Check(view.History && view.Text.Length == 0 && reader.WorkerId == 0, "no retry for " + app);
                    Check(SpinWait.SpinUntil(() => !reader.Busy, 2000), "reader released");
                    Check(await flow.CaptureAsync(Request("healthy")) == SelectionStatus.Success, "recovery " + app);
                    Change(policy, "resume", app, "");
                    Check(policy.BlockReason(app, false) == null, "resume " + app);
                }
                Change(policy, "protect", "", "false");
                Check(await flow.CaptureAsync(Request("crash")) == SelectionStatus.WorkerCrashed &&
                    policy.BlockReason("crash", true) == null && copy.Calls == 1, "protection off still rejects failed results");
            }
            Console.WriteLine("PASS simulated 5s wait, permanent hang, crash, malformed pipe, resume and unrelated apps");
        }
    }
}
