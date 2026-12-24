using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace DshScreenKit
{
    // One writer and at most one pending snapshot. Newer complete snapshots
    // subsume earlier ones, including deletion. Never write on the UI thread.
    internal sealed class HistoryWriter
    {
        private readonly object _gate = new object();
        private readonly Action<HistoryEntry[]> _write;
        private HistoryEntry[] _pending;
        private bool _busy, _failed;

        public HistoryWriter(Action<HistoryEntry[]> write) { _write = write; }

        public void Submit(List<HistoryEntry> entries)
        {
            var snapshot = entries.ConvertAll(e => e.Clone()).ToArray();
            lock (_gate)
            {
                _pending = snapshot;
                if (_busy) return;
                _busy = true;
                ThreadPool.QueueUserWorkItem(Drain);
            }
        }

        private void Drain(object unused)
        {
            for (;;)
            {
                HistoryEntry[] entries;
                lock (_gate)
                {
                    if (_pending == null)
                    {
                        _busy = false;
                        Monitor.PulseAll(_gate);
                        return;
                    }
                    entries = _pending;
                    _pending = null;
                }

                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        _write(entries);
                        lock (_gate) _failed = false;
                        break;
                    }
                    catch (Exception ex)
                    {
                        if (ex is IOException && attempt < 2)
                        {
                            Thread.Sleep(40 * (attempt + 1));
                            continue;
                        }
                        lock (_gate) _failed = true;
                        Log.Warn("history write failed: " + ex.GetType().Name);
                        break;
                    }
                }
            }
        }

        public bool Flush(int timeoutMs)
        {
            var clock = Stopwatch.StartNew();
            lock (_gate)
            {
                while (_busy)
                {
                    int remaining = timeoutMs - (int)clock.ElapsedMilliseconds;
                    if (remaining <= 0) return false;
                    Monitor.Wait(_gate, remaining);
                }
                return !_failed;
            }
        }

        internal static void WriteFile(string path, HistoryEntry[] entries)
        {
            var items = new List<object>();
            foreach (var e in entries)
            {
                items.Add(new {
                    id = e.Id, title = e.Title, source = e.Source, translation = e.Translation,
                    targetChoice = e.TargetChoice, targetCode = e.TargetCode, targetLabel = e.TargetLabel,
                    route = e.Route, updatedAt = e.UpdatedAt
                });
            }
            string json = Json.Serialize(new { version = 1, entries = items });
            if (json == null) throw new InvalidDataException("history serialization failed");
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
    }
}
