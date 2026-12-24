using System;
using System.Collections.Generic;
using System.IO;

namespace DshScreenKit
{
    internal sealed partial class AppHost
    {
        // ------------------------------------------------------------------
        // --dev test hooks (never active unless the process was launched with --dev)
        // ------------------------------------------------------------------
        private void HandleDev(Dictionary<string, object> msg, string type)
        {
            if (_controller == null) return;
            switch (type)
            {
                case "dev-simulate-selection":
                    {
                        string text = Json.Str(msg, "text") ?? "";
                        int x = Json.Int(msg, "x") ?? 400;
                        int y = Json.Int(msg, "y") ?? 300;
                        _controller.DevSimulateSelection(text, x, y, Json.Bool(msg, "hotkey") == true);
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-wheel":
                    {
                        int delta = Json.Int(msg, "delta") ?? 1;
                        if (_screenshot != null) _screenshot.DevWheel(delta);
                        Log.Info("dev-screenshot-wheel delta=" + delta);
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-font":
                    {
                        string family = Json.Str(msg, "family") ?? "";
                        bool ok = _screenshot != null && _screenshot.DevSetTextFontFamily(family);
                        Log.Info("dev-screenshot-font ok=" + ok + " family=" + Safe(family));
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-fontsize":
                    {
                        string raw = Json.Str(msg, "value") ?? "";
                        double px;
                        bool parsed = double.TryParse(raw, out px);
                        bool ok = parsed && _screenshot != null && _screenshot.DevSetTextFontSize(px);
                        Log.Info("dev-screenshot-fontsize ok=" + ok + " value=" + Safe(raw));
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-typing":
                    {
                        string text = Json.Str(msg, "text") ?? "";
                        bool ok = _screenshot != null && _screenshot.DevTypeText(text);
                        Log.Info("dev-screenshot-typing ok=" + ok + " chars=" + text.Length);
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-key":
                    {
                        string key = Json.Str(msg, "key") ?? "Enter";
                        bool ok = _screenshot != null && _screenshot.DevScreenshotKey(key);
                        Log.Info("dev-screenshot-key key=" + Safe(key) + " handled=" + ok);
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-text":
                    {
                        string text = Json.Str(msg, "text") ?? "";
                        bool ok = _screenshot != null && _screenshot.DevSetText(text);
                        Log.Info("dev-screenshot-text ok=" + ok + " chars=" + text.Length);
                        SendDevState();
                        break;
                    }
                case "dev-click":
                    {
                        string target = Json.Str(msg, "target") ?? "";
                        string result = target.StartsWith("screenshot-", StringComparison.Ordinal)
                            ? (_screenshot != null ? _screenshot.DevClick(target) : "no-controller")
                            : _controller.DevClick(target);
                        Log.Info("dev-click target=" + Safe(target) + " result=" + Safe(result));
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-start":
                    {
                        bool ok = _screenshot != null && _screenshot.DevStart();
                        Log.Info("dev-screenshot-start ok=" + ok);
                        SendDevState();
                        break;
                    }
                case "dev-screenshot-pointer":
                    {
                        string kind = Json.Str(msg, "kind") ?? "";
                        int sx = Json.Int(msg, "x") ?? 0;
                        int sy = Json.Int(msg, "y") ?? 0;
                        string result = _screenshot != null ? _screenshot.DevPointer(kind, sx, sy) : "no-controller";
                        Log.Info("dev-screenshot-pointer kind=" + Safe(kind) + " x=" + sx + " y=" + sy + " result=" + Safe(result));
                        SendDevState();
                        break;
                    }
                case "dev-state":
                    SendDevState();
                    break;
                case "dev-cursor":
                    {
                        int cxp = Json.Int(msg, "x") ?? 0;
                        int cyp = Json.Int(msg, "y") ?? 0;
                        bool cok = Native.SetCursorPos(cxp, cyp);
                        Log.Info("dev-cursor x=" + cxp + " y=" + cyp + " ok=" + cok);
                        SendDevState();
                        break;
                    }
                case "dev-pin-create":
                    {
                        int w = Json.Int(msg, "w") ?? 120;
                        int h = Json.Int(msg, "h") ?? 80;
                        int x = Json.Int(msg, "x") ?? 100;
                        int y = Json.Int(msg, "y") ?? 100;
                        PinWindow pin = _pins != null ? _pins.PinBitmap(PinManager.MakeDevPattern(w, h), x, y, 1.0, "dev") : null;
                        Log.Info("dev-pin-create ok=" + (pin != null) + " w=" + w + " h=" + h + " x=" + x + " y=" + y);
                        SendDevState();
                        break;
                    }
                case "dev-pin-clipboard":
                    {
                        string mode = Json.Str(msg, "mode") ?? "image";
                        int w = Json.Int(msg, "w") ?? 120;
                        int h = Json.Int(msg, "h") ?? 80;
                        ClipboardSnapshot snap = ClipboardSnapshot.Capture();
                        if (!snap.Captured) { SendDevState(); break; }
                        ClipboardStamp written = default(ClipboardStamp);
                        bool pinOk = false;
                        try
                        {
                            if (mode == "empty")
                            {
                                try { System.Windows.Clipboard.Clear(); } catch { }
                            }
                            else
                            {
                                ClipboardWriter.SetImage(PinManager.MakeDevPattern(w, h));
                            }
                            written = ClipboardProtection.Inspect();
                            pinOk = _pins != null && _pins.PinFromClipboard();
                        }
                        catch (Exception ex) { Log.Exception("dev-pin-clipboard", ex); }
                        try { RestoreDevClipboard(snap, written, mode == "empty"); } catch (Exception ex) { Log.Exception("dev-pin-clipboard restore", ex); }
                        Log.Info("dev-pin-clipboard mode=" + Safe(mode) + " ok=" + pinOk);
                        SendDevState();
                        break;
                    }
                case "dev-pin-drag":
                    {
                        int index = Json.Int(msg, "index") ?? 0;
                        int dx = Json.Int(msg, "dx") ?? 0;
                        int dy = Json.Int(msg, "dy") ?? 0;
                        PinWindow pin = _pins != null ? _pins.PinByIndex(index) : null;
                        if (pin != null)
                        {
                            int cx = pin.LeftPx + pin.WidthPx / 2, cy = pin.TopPx + pin.HeightPx / 2;
                            pin.DevDragBegin(cx, cy);
                            pin.DevDragMove(cx + dx, cy + dy);
                            pin.DevDragEnd();
                        }
                        Log.Info("dev-pin-drag index=" + index + " dx=" + dx + " dy=" + dy + " ok=" + (pin != null));
                        SendDevState();
                        break;
                    }
                case "dev-pin-key":
                    {
                        int index = Json.Int(msg, "index") ?? 0;
                        string key = Json.Str(msg, "key") ?? "";
                        PinWindow pin = _pins != null ? _pins.PinByIndex(index) : null;
                        bool ok = pin != null && pin.DevKey(key);
                        Log.Info("dev-pin-key index=" + index + " key=" + Safe(key) + " handled=" + ok);
                        SendDevState();
                        break;
                    }
                case "dev-pin-wheel":
                    {
                        int index = Json.Int(msg, "index") ?? 0;
                        int delta = Json.Int(msg, "delta") ?? 120;
                        bool ctrl = Json.Bool(msg, "ctrl") ?? false;
                        PinWindow pin = _pins != null ? _pins.PinByIndex(index) : null;
                        if (pin != null) pin.DevWheel(delta, ctrl);
                        Log.Info("dev-pin-wheel index=" + index + " delta=" + delta + " ctrl=" + ctrl + " ok=" + (pin != null));
                        SendDevState();
                        break;
                    }
                case "dev-pin-action":
                    {
                        int index = Json.Int(msg, "index") ?? 0;
                        string action = Json.Str(msg, "action") ?? "";
                        string path = Json.Str(msg, "path") ?? "";
                        PinWindow pin = _pins != null ? _pins.PinByIndex(index) : null;
                        if (pin != null && _pins != null)
                        {
                            if (action == "copy")
                            {
                                ClipboardSnapshot snap = ClipboardSnapshot.Capture();
                                if (snap.Captured) _pins.CopyPin(pin);
                                try { if (snap.Captured) RestoreDevClipboard(snap, ClipboardProtection.Inspect(), false); } catch (Exception ex) { Log.Exception("dev pin copy restore", ex); }
                            }
                            else if (action == "save") _pins.SavePinTo(pin, path);
                            else if (action == "clickthrough") pin.SetClickThrough(!pin.ClickThrough);
                            else if (action == "close") _pins.ClosePin(pin);
                            else if (action == "reset") pin.DevResetSizeAndOpacity();
                            else if (action == "select") _pins.SelectPin(pin);
                            else if (action == "deselect") _pins.ClearPinSelection();
                        }
                        Log.Info("dev-pin-action index=" + index + " action=" + Safe(action) + " ok=" + (pin != null));
                        SendDevState();
                        break;
                    }
                case "dev-pin-hideall":
                    if (_pins != null) _pins.ToggleHideAllPins();
                    SendDevState();
                    break;
                case "dev-pin-cancel-clickthrough":
                    if (_pins != null) _pins.CancelAllClickThrough();
                    SendDevState();
                    break;
                case "dev-pin-clickthrough-point":
                    {
                        int px = Json.Int(msg, "x") ?? 0;
                        int py = Json.Int(msg, "y") ?? 0;
                        if (_pins != null) _pins.ToggleClickThroughAtPoint(px, py);
                        SendDevState();
                        break;
                    }
                case "dev-history-hover":
                    {
                        string hid = Json.Str(msg, "id") ?? "";
                        bool hover = Json.Bool(msg, "on") ?? true;
                        CardWindow hc = _controller.Card;
                        bool ok = hc != null && hc.View.DevSetHistoryHover(hid, hover);
                        Log.Info("dev-history-hover id=" + Safe(hid) + " on=" + hover + " ok=" + ok);
                        SendDevState();
                        break;
                    }
                case "dev-history-delete":
                    {
                        string hid = Json.Str(msg, "id") ?? "";
                        CardWindow dc = _controller.Card;
                        bool ok = dc != null && dc.View.DevClickHistoryTrash(hid);
                        Log.Info("dev-history-delete id=" + Safe(hid) + " ok=" + ok);
                        SendDevState();
                        break;
                    }
                case "dev-history-scroll":
                    {
                        CardWindow sc = _controller.Card;
                        int off = Json.Int(msg, "offset") ?? 100;
                        if (sc != null && sc.View.HistoryScrollViewer != null)
                        {
                            sc.View.HistoryScrollViewer.ScrollToVerticalOffset(off);
                            sc.View.HistoryScrollViewer.UpdateLayout();
                        }
                        Log.Info("dev-history-scroll offset=" + off);
                        SendDevState();
                        break;
                    }
                case "dev-source-height":
                    {
                        CardWindow hc = _controller.Card;
                        if (hc != null)
                        {
                            int? h = Json.Int(msg, "height");
                            hc.View.SetSourceHeight(h.HasValue && h.Value > 0 ? (double)h.Value : double.NaN);
                            hc.View.UpdateLayout();
                        }
                        Log.Info("dev-source-height value=" + (Json.Int(msg, "height") ?? -1));
                        SendDevState();
                        break;
                    }
                case "dev-text-scroll":
                    {
                        CardWindow hc = _controller.Card;
                        string tgt = Json.Str(msg, "target") ?? "translation";
                        int off = Json.Int(msg, "offset") ?? 0;
                        if (hc != null)
                        {
                            hc.View.DevScrollText(tgt, off);
                            hc.View.UpdateLayout();
                        }
                        Log.Info("dev-text-scroll target=" + Safe(tgt) + " offset=" + off);
                        SendDevState();
                        break;
                    }
                case "dev-mouse":
                    {
                        string kind = Json.Str(msg, "kind") ?? "";
                        int mx = Json.Int(msg, "x") ?? 0;
                        int my = Json.Int(msg, "y") ?? 0;
                        string r = _controller.DevMouse(kind, mx, my);
                        Log.Info("dev-mouse kind=" + Safe(kind) + " x=" + mx + " y=" + my + " result=" + Safe(r));
                        SendDevState();
                        break;
                    }
                case "dev-tray-menu":
                    if (_tray != null) _tray.ShowMenuForDev();
                    SendDevState();
                    break;
                case "dev-tray-close":
                    if (_tray != null) _tray.CloseMenu();
                    SendDevState();
                    break;
                case "dev-tray-pause":
                    TogglePause();
                    SendDevState();
                    break;
                case "dev-snapshot":
                    {
                        string dir = Json.Str(msg, "dir") ?? "";
                        string target = Json.Str(msg, "target") ?? "both";
                        string name = Json.Str(msg, "name") ?? "";
                        List<string> files = new List<string>();
                        try { files = PreviewRenderer.SnapshotLive(_controller, dir, target, name); }
                        catch (Exception ex) { Log.Exception("dev snapshot", ex); }
                        if ((target == "screenshot" || target == "both") && _screenshot != null && !string.IsNullOrEmpty(dir))
                        {
                            try
                            {
                                string sf = _screenshot.DevSnapshot(dir, name);
                                if (!string.IsNullOrEmpty(sf)) files.Add(sf);
                            }
                            catch (Exception ex) { Log.Exception("dev snapshot screenshot", ex); }
                        }
                        if ((target == "tray" || target == "both") && _tray != null && !string.IsNullOrEmpty(dir))
                        {
                            try
                            {
                                System.Windows.Window mw = _tray.MenuWindowForSnapshot;
                                if (mw != null)
                                {
                                    Directory.CreateDirectory(dir);
                                    string prefix = string.IsNullOrEmpty(name) ? "" : name + "-";
                                    string f = Path.Combine(dir, prefix + "tray.png");
                                    if (PreviewRenderer.SnapshotWindow(mw, f)) files.Add(f);
                                }
                            }
                            catch (Exception ex) { Log.Exception("dev snapshot tray", ex); }
                        }
                        if ((target == "pins" || target == "pin" || target == "both") && _pins != null && !string.IsNullOrEmpty(dir))
                        {
                            try
                            {
                                Directory.CreateDirectory(dir);
                                string prefix = string.IsNullOrEmpty(name) ? "" : name + "-";
                                for (int i = 0; i < _pins.Count; i++)
                                {
                                    PinWindow pw = _pins.PinByIndex(i);
                                    if (pw == null || !pw.IsVisible) continue;
                                    string pf = Path.Combine(dir, prefix + "pin-" + i + ".png");
                                    if (PreviewRenderer.SnapshotWindow(pw, pf)) files.Add(pf);
                                }
                            }
                            catch (Exception ex) { Log.Exception("dev snapshot pins", ex); }
                        }
                        Dictionary<string, object> res = new Dictionary<string, object>();
                        res["type"] = "dev-snapshot-done";
                        res["files"] = files.ToArray();
                        _bridge.SendDevState(res);
                        break;
                    }
                case "dev-exit":
                    RequestExit("dev-exit");
                    break;
                default:
                    Log.Info("unknown dev command ignored");
                    break;
            }
        }

        private void SendDevState()
        {
            try
            {
                Dictionary<string, object> d = _controller.DevState();
                d["uiLanguage"] = UiText.Language;
                if (_screenshot != null)
                {
                    try { d["screenshot"] = _screenshot.DevState(); } catch (Exception ex) { Log.Exception("screenshot dev state", ex); }
                }
                try { Native.POINT cp; if (Native.GetCursorPos(out cp)) d["cursorPx"] = new int[] { cp.X, cp.Y }; } catch { }
                if (_pins != null)
                {
                    try
                    {
                        _pins.CollectDevState(pins => { d["pins"] = pins; _bridge.SendDevState(d); });
                        return;
                    }
                    catch (Exception ex) { Log.Exception("pins dev state", ex); }
                }
                _bridge.SendDevState(d);
            }
            catch (Exception ex) { Log.Exception("dev state", ex); }
        }

        private static void RestoreDevClipboard(ClipboardSnapshot snapshot, ClipboardStamp written, bool empty)
        {
            if (written.IsFrom((uint)System.Diagnostics.Process.GetCurrentProcess().Id) ||
                (empty && written.Owner == IntPtr.Zero))
                new ClipboardTransaction(new SystemClipboardAccess()).Restore(snapshot, written);
        }
    }
}
