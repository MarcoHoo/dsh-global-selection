using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace DshScreenKit
{
    // Dispatcher-owned orchestration. Only the generation check and the native
    // foreground check are also called on the clipboard STA. Never wait for a
    // provider on the UI thread, and never retry a failed provider as a copy.
    internal sealed class SelectionCoordinator : IDisposable
    {
        private readonly HelperConfig _config;
        private readonly CapturePolicy _policy;
        private readonly ISelectionDisplay _display;
        private readonly ISelectionReader _reader;
        private readonly IClipboardFallback _clipboard;
        private readonly Func<bool> _enabled;
        private readonly Func<SelectionRequest, bool> _foreground;
        private readonly uint _ownPid = (uint)Process.GetCurrentProcess().Id;
        private volatile int _generation;
        private bool _disposed;
        private Task<SelectionResult> _running;
        internal CaptureTrigger Trigger { get; private set; }
        internal string LastSkip = "";
        internal Action<string> AppPaused;

        internal SelectionCoordinator(HelperConfig config, CapturePolicy policy, ISelectionDisplay display,
            Func<bool> enabled, ISelectionReader reader, IClipboardFallback clipboard,
            Func<SelectionRequest, bool> foreground = null)
        {
            _config = config;
            _policy = policy;
            _display = display;
            _enabled = enabled;
            _reader = reader;
            _clipboard = clipboard;
            _foreground = foreground ?? (request => request.IsForeground());
        }

        internal void Invalidate() { _generation++; }

        internal void Cancel()
        {
            Invalidate();
            _reader.Cancel();
        }

        internal int BeginCapture(Native.POINT anchor, CaptureTrigger trigger, string process)
        {
            Invalidate();
            int generation = _generation;
            Trigger = trigger;
            _display.Begin(anchor, trigger, process);
            return generation;
        }

        internal void CompleteCapture(int generation, string text, string process)
        {
            if (generation != _generation || _disposed || !_enabled() || string.IsNullOrWhiteSpace(text)) return;
            if (Trigger != CaptureTrigger.Dev && _policy.BlockReason(process, Trigger == CaptureTrigger.Hotkey) != null) return;
            _display.Complete(text, process);
        }

        internal async void Start(Native.POINT anchor, CaptureTrigger trigger, Native.POINT down, IntPtr downWindow)
        {
            if (_disposed || !_enabled()) return;
            try { await CaptureAsync(SelectionRequest.Foreground(anchor, trigger, down, downWindow)); }
            catch (Exception ex) { Log.Exception("capture pipeline", ex); }
        }

        private SelectionStatus Skip(string reason)
        {
            LastSkip = reason;
            return SelectionStatus.Blocked;
        }

        internal async Task<SelectionStatus> CaptureAsync(SelectionRequest request)
        {
            var trigger = request.Trigger;
            bool manual = trigger == CaptureTrigger.Hotkey;
            string process = request.ProcessName;
            if (_disposed || !_enabled()) return SelectionStatus.Cancelled;
            if (!manual && !_config.AutoCapture) return Skip("autoCapture disabled");
            if (AppRules.IsLockOrLogon(process)) return Skip("lock/logon foreground");
            if (_config.SkipDSH && AppRules.IsDshProcess(process)) return Skip("DSH process");

            // A blocked manual request must still clear the previous selection
            // and open History immediately. No blocked request starts a worker.
            int generation = BeginCapture(request.Anchor, trigger, process);
            if (request.Frame == IntPtr.Zero) return Skip("no foreground window");
            if (request.Pid == _ownPid) return Skip("own window is foreground");
            string blocked = _policy.BlockReason(process, manual);
            if (blocked != null) return Skip(blocked);
            if (AppRules.IsShellSurfaceForClicks(process, request.WindowClass)) return Skip("shell surface");
            if (!manual && !request.InsideFrame) return Skip("anchor outside foreground window");

            WpsCapture pane = null;
            if (AppRules.IsWpsProcess(process))
            {
                // A standalone web frame needs no child-window walk at all.
                if (WpsCapture.IsWebHostClass(request.WindowClass)) return Skip("WPS web editor");
                bool web;
                if (!WpsCapture.TryResolve(request.Frame, out pane, out web) || pane == null ||
                    !pane.Accepts(trigger, request.DownWindow, request.Anchor))
                    return Skip(web ? "WPS web editor" : "WPS editor unavailable");
                request.Pane = pane.Identity;
            }
            LastSkip = "";
            // Let the source finish processing mouse-up. If the previous request
            // is still in flight, only the most recent gesture can take its place.
            await Task.Delay(manual ? 15 : trigger == CaptureTrigger.Click ? 50 : 30);
            if (generation != _generation) return SelectionStatus.Cancelled;
            var previous = _running;
            // A fast repeated gesture can follow the preceding read. A hung
            // provider must not queue a Ctrl+C seconds after the hotkey.
            if (previous != null && await Task.WhenAny(previous, Task.Delay(100)) != previous)
                return SelectionStatus.Busy;
            if (!Current(generation, request, pane)) return SelectionStatus.Stale;
            if (_reader.Busy || _clipboard.BlocksReadOnly)
            {
                LastSkip = "reader busy";
                return SelectionStatus.Busy;
            }

            bool chromium = AppRules.IsChromiumLike(process) || AppRules.IsChromiumFrame(request.WindowClass);
            int budget = pane != null ? pane.BudgetMs : chromium ? 1250 : 1100;
            if (_reader.WorkerId == 0) budget += 400;
            var pending = ReadAsync(generation, request, pane, budget);
            _running = pending;
            SelectionResult result;
            try { result = await pending; }
            finally { if (ReferenceEquals(_running, pending)) _running = null; }
            if (result.Status != SelectionStatus.Success) return result.Status;
            if (!Current(generation, request, pane)) return SelectionStatus.Stale;
            CompleteCapture(generation, result.Text, process);
            return SelectionStatus.Success;
        }

        private bool Current(int generation, SelectionRequest request, WpsCapture pane)
        {
            return generation == _generation && !_disposed && _enabled() && _foreground(request) &&
                (request.Trigger == CaptureTrigger.Hotkey || _config.AutoCapture) &&
                _policy.BlockReason(request.ProcessName, request.Trigger == CaptureTrigger.Hotkey) == null &&
                (pane == null || pane.IsCurrent());
        }

        private async Task<SelectionResult> ReadAsync(int generation, SelectionRequest request, WpsCapture pane, int budget)
        {
            string process = request.ProcessName;
            var read = await _reader.Query(request, budget);
            Log.Info("selection result proc=" + process + " path=" + read.Path + " ms=" + read.ElapsedMs +
                " chars=" + read.Text.Length + " status=" + read.Status + " trigger=" + request.Trigger);
            if (read.Status == SelectionStatus.Unsupported && pane == null && _policy.Mode == "compatible" &&
                AppRules.CanUseClipboardFallback(request.Trigger, process, request.WindowClass) &&
                Current(generation, request, pane))
            {
                read = await _clipboard.ReadAsync(request, () => generation == _generation && _foreground(request));
            }
            // Attribute faults to the original application, even after a switch.
            if (!_disposed && _policy.RecordFailure(process, read.Status))
            {
                Log.Warn("selection auto-paused proc=" + process);
                if (AppPaused != null) AppPaused(CapturePolicy.Normalize(process));
            }
            return read;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Invalidate();
            _reader.Dispose();
        }
    }
}
