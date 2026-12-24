using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace DshScreenKit
{
    // One consumer keeps writes, pin closes and subsequent hotkeys ordered.
    // Count pixels as well as tasks to bound retained frozen images on slow disks.
    internal sealed class ImageFileQueue
    {
        private readonly Queue<Action> _jobs = new Queue<Action>();
        private long _bytes;
        private bool _busy;
        private const long MaxBytes = 384L * 1024 * 1024;

        // A reserved pin must be released even at capacity. These jobs only
        // carry state for existing pins and never retain image buffers.
        public Task<T> UpdateState<T>(Func<T> update)
        {
            return Run(update, 0, update);
        }

        public Task<T> Run<T>(Func<T> action, long bytes = 0, Func<T> stateOnly = null)
        {
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_jobs)
            {
                if (_jobs.Count >= 96 || (bytes > 0 && _bytes > 0 && bytes + _bytes > MaxBytes))
                {
                    if (stateOnly == null)
                    {
                        completion.SetException(new InvalidOperationException("Image queue is full"));
                        return completion.Task;
                    }
                    action = stateOnly;
                    bytes = 0;
                }
                _bytes += bytes;
                _jobs.Enqueue(delegate
                {
                    try { completion.TrySetResult(action()); }
                    catch (Exception ex) { completion.TrySetException(ex); }
                    finally { lock (_jobs) _bytes -= bytes; }
                });
                if (!_busy)
                {
                    _busy = true;
                    ThreadPool.QueueUserWorkItem(Drain);
                }
            }
            return completion.Task;
        }

        public static void Observe<T>(System.Windows.Threading.Dispatcher dispatcher, Task<T> task,
            Action<T> completed, Action<Exception> failed)
        {
            task.ContinueWith(t => {
                Exception error = t.IsFaulted ? t.Exception.GetBaseException() : null;
                if (dispatcher.HasShutdownStarted || t.IsCanceled) return;
                dispatcher.BeginInvoke(new Action(delegate {
                    try
                    {
                        if (error != null) failed(error);
                        else completed(t.Result);
                    }
                    catch (Exception ex) { Log.Exception("image completion", ex); }
                }));
            }, TaskScheduler.Default);
        }

        private void Drain(object unused)
        {
            while (true)
            {
                Action job;
                lock (_jobs)
                {
                    if (_jobs.Count == 0)
                    {
                        _busy = false;
                        Monitor.PulseAll(_jobs);
                        return;
                    }
                    job = _jobs.Dequeue();
                }
                job();
            }
        }

        public bool Flush(int timeoutMs)
        {
            var clock = Stopwatch.StartNew();
            lock (_jobs)
            {
                while (_busy)
                {
                    int remaining = timeoutMs - (int)clock.ElapsedMilliseconds;
                    if (remaining <= 0) return false;
                    Monitor.Wait(_jobs, remaining);
                }
                return true;
            }
        }
    }
}
