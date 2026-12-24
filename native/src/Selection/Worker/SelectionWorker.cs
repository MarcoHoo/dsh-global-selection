using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace DshScreenKit
{
    internal interface ISelectionReader : IDisposable
    {
        int WorkerId { get; }
        bool Busy { get; }
        void Cancel();
        Task<SelectionResult> Query(SelectionRequest request, int timeoutMs);
    }

    // One supervised child. Keep the slot until the old pipe actually unwinds.
    internal sealed class SelectionWorker : ISelectionReader
    {
        private readonly object _sync = new object();
        private readonly string _argument;
        private Process _child;
        private int _generation, _busy;
        private bool _disposed;

        internal SelectionWorker(string argument = SelectionWorkerHost.Argument) { _argument = argument; }
        public int WorkerId { get { lock (_sync) return _child == null ? 0 : _child.Id; } }
        public bool Busy { get { return Volatile.Read(ref _busy) != 0; } }

        private Process Connect(int generation)
        {
            lock (_sync)
            {
                if (_disposed || generation != _generation) return null;
                if (_child != null && !_child.HasExited) return _child;
            }
            int parent;
            using (var self = Process.GetCurrentProcess()) parent = self.Id;
            var info = new ProcessStartInfo(typeof(SelectionWorker).Assembly.Location, _argument + " " + parent)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            Process process = Process.Start(info);
            lock (_sync)
            {
                if (!_disposed && generation == _generation)
                {
                    if (_child != null) _child.Dispose();
                    _child = process;
                    return process;
                }
            }
            Terminate(process);
            return null;
        }

        private static void Terminate(Process process)
        {
            if (process == null) return;
            try
            {
                if (!process.HasExited) process.Kill();
                process.WaitForExit(1000);
            }
            catch { }
            finally { process.Dispose(); }
        }

        public void Cancel()
        {
            Process old;
            lock (_sync) { _generation++; old = _child; _child = null; }
            if (old != null) Task.Run(() => Terminate(old));
        }

        public void Dispose()
        {
            lock (_sync) _disposed = true;
            Cancel();
        }

        private SelectionResult Exchange(int generation, SelectionRequest request)
        {
            try
            {
                var child = Connect(generation);
                if (child == null) return SelectionResult.Miss(SelectionStatus.Cancelled);
                SelectionWorkerProtocol.WriteRequest(child.StandardInput.BaseStream, request);
                return SelectionWorkerProtocol.ReadResult(child.StandardOutput.BaseStream);
            }
            catch { return SelectionResult.Miss(SelectionStatus.WorkerCrashed); }
        }

        public async Task<SelectionResult> Query(SelectionRequest request, int timeoutMs)
        {
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return SelectionResult.Miss(SelectionStatus.Busy);
            Task<SelectionResult> read = null;
            try
            {
                int generation;
                lock (_sync)
                {
                    if (_disposed) return SelectionResult.Miss(SelectionStatus.Cancelled);
                    generation = _generation;
                }
                var sw = Stopwatch.StartNew();
                read = Task.Run(() => Exchange(generation, request));
                var completed = await Task.WhenAny(read, Task.Delay(timeoutMs)).ConfigureAwait(false);
                lock (_sync) if (_disposed || generation != _generation) return SelectionResult.Miss(SelectionStatus.Cancelled);
                var result = completed == read ? read.Result : SelectionResult.Miss(SelectionStatus.Timeout, "worker-timeout");
                if (result.Status == SelectionStatus.Timeout || result.Status == SelectionStatus.WorkerCrashed)
                {
                    Cancel();
                }
                result.ElapsedMs = sw.ElapsedMilliseconds;
                return result;
            }
            finally
            {
                // Even a stalled launch can hold at most one pending I/O task.
                if (read == null || read.IsCompleted) Interlocked.Exchange(ref _busy, 0);
                else ReleaseAfter(read);
            }
        }

        private async void ReleaseAfter(Task<SelectionResult> read)
        {
            try { await read.ConfigureAwait(false); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }
    }
}
