// HotkeyManager.cs - message-only HwndSource receiving WM_HOTKEY for the global capture hotkey.
using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DshGlobalSelection
{
    internal sealed class HotkeyManager : IDisposable
    {
        private const int HotkeyId = 0x4453; // 'DS'
        private readonly HwndSource _source;
        private readonly IntPtr _hwnd;
        private bool _registered;
        private string _currentSpec = "";
        private string _lastError = "";
        private bool _disposed;

        public event Action Pressed;

        public bool IsRegistered { get { return _registered; } }
        public string CurrentSpec { get { return _currentSpec; } }
        public string LastError { get { return _lastError; } }

        public HotkeyManager()
        {
            HwndSourceParameters p = new HwndSourceParameters("DSHGlobalSelectionHotkey");
            p.Width = 0;
            p.Height = 0;
            p.WindowStyle = 0;
            p.ParentWindow = new IntPtr(-3); // HWND_MESSAGE
            p.UsesPerPixelOpacity = false;
            _source = new HwndSource(p);
            _hwnd = _source.Handle;
            _source.AddHook(WndProc);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            try
            {
                if (msg == Native.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
                {
                    handled = true;
                    Action a = Pressed;
                    if (a != null) a();
                }
            }
            catch (Exception ex) { Log.Exception("hotkey handler", ex); }
            return IntPtr.Zero;
        }

        /// <summary>Register (or disable, for an empty spec) a hotkey chord like "Alt+Shift+T".</summary>
        public bool Apply(string spec)
        {
            if (_disposed) return false;
            Unregister();
            _currentSpec = spec ?? "";
            _lastError = "";
            if (_currentSpec.Trim().Length == 0)
            {
                Log.Info("hotkey disabled by config");
                return true;
            }
            uint mods, vk;
            string error;
            if (!TryParse(_currentSpec, out mods, out vk, out error))
            {
                _lastError = error;
                Log.Warn("hotkey '" + _currentSpec + "' ignored: " + error);
                return false;
            }
            try
            {
                bool ok = Native.RegisterHotKey(_hwnd, HotkeyId, mods | Native.MOD_NOREPEAT, vk);
                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    _lastError = "RegisterHotKey failed (win32=" + err + ")";
                    Log.Warn("hotkey '" + _currentSpec + "' could not be registered: win32=" + err);
                    return false;
                }
                _registered = true;
                Log.Info("hotkey registered: " + _currentSpec);
                return true;
            }
            catch (Exception ex)
            {
                _lastError = ex.GetType().Name;
                Log.Exception("hotkey register", ex);
                return false;
            }
        }

        private void Unregister()
        {
            if (_registered)
            {
                try { Native.UnregisterHotKey(_hwnd, HotkeyId); } catch { }
                _registered = false;
            }
        }

        public static bool TryParse(string spec, out uint mods, out uint vk, out string error)
        {
            mods = 0;
            vk = 0;
            error = "";
            if (string.IsNullOrEmpty(spec) || spec.Trim().Length == 0) { error = "empty"; return false; }
            string[] parts = spec.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            bool hasKey = false;
            for (int i = 0; i < parts.Length; i++)
            {
                string raw = parts[i].Trim();
                if (raw.Length == 0) continue;
                string low = raw.ToLowerInvariant();
                if (low == "ctrl" || low == "control") { mods |= Native.MOD_CONTROL; continue; }
                if (low == "alt" || low == "option") { mods |= Native.MOD_ALT; continue; }
                if (low == "shift") { mods |= Native.MOD_SHIFT; continue; }
                if (low == "win" || low == "windows" || low == "super" || low == "meta" || low == "cmd") { mods |= Native.MOD_WIN; continue; }
                if (hasKey) { error = "more than one non-modifier key"; return false; }
                uint k;
                if (!TryKey(raw, out k)) { error = "unknown key '" + raw + "'"; return false; }
                vk = k;
                hasKey = true;
            }
            if (!hasKey || vk == 0) { error = "no key"; return false; }
            bool isFunctionKey = vk >= 0x70 && vk <= 0x87;
            if (mods == 0 && !isFunctionKey) { error = "needs a modifier (Ctrl/Alt/Shift/Win) or an F-key"; return false; }
            return true;
        }

        private static bool TryKey(string raw, out uint vk)
        {
            vk = 0;
            string low = raw.ToLowerInvariant();
            switch (low)
            {
                case "space": vk = 0x20; return true;
                case "enter": case "return": vk = 0x0D; return true;
                case "tab": vk = 0x09; return true;
                case "esc": case "escape": vk = 0x1B; return true;
                case "backspace": vk = 0x08; return true;
                case "delete": case "del": vk = 0x2E; return true;
                case "insert": case "ins": vk = 0x2D; return true;
                case "home": vk = 0x24; return true;
                case "end": vk = 0x23; return true;
                case "pageup": case "pgup": vk = 0x21; return true;
                case "pagedown": case "pgdn": vk = 0x22; return true;
                case "up": vk = 0x26; return true;
                case "down": vk = 0x28; return true;
                case "left": vk = 0x25; return true;
                case "right": vk = 0x27; return true;
                case "printscreen": case "prtsc": vk = 0x2C; return true;
                case "pause": vk = 0x13; return true;
                case "capslock": vk = 0x14; return true;
                case "minus": case "-": vk = 0xBD; return true;
                case "equals": case "plus": case "=": vk = 0xBB; return true;
                case "comma": case ",": vk = 0xBC; return true;
                case "period": case ".": vk = 0xBE; return true;
                case "slash": case "/": vk = 0xBF; return true;
                case "backtick": case "`": vk = 0xC0; return true;
                case "semicolon": case ";": vk = 0xBA; return true;
                case "quote": case "'": vk = 0xDE; return true;
                case "bracketleft": case "[": vk = 0xDB; return true;
                case "bracketright": case "]": vk = 0xDD; return true;
                case "backslash": case "\\": vk = 0xDC; return true;
            }
            if (low.Length >= 2 && low[0] == 'f')
            {
                int n;
                if (int.TryParse(low.Substring(1), out n) && n >= 1 && n <= 24) { vk = (uint)(0x70 + n - 1); return true; }
            }
            if (raw.Length == 1)
            {
                char c = char.ToUpperInvariant(raw[0]);
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) { vk = (uint)c; return true; }
            }
            return false;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Unregister();
            try { _source.RemoveHook(WndProc); } catch { }
            try { _source.Dispose(); } catch { }
        }
    }
}
