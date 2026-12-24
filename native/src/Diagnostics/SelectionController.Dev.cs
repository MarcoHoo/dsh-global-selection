using System;
using System.Collections.Generic;

namespace DshScreenKit
{
    // Synthetic inputs and non-content diagnostics for --dev and test builds.
    internal sealed partial class SelectionController
    {
        internal int BeginCapture(Native.POINT anchor, CaptureTrigger trigger, string process)
        {
            return _coordinator.BeginCapture(anchor, trigger, process);
        }

        internal void CompleteCapture(int generation, string text, string process)
        {
            _coordinator.CompleteCapture(generation, text, process);
        }

        public void DevSimulateSelection(string text, int x, int y, bool hotkey)
        {
            if (Card != null) Card.CloseByUser();
            _coordinator.LastSkip = "";
            if (!Enabled())
            {
                _windows.HideToolbar();
                return;
            }
            int gen = BeginCapture(new Native.POINT(x, y), hotkey ? CaptureTrigger.Hotkey : CaptureTrigger.Dev, "dev");
            CompleteCapture(gen, text, "dev");
        }

        public string DevMouse(string kind, int x, int y)
        {
            int message;
            switch (kind)
            {
                case "down": message = Native.WM_LBUTTONDOWN; break;
                case "move": message = Native.WM_MOUSEMOVE; break;
                case "up": message = Native.WM_LBUTTONUP; break;
                case "rdown": message = Native.WM_RBUTTONDOWN; break;
                case "wheel": message = Native.WM_MOUSEWHEEL; break;
                default: return "unknown";
            }
            DevMouse(message, new Native.POINT(x, y), unchecked((uint)Environment.TickCount));
            return "ok";
        }

        internal void DevMouse(int message, Native.POINT point, uint time)
        {
            _input.Receive(message, point, time);
        }

        public string DevClick(string target)
        {
            string t = target ?? "";
            if (t == "toolbar-translate")
            {
                if (!Toolbar.IsShown) return "toolbar-hidden";
                ((DshButton)Toolbar.View.TranslateButton).PerformClick();
                return "ok";
            }
            if (t == "toolbar-copy")
            {
                if (!Toolbar.IsShown) return "toolbar-hidden";
                ((DshButton)Toolbar.View.CopyButton).PerformClick();
                return "ok";
            }
            if (t == "toolbar-history")
            {
                if (!Toolbar.IsShown) return "toolbar-hidden";
                ((DshButton)Toolbar.View.HistoryButton).PerformClick();
                return "ok";
            }
            if (t == "outside-click")
            {
                _windows.HideToolbar();
                if (Card != null) Card.CloseByUser();
                return "ok";
            }
            if (t == "card-copy" || t == "card-stop" || t == "card-retry" || t == "card-close" || t == "card-action")
            {
                if (Card == null) return "card-not-open";
                return Card.DevClick(t.StartsWith("card-") ? t.Substring(5) : t);
            }
            return "unknown-target";
        }

        public Dictionary<string, object> DevState()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["toolbarVisible"] = Toolbar.IsShown;
            d["toolbarTranslateEnabled"] = Toolbar.View.TranslateButton.IsEnabled;
            d["toolbarCopyEnabled"] = Toolbar.View.CopyButton.IsEnabled;
            d["toolbarHistoryEnabled"] = Toolbar.View.HistoryButton.IsEnabled;
            d["toolbarFeedback"] = Toolbar.View.Feedback.ToString();
            d["toolbarAnchor"] = new int[] { _windows.Anchor.X, _windows.Anchor.Y };
            try
            {
                Native.RECT tr = Toolbar.PillRectPhysical();
                d["toolbarRect"] = new int[] { tr.Left, tr.Top, tr.Width, tr.Height };
                d["toolbarDpi"] = Native.DpiForWindowSafe(Toolbar.Hwnd);
            }
            catch { }
            d["paused"] = _paused;
            d["mouseDown"] = _input.Gesture.Down;
            d["mouseOwn"] = _input.Gesture.Own;
            d["mouseDrag"] = _input.Gesture.Dragging;
            d["clickCount"] = _input.Gesture.ClickCount;
            d["lastCaptureSkip"] = _coordinator.LastSkip;
            try { if (TrayMenuOpenProvider != null) d["trayMenuOpen"] = TrayMenuOpenProvider(); } catch { }
            d["enabled"] = _cfg.Enabled;
            d["autoCapture"] = _cfg.AutoCapture;
            d["toolbarTimeoutSeconds"] = _cfg.ToolbarTimeoutSeconds;
            d["appearance"] = CurrentPalette != null ? CurrentPalette.Name : "";
            d["hotkey"] = _cfg.Hotkey;
            d["hotkeyRegistered"] = IsHotkeyRegistered;
            d["hotkeyError"] = HotkeyError;
            try { d["toolbarExStyle"] = Toolbar.ExStyle; } catch { }
            try { d["foregroundHwnd"] = Native.HwndValue(Native.GetForegroundWindow()); } catch { }
            try
            {
                Native.RECT wa, ma;
                uint wdpi;
                if (Native.TryGetWorkArea(_windows.Anchor, out wa, out ma, out wdpi))
                {
                    d["workArea"] = new int[] { wa.Left, wa.Top, wa.Right, wa.Bottom };
                    d["monitorRect"] = new int[] { ma.Left, ma.Top, ma.Right, ma.Bottom };
                    d["anchorMonitorDpi"] = (int)wdpi;
                }
            }
            catch { }
            d["selectionLength"] = _windows.SelectionLength;
            CardWindow c = Card;
            if (c != null)
            {
                try { d["card"] = c.DevState(); } catch { d["card"] = null; }
            }
            else
            {
                d["card"] = null;
            }
            return d;
        }
    }
}
