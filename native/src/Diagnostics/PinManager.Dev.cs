using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    internal sealed partial class PinManager
    {
        // ------------------------------------------------------------------
        // dev state and hooks
        // ------------------------------------------------------------------
        public PinWindow PinByIndex(int index)
        {
            if (index < 0 || index >= _pins.Count) return null;
            return _pins[index];
        }

        // Only an explicit --dev state request needs totals for the whole
        // directory. Keep enumeration off the UI and out of normal hotkeys.
        public void CollectDevState(Action<Dictionary<string, object>> ready)
        {
            var state = DevState();
            var cache = _history.Current;
            if (cache == null) { ready(state); return; }
            var tickets = _pins.ConvertAll(pin => pin.HistoryTicket);
            var counts = _files.Run(delegate {
                int total = 0, available = 0;
                var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var ticket in tickets)
                    if (ticket != null && !string.IsNullOrEmpty(ticket.Path)) open.Add(ticket.Path);
                if (Directory.Exists(cache.DirectoryPath))
                    foreach (string file in Directory.EnumerateFiles(cache.DirectoryPath, PinHistoryCleanup.Prefix + "*.png"))
                    {
                        if (!PinHistoryCleanup.IsHistory(file)) continue;
                        total++;
                        if (!open.Contains(file) && !cache.HasClosedState(file)) available++;
                    }
                return new[] { total, available };
            });
            ImageFileQueue.Observe(_dispatcher, counts, values => {
                state["historyFileCount"] = values[0];
                state["historyUnconsumed"] = values[1];
                ready(state);
            }, error => ready(state));
        }

        public Dictionary<string, object> DevState()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["count"] = _pins.Count;
            d["allHidden"] = _allHidden;
            d["pinHotkey"] = _cfg.PinHotkey;
            d["pinHotkeyRegistered"] = IsPinHotkeyRegistered;
            d["pinHotkeyError"] = PinHotkeyError;
            d["pinClickThroughHotkey"] = _cfg.PinClickThroughHotkey;
            d["pinClickThroughHotkeyRegistered"] = IsClickThroughHotkeyRegistered;
            d["pinClickThroughHotkeyError"] = ClickThroughHotkeyError;
            d["lastAction"] = _lastAction;
            d["lastError"] = _lastError;
            d["lastCopiedW"] = _lastCopiedW;
            d["lastCopiedH"] = _lastCopiedH;
            d["lastSavedPath"] = _lastSavedPath;
            d["lastSavedW"] = _lastSavedW;
            d["lastSavedH"] = _lastSavedH;
            d["lastSavedBytes"] = _lastSavedBytes;

            var cache = _history.Current;
            d["historyCount"] = cache == null ? 0 : cache.ClosedCount;
            d["selectedId"] = _selectedPin != null ? _selectedPin.Id : 0;
            d["historyDir"] = cache == null ? "" : cache.DirectoryPath;
            d["historyCached"] = cache == null ? 0 : cache.Count;
            d["lastHistorySavedPath"] = _lastHistorySavedPath;
            d["pinHistoryRetention"] = _cfg.PinHistoryRetention;

            List<object> arr = new List<object>();
            for (int i = 0; i < _pins.Count; i++) arr.Add(_pins[i].DevState());
            d["items"] = arr;
            return d;
        }

        public static BitmapSource MakeDevPattern(int width, int height)
        {
            int w = Math.Max(1, Math.Min(2048, width));
            int h = Math.Max(1, Math.Min(2048, height));
            int stride = w * 4;
            byte[] px = new byte[stride * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * stride + x * 4;
                    bool left = x < w / 2;
                    bool top = y < h / 2;
                    byte b, g, r;
                    if (top && left) { r = 255; g = 0; b = 0; }
                    else if (top && !left) { r = 0; g = 255; b = 0; }
                    else if (!top && left) { r = 0; g = 0; b = 255; }
                    else { r = 255; g = 255; b = 0; }
                    px[i] = b; px[i + 1] = g; px[i + 2] = r; px[i + 3] = 255;
                }
            }
            BitmapSource bs = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, stride);
            bs.Freeze();
            return bs;
        }
    }
}
