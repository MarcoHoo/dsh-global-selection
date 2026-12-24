using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotController
    {
        // ------------------------------------------------------------------
        // dev/test helpers (only reachable when the process was started with --dev)
        // ------------------------------------------------------------------
        public bool DevStart()
        {
            if (_disposed || _busy || !_cfg.ScreenshotEnabled || IsActive) return false;
            StartSession("dev");
            return _overlay != null;
        }

        public string DevPointer(string kind, int x, int y)
        {
            if (_overlay == null || _snapshot == null) return "no-overlay";
            int lx = x - _snapshot.Bounds.Left;
            int ly = y - _snapshot.Bounds.Top;
            switch (kind)
            {
                case "down": _overlay.DevPointerDown(lx, ly); return "ok";
                case "move": _overlay.DevPointerMove(lx, ly); return "ok";
                case "up": _overlay.DevPointerUp(lx, ly); return "ok";
                default: return "unknown-kind";
            }
        }

        public string DevClick(string target)
        {
            if (_overlay == null) return "no-overlay";
            string t = target ?? "";
            if (t.StartsWith("screenshot-", StringComparison.Ordinal)) t = t.Substring("screenshot-".Length);
            if (t.StartsWith("tool-", StringComparison.Ordinal))
            {
                string n = t.Substring(5);
                if (n == "pin") return "disabled";
                return _overlay.DevActivateTool(n) ? "ok" : "unknown";
            }
            if (t.StartsWith("color-", StringComparison.Ordinal))
            {
                int ci;
                if (int.TryParse(t.Substring(6), out ci) && _overlay.DevSetColorIndex(ci)) return "ok";
                return "unknown";
            }
            switch (t)
            {
                case "copy": _overlay.DevClickButton("copy"); return "ok";
                case "pin": _overlay.DevClickButton("pin"); return "ok";
                case "save": _overlay.DevClickButton("save"); return "ok";
                case "cancel": _overlay.DevClickButton("cancel"); return "ok";
                case "undo": _overlay.DevUndo(); return "ok";
                case "redo": _overlay.DevRedo(); return "ok";
                case "toggle-variant": return _overlay.DevToggleVariant() ? "ok" : "not-applicable";
                case "toggle-fill": _overlay.DevToggleShapeFill(); return "ok";
                case "cycle-width": _overlay.DevCycleWidth(1); return "ok";
                case "text-bold": _overlay.DevToggleTextBold(); return "ok";
                case "text-italic": _overlay.DevToggleTextItalic(); return "ok";
                case "text-stroke": _overlay.DevToggleTextStroke(); return "ok";
                case "delete": return _overlay.DevDeleteActive() ? "ok" : "none";
                case "text-cancel": return _overlay.DevCancelText() ? "ok" : "none";
                default: return "unknown";
            }
        }

        public void DevWheel(int delta) { if (_overlay != null) _overlay.DevWheel(delta); }
        public bool DevSetTextFontFamily(string family) { if (_overlay == null) return false; _overlay.DevSetTextFontFamily(family); return true; }
        public bool DevSetTextFontSize(double px) { if (_overlay == null) return false; _overlay.DevSetTextFontSize(px); return true; }

        public bool DevSetText(string text)
        {
            return _overlay != null && _overlay.DevSetTextAndCommit(text);
        }
        public bool DevTypeText(string text)
        {
            return _overlay != null && _overlay.DevSetTypingText(text);
        }
        public bool DevScreenshotKey(string key)
        {
            return _overlay != null && _overlay.DevRaiseKey(key);
        }

        public string DevSnapshot(string dir, string name)
        {
            if (_overlay == null || string.IsNullOrEmpty(dir)) return "";
            try
            {
                Directory.CreateDirectory(dir);
                string prefix = string.IsNullOrEmpty(name) ? "" : name + "-";
                string file = Path.Combine(dir, prefix + "screenshot.png");
                return PreviewRenderer.SnapshotWindow(_overlay, file) ? file : "";
            }
            catch (Exception ex) { Log.Exception("screenshot dev snapshot", ex); return ""; }
        }

        public Dictionary<string, object> DevState()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["enabled"] = _cfg.ScreenshotEnabled;
            d["hotkey"] = _cfg.ScreenshotHotkey;
            d["hotkeyRegistered"] = IsHotkeyRegistered;
            d["hotkeyError"] = HotkeyError;
            d["recordingHotkey"] = _cfg.RecordingHotkey;
            d["recordingHotkeyRegistered"] = RecordingShortcut.IsRegistered;
            d["recordingHotkeyError"] = RecordingShortcut.LastError;
            d["autoCopy"] = _cfg.ScreenshotAutoCopy;
            d["configuredStrokeWidth"] = _cfg.ScreenshotStrokeWidth;
            d["configuredTextFontSizePx"] = _cfg.ScreenshotTextFontSize;
            d["configuredTextFontFamily"] = _cfg.ScreenshotTextFontFamily;
            d["active"] = IsActive;
            d["recording"] = Recording.Active ? Recording.State.ToString() : "idle";
            d["videoMode"] = _overlay != null && _overlay.VideoMode;
            d["overlayVisible"] = _overlay != null && _overlay.IsVisible;
            d["phase"] = _overlay != null ? _overlay.Phase : "idle";
            d["toolbarVisible"] = _overlay != null && _overlay.ToolbarVisible;
            d["statusText"] = _overlay != null ? _overlay.StatusText : "";
            d["hintText"] = _overlay != null ? _overlay.HintText : "";
            d["infoText"] = _overlay != null ? _overlay.InfoText : "";
            d["busy"] = _busy;
            d["sessionCount"] = _sessionCount;
            d["lastTrigger"] = _lastTrigger;
            d["lastAction"] = _lastAction;
            d["lastError"] = _lastError;
            d["lastSavedPath"] = _lastSavedPath;
            d["lastSavedW"] = _lastSavedW;
            d["lastSavedH"] = _lastSavedH;
            d["lastSavedBytes"] = _lastSavedBytes;
            d["lastAutoCopied"] = _lastAutoCopied;
            try
            {
                if (_overlay != null)
                {
                    IntPtr hwnd = _overlay.Hwnd;
                    d["overlayHwnd"] = Native.HwndValue(hwnd);
                    Native.RECT wr = Native.GetWindowRectSafe(hwnd);
                    d["overlayRect"] = new int[] { wr.Left, wr.Top, wr.Width, wr.Height };
                    d["overlayDpi"] = Native.DpiForWindowSafe(hwnd);
                    Int32Rect sel = _overlay.SelectionPx;
                    d["selectionPx"] = new int[] { sel.X, sel.Y, sel.Width, sel.Height };
                    d["tool"] = _overlay.ToolName;
                    d["annotations"] = _overlay.AnnotationCount;
                    d["redoDepth"] = _overlay.RedoCount;
                    d["canUndo"] = _overlay.CanUndo;
                    d["canRedo"] = _overlay.CanRedo;
                    d["handleCount"] = _overlay.HandleCount;
                    d["stylePanelVisible"] = _overlay.StylePanelVisible;
                    d["toolbarWidth"] = Math.Round(_overlay.ToolbarWidthDip, 1);
                    d["toolbarHeight"] = Math.Round(_overlay.ToolbarHeightDip, 1);
                    d["currentColor"] = _overlay.CurrentColorHex;
                    d["currentWidthPx"] = _overlay.CurrentWidthPx;
                    d["shapeFilled"] = _overlay.ShapeFilled;
                    d["thicknessSelected"] = _overlay.ThicknessSelected;
                    d["cursor"] = _overlay.CursorName;
                    d["annotationHandleCount"] = _overlay.AnnotationHandleCount;
                    d["activeAnnotationKind"] = _overlay.ActiveAnnotationKind;
                    d["annotationSummary"] = _overlay.AnnotationSummary;
                    d["editingText"] = _overlay.EditingText;
                    d["textEditing"] = _overlay.TextEditing;
                    d["textBold"] = _overlay.TextBold;
                    d["textItalic"] = _overlay.TextItalic;
                    d["textStroke"] = _overlay.TextStroke;
                    d["textFontFamily"] = _overlay.TextFontFamily;
                    d["textFontSizePx"] = _overlay.TextFontSizePx;
                    d["textBoxWidthPx"] = _overlay.TextBoxWidthPx;
                    d["textMeasuredHeightDip"] = _overlay.TextMeasuredHeightDip;
                    d["textBoxExtentHeightDip"] = _overlay.TextBoxExtentHeightDip;
                    d["textBoxExtentWidthDip"] = _overlay.TextBoxExtentWidthDip;
                    d["textBoxViewportHeightDip"] = _overlay.TextBoxViewportHeightDip;
                    d["textBoxViewportWidthDip"] = _overlay.TextBoxViewportWidthDip;
                    d["textBoxTextWrapping"] = _overlay.TextBoxTextWrapping;
                    d["textBoxVerticalScrollBarVisibility"] = _overlay.TextBoxVerticalScrollBarVisibility;
                    d["textBoxHorizontalScrollBarVisibility"] = _overlay.TextBoxHorizontalScrollBarVisibility;
                    d["textBoxLineCount"] = _overlay.TextBoxLineCount;
                    d["toolbarLeft"] = _overlay.ToolbarLeftDip;
                    d["mainToolbarWidth"] = _overlay.MainToolbarWidthDip;
                    d["textAngleDeg"] = _overlay.TextAngleDeg;
                    d["textBoxHeightPx"] = _overlay.TextBoxHeightPx;
                    d["textCenterX"] = _overlay.TextCenterX;
                    d["textCenterY"] = _overlay.TextCenterY;
                    if (_snapshot != null)
                    {
                        d["selectionScreenPx"] = new int[] { _snapshot.Bounds.Left + sel.X, _snapshot.Bounds.Top + sel.Y, sel.Width, sel.Height };
                    }
                }
                else
                {
                    d["overlayHwnd"] = 0;
                    d["selectionPx"] = new int[] { 0, 0, 0, 0 };
                }
            }
            catch { }
            if (_snapshot != null)
            {
                d["snapshotWidth"] = _snapshot.Width;
                d["snapshotHeight"] = _snapshot.Height;
                d["snapshotBounds"] = new int[] { _snapshot.Bounds.Left, _snapshot.Bounds.Top, _snapshot.Bounds.Width, _snapshot.Bounds.Height };
                d["captureMs"] = (int)_snapshot.CaptureMs;
                d["captureBackend"] = _snapshot.Backend;
            }
            else
            {
                d["snapshotWidth"] = 0;
                d["snapshotHeight"] = 0;
            }
            return d;
        }
    }
}
