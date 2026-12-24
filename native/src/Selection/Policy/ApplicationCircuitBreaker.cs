using System;
using System.Collections.Generic;
using System.Linq;

namespace DshScreenKit
{
    // Dispatcher-owned. Changing protection affects future failures only.
    // A paused executable stays paused until an explicit resume or reset.
    internal sealed class ApplicationCircuitBreaker
    {
        private readonly HashSet<string> _paused = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal bool Enabled = PolicyDefaults.Protect;

        internal bool IsPaused(string name) { return _paused.Contains(name); }
        internal void Resume(string name) { _paused.Remove(name); }

        internal bool Record(string name, SelectionStatus outcome)
        {
            if (!Enabled || name.Length == 0) return false;
            if (outcome != SelectionStatus.Timeout && outcome != SelectionStatus.WorkerCrashed) return false;
            return _paused.Add(name);
        }

        internal string[] Snapshot()
        {
            return _paused.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal void Restore(bool enabled, IEnumerable<string> paused)
        {
            Enabled = enabled;
            _paused.Clear();
            _paused.UnionWith(paused);
        }
    }
}
