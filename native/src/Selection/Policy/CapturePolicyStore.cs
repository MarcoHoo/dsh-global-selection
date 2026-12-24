using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DshScreenKit
{
    // File format v1 is shared with v1.3.6. Parse into temporary collections:
    // a broken last entry must not leave half a policy active.
    internal sealed class CapturePolicyStore
    {
        private readonly string _file;
        internal CapturePolicyStore(string file) { _file = file; }

        internal string Load(Dictionary<string, string> rules, ApplicationCircuitBreaker breaker)
        {
            if (string.IsNullOrEmpty(_file) || !File.Exists(_file)) return CapturePolicy.DefaultMode;
            if (new FileInfo(_file).Length > 1024 * 1024) throw new InvalidDataException();
            var data = Json.ParseObject(File.ReadAllText(_file));
            if (data == null || Json.Int(data, "version") != 1) throw new InvalidDataException();
            var raw = Json.Obj(data, "rules");
            var paused = data["paused"] as object[];
            string mode = Json.Str(data, "mode");
            if (raw == null || paused == null || !CapturePolicy.ValidMode(mode) || raw.Count > CapturePolicy.MaxRules)
                throw new InvalidDataException();
            var valid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in raw)
            {
                string name = CapturePolicy.RuleKey(pair.Key);
                if (name.Length == 0 || !CapturePolicy.ValidRule(pair.Value as string)) throw new InvalidDataException();
                valid[name] = (string)pair.Value;
            }
            var names = new List<string>();
            foreach (object item in paused)
            {
                string name = CapturePolicy.Normalize(item as string);
                if (name.Length == 0) throw new InvalidDataException();
                names.Add(name);
            }
            foreach (var pair in valid) rules.Add(pair.Key, pair.Value);
            breaker.Restore(Json.Bool(data, "protect") ?? PolicyDefaults.Protect, names);
            return mode;
        }

        internal static Dictionary<string, object> State(string mode, Dictionary<string, string> rules,
            ApplicationCircuitBreaker breaker)
        {
            return new Dictionary<string, object> {
                { "version", 1 }, { "mode", mode }, { "protect", breaker.Enabled },
                { "rules", new Dictionary<string, string>(rules) }, { "paused", breaker.Snapshot() }
            };
        }

        internal bool Save(string mode, Dictionary<string, string> rules, ApplicationCircuitBreaker breaker)
        {
            if (string.IsNullOrEmpty(_file)) return true;
            string temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file));
                string json = Json.Serialize(State(mode, rules, breaker));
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
