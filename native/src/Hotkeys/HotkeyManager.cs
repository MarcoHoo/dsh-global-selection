// One message-only window owns all Windows registrations. A binding can keep its
// previous chord while the requested replacement is unavailable.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DshScreenKit
{
    internal sealed class HotkeyBinding
    {
        public readonly string Field;
        public readonly Func<HelperConfig, string> Read;
        public readonly Action Pressed;
        public string Configured = "";
        public string CurrentSpec = "";
        public string Status = "";
        public string ConflictWith = "";
        public int ErrorCode;
        public uint Active;
        public uint Desired;
        public bool IsRegistered { get { return Active != 0; } }
        public bool HasIssue { get { return Status == "duplicate" || Status == "invalid" || Status == "occupied" || Status == "failed"; } }
        public string LastError { get { return HasIssue ? Status + (ErrorCode == 0 ? "" : " (win32=" + ErrorCode + ")") : ""; } }

        public HotkeyBinding(string field, Func<HelperConfig, string> read, Action pressed)
        {
            Field = field;
            Read = read;
            Pressed = pressed;
        }

        public Dictionary<string, object> Snapshot()
        {
            return new Dictionary<string, object> {
                { "field", Field }, { "configured", Configured }, { "active", CurrentSpec },
                { "status", Status }, { "errorCode", ErrorCode }, { "conflictWith", ConflictWith }
            };
        }
    }

    internal sealed class HotkeyManager : IDisposable
    {
        private const int AlreadyRegistered = 1409;
        private readonly HwndSource _source;
        private readonly Dictionary<uint, int> _registrations = new Dictionary<uint, int>();
        private int _nextId;
        private bool _disposed;
        public readonly HotkeyBinding[] Entries;
        public Func<string, bool> Capture;
        public string FallbackPath;

        public HotkeyManager(params HotkeyBinding[] entries)
        {
            Entries = entries;
            var p = new HwndSourceParameters(PluginIdentity.Id + "-hotkeys") {
                Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) // HWND_MESSAGE
            };
            _source = new HwndSource(p);
            _source.AddHook(WndProc);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_disposed || msg != Native.WM_HOTKEY) return IntPtr.Zero;
            try
            {
                // An old WM_HOTKEY may still be queued after a binding change.
                uint chord = unchecked((uint)lParam.ToInt64()) & ~Native.MOD_NOREPEAT;
                int id;
                if (_registrations.TryGetValue(chord, out id) && id == wParam.ToInt32())
                {
                    handled = true;
                    var key = Entries.FirstOrDefault(k => k.Active == chord);
                    if (key != null && (Capture == null || !Capture(key.CurrentSpec))) key.Pressed();
                }
            }
            catch (Exception ex) { Log.Exception("hotkey handler", ex); }
            return IntPtr.Zero;
        }

        private bool Register(uint chord, out int error)
        {
            error = 0;
            if (_registrations.ContainsKey(chord)) return true;
            do { _nextId = _nextId % 0xbfff + 1; } while (_registrations.ContainsValue(_nextId));
            try
            {
                if (Native.RegisterHotKey(_source.Handle, _nextId, (chord & 0xffff) | Native.MOD_NOREPEAT, chord >> 16))
                {
                    _registrations.Add(chord, _nextId);
                    return true;
                }
                error = Marshal.GetLastWin32Error();
            }
            catch (Exception ex) { Log.Exception("hotkey register", ex); }
            return false;
        }

        private void Release(uint chord)
        {
            if (!Native.UnregisterHotKey(_source.Handle, _registrations[chord]))
            {
                int error = Marshal.GetLastWin32Error();
                Log.Warn("UnregisterHotKey failed win32=" + error);
                // 1419 means Windows already removed it. Keep other failed
                // releases tracked for another attempt or window destruction.
                if (error != 1419) return;
            }
            _registrations.Remove(chord);
        }

        private static string Inactive(HotkeyBinding key, HelperConfig cfg, bool paused, string spec)
        {
            if (!cfg.HotkeyEnabled(key.Field)) return "disabled";
            if (spec.Length == 0) return "unset";
            return key.Field == "hotkey" && paused ? "paused" : "";
        }

        // Reconcile the complete set on the UI thread. Existing chords can change
        // owners without briefly unregistering them, including swaps during reset.
        public bool Apply(HelperConfig cfg, bool paused, string retry = null)
        {
            if (_disposed) return false;
            bool changed = false;
            foreach (var key in Entries)
            {
                string spec = (key.Read(cfg) ?? "").Trim();
                string inactive = Inactive(key, cfg, paused, spec);
                bool same = key.Configured == spec && key.Status.Length > 0 &&
                    (inactive.Length > 0 ? key.Status == inactive : key.HasIssue || key.Status == "registered");
                if (same && !(key.HasIssue && (retry == "*" || retry == key.Field))) continue;
                changed = true;
                key.Configured = spec;
                key.Status = inactive;
                key.ErrorCode = 0;
                key.ConflictWith = "";
                key.Desired = 0;
                if (inactive.Length > 0) continue;
                uint mods, vk;
                string error;
                if (!TryParse(spec, out mods, out vk, out error))
                {
                    key.Status = "invalid";
                    Log.Warn("invalid hotkey: " + key.Field + " " + error);
                    continue;
                }
                key.Desired = (vk << 16) | mods;
            }
            if (!changed) return false;

            // Keep an existing owner on duplicates. For a fresh config, the
            // caller's ordering defines priority. Re-evaluate internal conflicts
            // when the other action is cleared, disabled or changed.
            var owners = new Dictionary<uint, HotkeyBinding>();
            foreach (var key in Entries.Where(k => k.Desired != 0).OrderByDescending(k => k.Active == k.Desired))
            {
                HotkeyBinding other;
                if (owners.TryGetValue(key.Desired, out other))
                {
                    Duplicate(key, other);
                    continue;
                }
                owners.Add(key.Desired, key);
                if (key.Status == "occupied" || key.Status == "failed") continue;
                key.ConflictWith = "";
                if (Register(key.Desired, out key.ErrorCode)) key.Status = "registered";
                else
                {
                    key.Status = key.ErrorCode == AlreadyRegistered ? "occupied" : "failed";
                    Log.Warn("hotkey unavailable: " + key.Field + " " + key.Configured + " " + key.LastError);
                }
            }

            // A failed replacement reserves its previous binding. Propagate
            // through chains (A wants B's old key, B wants C's, C failed).
            bool blocked;
            do
            {
                blocked = false;
                foreach (var key in Entries)
                {
                    HotkeyBinding claimant;
                    if (!key.HasIssue || !key.IsRegistered || !owners.TryGetValue(key.Active, out claimant)
                        || claimant == key || claimant.Status != "registered") continue;
                    Duplicate(claimant, key);
                    blocked = true;
                }
            } while (blocked);

            foreach (var key in Entries)
            {
                if (key.HasIssue) continue;
                if (key.Active != key.Desired && key.Desired != 0)
                    Log.Info("hotkey registered: " + key.Field + " " + key.Configured);
                key.Active = key.Desired;
                key.CurrentSpec = key.Active == 0 ? "" : key.Configured;
            }
            foreach (uint chord in _registrations.Keys.ToArray())
                if (!Entries.Any(k => k.Active == chord)) Release(chord);
            if (!string.IsNullOrEmpty(FallbackPath)) ReconcileFallbacks();
            return true;
        }

        // DSH saves the requested value before Windows replies. Keep only
        // unresolved replacements so a helper restart can recover an old
        // chord if the exact same request still fails and that chord is free.
        private void ReconcileFallbacks()
        {
            try
            {
                var file = new FileInfo(FallbackPath);
                string previous = file.Exists && file.Length < 8192 ? File.ReadAllText(FallbackPath) : null;
                var saved = previous == null ? null : Json.ParseObject(previous);
                var next = new Dictionary<string, object>();
                foreach (var key in Entries)
                {
                    var entry = Json.Obj(saved, key.Field);
                    if (key.Status == "paused" && Json.Str(entry, "configured") == key.Configured)
                        next[key.Field] = entry;
                    if (!key.HasIssue) continue;
                    if (!key.IsRegistered && Json.Str(entry, "configured") == key.Configured)
                    {
                        string spec = Json.Str(entry, "active");
                        uint mods, vk;
                        string reason;
                        if (TryParse(spec, out mods, out vk, out reason))
                        {
                            uint chord = (vk << 16) | mods;
                            int error;
                            if (!Entries.Any(k => k.Desired == chord || k.Active == chord) && Register(chord, out error))
                            {
                                key.Active = chord;
                                key.CurrentSpec = spec;
                            }
                        }
                    }
                    if (key.IsRegistered)
                        next[key.Field] = new Dictionary<string, object> {
                            { "configured", key.Configured }, { "active", key.CurrentSpec }
                        };
                }
                if (next.Count == 0)
                {
                    if (file.Exists) File.Delete(FallbackPath);
                    return;
                }
                string data = Json.Serialize(next);
                if (data == previous || data == null) return;
                string temp = FallbackPath + ".tmp";
                File.WriteAllText(temp, data);
                if (file.Exists) File.Replace(temp, FallbackPath, null);
                else File.Move(temp, FallbackPath);
            }
            catch (Exception ex) { Log.Exception("hotkey fallback", ex); }
        }

        private static void Duplicate(HotkeyBinding key, HotkeyBinding other)
        {
            key.Status = "duplicate";
            key.ErrorCode = 0;
            key.ConflictWith = other.Field;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                foreach (uint chord in _registrations.Keys.ToArray()) Release(chord);
            }
            finally
            {
                _source.RemoveHook(WndProc);
                _source.Dispose();
            }
        }

        public static bool TryParse(string spec, out uint mods, out uint vk, out string error)
        {
            mods = 0;
            vk = 0;
            error = "";
            if (string.IsNullOrEmpty(spec) || spec.Trim().Length == 0) { error = "empty"; return false; }
            string[] parts = spec.Split('+');
            bool hasKey = false;
            for (int i = 0; i < parts.Length; i++)
            {
                string raw = parts[i].Trim();
                if (raw.Length == 0) { error = "empty key"; return false; }
                string low = raw.ToLowerInvariant();
                uint modifier = HotkeyNames.Modifier(low);
                if (modifier != 0) { mods |= modifier; continue; }
                if (hasKey) { error = "more than one non-modifier key"; return false; }
                uint k;
                if (!TryKey(raw, out k)) { error = "unknown key '" + raw + "'"; return false; }
                vk = k;
                hasKey = true;
            }
            if (!hasKey || vk == 0) { error = "no key"; return false; }
            bool isFunctionKey = vk >= 0x70 && vk < 0x70 + HotkeyNames.FunctionKeys;
            if (mods == 0 && !isFunctionKey) { error = "needs a modifier (Ctrl/Alt/Shift/Win) or an F-key"; return false; }
            return true;
        }

        private static bool TryKey(string raw, out uint vk)
        {
            vk = 0;
            string low = raw.ToLowerInvariant();
            vk = HotkeyNames.VirtualKey(low);
            if (vk != 0) return true;
            if (low.Length >= 2 && low[0] == 'f')
            {
                int n;
                if (int.TryParse(low.Substring(1), out n) && n >= 1 && n <= HotkeyNames.FunctionKeys && low == "f" + n) { vk = (uint)(0x70 + n - 1); return true; }
            }
            if (raw.Length == 1)
            {
                char c = char.ToUpperInvariant(raw[0]);
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) { vk = (uint)c; return true; }
            }
            return false;
        }
    }
}
