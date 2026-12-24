// Device-local application rules. Only the helper's UI dispatcher mutates them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DshScreenKit
{
    internal sealed class CapturePolicy
    {
        private const int MaxRules = 256;
        private const string DefaultMode = "compatible";
        // A colon cannot be part of a Windows executable name. Group keys
        // are only valid as rule targets, never as process or pause names.
        internal const string WpsGroup = ":wps";
        private readonly string _file;
        private readonly Dictionary<string, string> _rules = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _paused = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string _revision = Guid.NewGuid().ToString("N");
        private bool _storageError;
        public string Mode { get; private set; }
        public bool Protect { get; private set; }

        internal CapturePolicy(string file)
        {
            _file = file;
            Mode = DefaultMode;
            Protect = true;
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
            try
            {
                if (new FileInfo(file).Length > 1024 * 1024) throw new InvalidDataException();
                var data = Json.ParseObject(File.ReadAllText(file));
                if (data == null || Json.Int(data, "version") != 1) throw new InvalidDataException();
                var rules = Json.Obj(data, "rules");
                var paused = data["paused"] as object[];
                string mode = Json.Str(data, "mode");
                if (rules == null || paused == null || !ValidMode(mode) || rules.Count > MaxRules)
                    throw new InvalidDataException();
                foreach (var pair in rules)
                {
                    string name = RuleKey(pair.Key);
                    if (name.Length == 0 || !ValidRule(pair.Value as string)) throw new InvalidDataException();
                    _rules[name] = (string)pair.Value;
                }
                foreach (object item in paused)
                {
                    string name = Normalize(item as string);
                    if (name.Length == 0) throw new InvalidDataException();
                    _paused.Add(name);
                }
                Mode = mode;
                Protect = Json.Bool(data, "protect") ?? true;
            }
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
            if (name.Length == 0 || name.Length > 240 || name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".", StringComparison.Ordinal) ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Any(char.IsControl)) return "";
            return name.ToLowerInvariant();
        }

        private static string RuleKey(string value)
        {
            return value == WpsGroup ? WpsGroup : Normalize(value);
        }

        internal static bool Known(string name)
        {
            return AppRules.IsWpsProcess(name) || AppRules.IsChromiumLike(name) ||
                name == "chatgpt" || name == "notepad" || name == "winword" || name == "firefox" ||
                name == "wordpad";
        }

        private static bool ValidMode(string mode) { return mode == "safe" || mode == "balanced" || mode == "compatible"; }
        private static bool ValidRule(string rule) { return rule == "auto" || rule == "manual" || rule == "off"; }

        // A pause takes precedence over an explicit automatic rule. Null means permitted.
        internal string BlockReason(string process, bool manual)
        {
            string name = Normalize(process);
            if (name.Length == 0) return "unidentified application";
            if (_storageError) return "rules unavailable";
            if (_paused.Contains(name)) return "application auto-paused";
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

        internal bool Pause(string process)
        {
            string name = Normalize(process);
            if (!Protect || _storageError || name.Length == 0 || !_paused.Add(name)) return false;
            _revision = Guid.NewGuid().ToString("N");
            // Keep the in-memory pause even if this disk is full.
            if (!Save()) _storageError = true;
            return true;
        }

        private Dictionary<string, object> State()
        {
            return new Dictionary<string, object> {
                { "version", 1 }, { "mode", Mode }, { "protect", Protect },
                { "rules", new Dictionary<string,string>(_rules) },
                { "paused", _paused.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToArray() }
            };
        }

        internal Dictionary<string, object> Snapshot()
        {
            var data = State();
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
            var paused = _paused.ToArray();
            string mode = Mode;
            bool protect = Protect;
            if (action == "reset")
            {
                _rules.Clear();
                _paused.Clear();
                Mode = DefaultMode;
                Protect = true;
            }
            else if (action == "mode" && ValidMode(value)) Mode = value;
            else if (action == "protect" && (value == "true" || value == "false")) Protect = value == "true";
            else if (app.Length == 0) return "invalid";
            else if (action == "set" && ValidRule(value) && (_rules.Count < MaxRules || _rules.ContainsKey(app))) _rules[app] = value;
            else if (action == "remove") _rules.Remove(app);
            else if (action == "resume") _paused.Remove(app);
            else return "invalid";
            if (!Save())
            {
                Mode = mode;
                Protect = protect;
                _rules.Clear();
                foreach (var entry in before) _rules.Add(entry.Key, entry.Value);
                _paused.Clear();
                _paused.UnionWith(paused);
                return "storage";
            }
            _storageError = false;
            _revision = Guid.NewGuid().ToString("N");
            return null;
        }

        private bool Save()
        {
            if (string.IsNullOrEmpty(_file)) return true;
            string temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file));
                string json = Json.Serialize(State());
                if (string.IsNullOrEmpty(json) || Encoding.UTF8.GetByteCount(json) > 1024 * 1024) return false;
                File.WriteAllText(temp, json, new UTF8Encoding(false));
                if (File.Exists(_file)) File.Replace(temp, _file, null);
                else File.Move(temp, _file);
                return true;
            }
            catch { Log.Warn("could not save selection rules"); return false; }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
        }
    }
}
