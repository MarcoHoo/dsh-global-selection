using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DshScreenKit
{
    internal sealed class CapturePolicy
    {
        internal const int MaxRules = PolicyDefaults.MaxRules;
        internal const string DefaultMode = PolicyDefaults.Mode;
        // A colon cannot be part of a Windows executable name. Group keys
        // are only valid as rule targets, never as process or pause names.
        internal const string WpsGroup = PolicyDefaults.WpsGroup;
        private readonly CapturePolicyStore _store;
        private readonly ApplicationCircuitBreaker _breaker = new ApplicationCircuitBreaker();
        private readonly Dictionary<string, string> _rules = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private string _revision = Guid.NewGuid().ToString("N");
        private bool _storageError;
        public string Mode { get; private set; }
        public bool Protect { get { return _breaker.Enabled; } }

        internal CapturePolicy(string file)
        {
            _store = new CapturePolicyStore(file);
            Mode = DefaultMode;
            try { Mode = _store.Load(_rules, _breaker); }
            catch
            {
                // Don't probe apps or overwrite a damaged file until an explicit reset.
                _storageError = true;
                Log.Warn("selection rules unavailable; capture paused until reset");
            }
        }

        internal static string Normalize(string value)
        {
            string name = (value ?? "").Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4).Trim();
            if (name.Length == 0 || name.Length > PolicyDefaults.MaxProcessName || name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".", StringComparison.Ordinal) ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Any(char.IsControl)) return "";
            return name.ToLowerInvariant();
        }

        internal static string RuleKey(string value)
        {
            return value == WpsGroup ? WpsGroup : Normalize(value);
        }

        internal static bool Known(string name)
        {
            return AppRules.IsWpsProcess(name) || AppRules.IsChromiumLike(name) ||
                name == "chatgpt" || name == "notepad" || name == "winword" || name == "firefox" ||
                name == "wordpad";
        }

        internal static bool ValidMode(string mode) { return PolicyDefaults.ValidMode(mode); }
        internal static bool ValidRule(string rule) { return PolicyDefaults.ValidRule(rule); }

        // A pause takes precedence over an explicit automatic rule. Null means permitted.
        internal string BlockReason(string process, bool manual)
        {
            string name = Normalize(process);
            if (name.Length == 0) return "unidentified application";
            if (_storageError) return "rules unavailable";
            if (_breaker.IsPaused(name)) return "application auto-paused";
            // Explicit restrictions apply across both scopes. An individual
            // automatic rule cannot silently undo a group-wide exclusion.
            string rule, group = null;
            _rules.TryGetValue(name, out rule);
            if (AppRules.IsWpsProcess(name)) _rules.TryGetValue(WpsGroup, out group);
            if (rule == "off" || group == "off") return "application disabled";
            if (!manual && (rule == "manual" || group == "manual")) return "manual only";
            if (rule != null || group != null) return null;
            return !manual && Mode == "safe" && !Known(name) ? "unknown application, manual only" : null;
        }

        internal bool RecordFailure(string process, SelectionStatus outcome)
        {
            if (_storageError || !_breaker.Record(Normalize(process), outcome)) return false;
            _revision = Guid.NewGuid().ToString("N");
            // Keep the in-memory pause even if this disk is full.
            if (!_store.Save(Mode, _rules, _breaker)) _storageError = true;
            return true;
        }

        internal Dictionary<string, object> Snapshot()
        {
            var data = CapturePolicyStore.State(Mode, _rules, _breaker);
            data["revision"] = _revision;
            data["storageError"] = _storageError;
            // The UI renders the same process sets that are enforced here.
            // They are not persisted and cannot be modified by a settings POST.
            data["catalog"] = new[] {
                new { key = WpsGroup, label = "WPS Office", locked = false, members = AppRules.WpsMembers() }
            };
            return data;
        }

        internal string Update(Dictionary<string, object> request)
        {
            string action = Json.Str(request, "action");
            if (action == "read") return null;
            if (Json.Str(request, "revision") != _revision) return "changed";
            if (_storageError && action != "reset") return "storage";
            string raw = Json.Str(request, "app");
            string app = action == "resume" ? Normalize(raw) : RuleKey(raw);
            string value = Json.Str(request, "value");
            var before = new Dictionary<string, string>(_rules);
            var paused = _breaker.Snapshot();
            string mode = Mode;
            bool protect = Protect;
            if (action == "reset")
            {
                _rules.Clear();
                Mode = DefaultMode;
                _breaker.Restore(PolicyDefaults.Protect, new string[0]);
            }
            else if (action == "mode" && ValidMode(value)) Mode = value;
            else if (action == "protect" && (value == "true" || value == "false")) _breaker.Enabled = value == "true";
            else if (app.Length == 0) return "invalid";
            else if (action == "set" && ValidRule(value) && (_rules.Count < MaxRules || _rules.ContainsKey(app))) _rules[app] = value;
            else if (action == "remove") _rules.Remove(app);
            else if (action == "resume") _breaker.Resume(app);
            else return "invalid";
            if (!_store.Save(Mode, _rules, _breaker))
            {
                Mode = mode;
                _rules.Clear();
                foreach (var entry in before) _rules.Add(entry.Key, entry.Value);
                _breaker.Restore(protect, paused);
                return "storage";
            }
            _storageError = false;
            _revision = Guid.NewGuid().ToString("N");
            return null;
        }
    }
}
