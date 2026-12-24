using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace DshScreenKit
{
    internal interface IClipboardFallback
    {
        bool BlocksReadOnly { get; }
        Task<SelectionResult> ReadAsync(SelectionRequest request, Func<bool> current);
    }

    internal sealed class ClipboardFallback : IClipboardFallback
    {
        private sealed class Operation
        {
            internal readonly Stopwatch Clock = Stopwatch.StartNew();
            internal volatile bool TimedOut;
        }

        private Operation _active;
        private readonly IClipboardAccess _access;
        private readonly int _timeoutMs;

        internal ClipboardFallback(IClipboardAccess access = null, int timeoutMs = 3000)
        {
            _access = access ?? new SystemClipboardAccess();
            _timeoutMs = timeoutMs;
        }

        // A stuck STA cannot strand further STA threads. Ordinary read-only
        // requests may proceed once the original transaction has timed out.
        public bool BlocksReadOnly
        {
            get { var op = Volatile.Read(ref _active); return op != null && !op.TimedOut; }
        }

        public async Task<SelectionResult> ReadAsync(SelectionRequest request, Func<bool> current)
        {
            if (!AppRules.CanUseClipboardFallback(request.Trigger, request.ProcessName, request.WindowClass))
                return SelectionResult.Miss(SelectionStatus.Blocked);
            var op = new Operation();
            if (Interlocked.CompareExchange(ref _active, op, null) != null)
                return SelectionResult.Miss(SelectionStatus.Busy);
            var source = new TaskCompletionSource<SelectionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                var thread = new Thread(delegate()
                {
                    var result = SelectionResult.Miss(SelectionStatus.ProviderError);
                    try
                    {
                        result = new ClipboardTransaction(_access).Run(request.Pid, () =>
                            !op.TimedOut && op.Clock.ElapsedMilliseconds < _timeoutMs && current());
                    }
                    catch (Exception ex)
                    {
                        // Provider exception messages can contain clipboard data.
                        Log.Warn("clipboard fallback failed hr=" + ex.HResult.ToString("X8"));
                    }
                    finally
                    {
                        if (op.Clock.ElapsedMilliseconds >= _timeoutMs) result = SelectionResult.Miss(SelectionStatus.Timeout);
                        Interlocked.CompareExchange(ref _active, null, op);
                        source.TrySetResult(result);
                    }
                });
                thread.IsBackground = true;
                thread.Name = "clipboard-fallback";
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
            }
            catch
            {
                Interlocked.CompareExchange(ref _active, null, op);
                throw;
            }

            if (await Task.WhenAny(source.Task, Task.Delay(_timeoutMs)).ConfigureAwait(false) == source.Task)
                return source.Task.Result;
            op.TimedOut = true;
            return SelectionResult.Miss(SelectionStatus.Timeout);
        }
    }
}
