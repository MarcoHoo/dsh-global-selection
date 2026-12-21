// PinManager.cs - M3 pinned-image lifecycle: clipboard/screenshot pinning,
// hotkeys, multi-pin commands, click-through recovery and cleanup.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace DshScreenKit
{
    internal sealed class PinManager : IDisposable
    {
        internal sealed class PinHistoryEntry
        {
            public readonly string HistoryPath;
            public readonly string SortName;
            public BitmapSource Image;
            public int LeftPx, TopPx;
            public double Scale, Opacity;
            public string Source;

            public PinHistoryEntry(string path)
            {
                HistoryPath = path;
                // The original filename records capture time, even after closing or moving a pin.
                SortName = string.IsNullOrEmpty(path) ? NewHistoryFileName() : Path.GetFileName(path);
            }
        }

        private const int MaxPins = 50;
        private const int MaxPinHistory = 32;
        private readonly HostBridge _host;
        private readonly HelperConfig _cfg;
        private readonly Action<string, string> _notify;
        private readonly Func<bool> _screenshotActive;
        private readonly Func<bool> _screenshotPinShortcut;
        private readonly HotkeyManager _pinHotkey;
        private readonly HotkeyManager _clickThroughHotkey;
        private readonly List<PinWindow> _pins = new List<PinWindow>();
        private bool _pinHotkeyInitialized;
        private bool _ctHotkeyInitialized;
        private bool _disposed;
        private bool _allHidden;
        private int _nextId = 1;
        private string _lastAction = "none";
        private string _lastError = "";
        private int _lastCopiedW, _lastCopiedH;
        private string _lastSavedPath = "";
        private int _lastSavedW, _lastSavedH;
        private long _lastSavedBytes;
        private PinWindow _selectedPin;
        private readonly List<PinHistoryEntry> _closedHistory = new List<PinHistoryEntry>();
        private readonly HashSet<string> _consumedHistoryFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _suppressHistory;
        private string _lastHistorySavedPath = "";

        public PinManager(HostBridge host, HelperConfig cfg, Action<string, string> notify, Func<bool> screenshotActive, Func<bool> screenshotPinShortcut)
        {
            _host = host;
            _cfg = cfg;
            _notify = notify;
            _screenshotActive = screenshotActive;
            _screenshotPinShortcut = screenshotPinShortcut;
            _pinHotkey = new HotkeyManager();
            _pinHotkey.Pressed += delegate { OnPinHotkey(); };
            _clickThroughHotkey = new HotkeyManager();
            _clickThroughHotkey.Pressed += delegate { ToggleClickThroughAtCursor(); };
        }

        public int Count { get { return _pins.Count; } }
        public bool PinsHidden { get { return _allHidden; } }
        public bool IsPinHotkeyRegistered { get { return _pinHotkey.IsRegistered; } }
        public string PinHotkeyError { get { return _pinHotkey.LastError; } }
        public bool IsClickThroughHotkeyRegistered { get { return _clickThroughHotkey.IsRegistered; } }
        public string ClickThroughHotkeyError { get { return _clickThroughHotkey.LastError; } }

        // ------------------------------------------------------------------
        // config / hotkeys
        // ------------------------------------------------------------------
        public void ApplyConfig(HelperConfig previous)
        {
            try
            {
                if (_disposed) return;
                bool initial = !_pinHotkeyInitialized || previous == null;
                bool pinChanged = initial
                    || !string.Equals(previous.PinHotkey ?? "", _cfg.PinHotkey ?? "", StringComparison.Ordinal)
                    || previous.ScreenshotEnabled != _cfg.ScreenshotEnabled;
                if (pinChanged)
                {
                    _pinHotkeyInitialized = true;
                    string spec = _cfg.ScreenshotEnabled ? (_cfg.PinHotkey ?? "") : "";
                    bool ok = _pinHotkey.Apply(spec);
                    if (!ok && spec.Trim().Length > 0)
                    {
                        try { _host.SendLog("warn", "pin hotkey unavailable: " + spec); } catch { }
                        if (_notify != null) _notify("DSH " + UiText.T("pinImage"), UiText.Shortcut("hotkeyBusy", spec));
                    }
                }
                bool ctChanged = !_ctHotkeyInitialized || previous == null
                    || !string.Equals(previous.PinClickThroughHotkey ?? "", _cfg.PinClickThroughHotkey ?? "", StringComparison.Ordinal)
                    || previous.ScreenshotEnabled != _cfg.ScreenshotEnabled;
                if (ctChanged)
                {
                    _ctHotkeyInitialized = true;
                    string spec2 = _cfg.ScreenshotEnabled ? (_cfg.PinClickThroughHotkey ?? "") : "";
                    bool ok2 = _clickThroughHotkey.Apply(spec2);
                    if (!ok2 && spec2.Trim().Length > 0)
                    {
                        try { _host.SendLog("warn", "pin click-through hotkey unavailable: " + spec2); } catch { }
                        if (_notify != null) _notify("DSH " + UiText.T("pinImage"), UiText.Shortcut("hotkeyBusy", spec2));
                    }
                }
                if (!_cfg.ScreenshotEnabled) CloseAllPins();
                else if (previous != null && previous.UiLanguage != _cfg.UiLanguage)
                    foreach (PinWindow pin in _pins) pin.RefreshLanguage();
                if (initial || previous.PinSaveDir != _cfg.PinSaveDir || previous.PinHistoryRetention != _cfg.PinHistoryRetention)
                    PruneScreenshotHistory();
            }
            catch (Exception ex) { Log.Exception("pin apply config", ex); }
        }

        private void OnPinHotkey()
        {
            try
            {
                if (_disposed || !_cfg.ScreenshotEnabled) return;
                if (_screenshotActive != null && _screenshotActive())
                {
                    // While the screenshot overlay is open, the pin hotkey means
                    // "pin the current selection now" (same as clicking the pin button / Ctrl+T).
                    bool pinned = _screenshotPinShortcut != null && _screenshotPinShortcut();
                    Log.Info("pin hotkey routed to screenshot selection ok=" + pinned);
                    return;
                }
                if (!TryRecoverOffscreenPin()) RestoreNextPin();
            }
            catch (Exception ex) { Log.Exception("pin hotkey", ex); }
        }

        private bool TryRecoverOffscreenPin()
        {
            if (_allHidden || _pins.Count == 0) return false;
            var areas = PinPlacement.WorkAreas();
            for (int i = _pins.Count - 1; i >= 0; i--)
            {
                PinWindow pin = _pins[i];
                if (!pin.RecoverIfOffscreen(areas)) continue;
                SelectPin(pin);
                try { pin.Activate(); } catch { }
                _lastAction = "pin-recovered"; _lastError = "";
                Log.Info("pin: recovered offscreen id=" + pin.Id);
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------
        // pin creation
        // ------------------------------------------------------------------
        private static BitmapSource GetClipboardImage()
        {
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    if (System.Windows.Clipboard.ContainsImage())
                    {
                        BitmapSource img = System.Windows.Clipboard.GetImage();
                        if (img != null)
                        {
                            try { if (img.CanFreeze) img.Freeze(); } catch { }
                            if (img.PixelWidth > 0 && img.PixelHeight > 0) return img;
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (i == 3) Log.Exception("pin clipboard get", ex);
                }
                Thread.Sleep(30 + i * 25);
            }
            return null;
        }

        public bool PinFromClipboard()
        {
            if (_disposed) return false;
            if (_pins.Count >= MaxPins)
            {
                _lastAction = "pin-limit"; _lastError = "max-pins";
                if (_notify != null) _notify("DSH " + UiText.T("pinImage"), UiText.T("tooManyImages") + " (" + MaxPins + ")");
                return false;
            }
            BitmapSource img = GetClipboardImage();
            if (img == null)
            {
                _lastAction = "pin-clipboard-empty"; _lastError = "no-image";
                Log.Info("pin: clipboard has no image");
                if (_notify != null) _notify("DSH " + UiText.T("pinImage"), UiText.T("clipboardEmpty"));
                return false;
            }
            PinWindow pin = PinCenteredAtCursor(img, "clipboard");
            if (pin != null)
            {
                _lastAction = "pin-clipboard"; _lastError = "";
                Log.Info("pin: clipboard pinned id=" + pin.Id + " w=" + img.PixelWidth + " h=" + img.PixelHeight + " scale=" + Math.Round(pin.ScaleFactor, 3));
            }
            return pin != null;
        }

        private PinWindow PinCenteredAtCursor(BitmapSource img, string source)
        {
            Native.RECT work;
            Native.POINT cur = PinPlacement.Cursor(out work);
            double sc = 1.0;
            double maxW = Math.Max(32.0, work.Width * 0.9);
            double maxH = Math.Max(32.0, work.Height * 0.9);
            if (img.PixelWidth > maxW) sc = maxW / img.PixelWidth;
            if (img.PixelHeight * sc > maxH) sc = maxH / img.PixelHeight;
            if (sc < PinWindow.MinScale) sc = PinWindow.MinScale;
            if (sc > 1.0) sc = 1.0;
            int w = Math.Max(1, (int)Math.Round(img.PixelWidth * sc));
            int h = Math.Max(1, (int)Math.Round(img.PixelHeight * sc));
            Native.POINT position = PinPlacement.Centered(cur, work, w, h);
            return PinBitmap(img, position.X, position.Y, sc, source);
        }

        public PinWindow PinBitmap(BitmapSource image, int leftPx, int topPx, double scale, string source)
        {
            if (_disposed || image == null || image.PixelWidth < 1 || image.PixelHeight < 1) return null;
            if (_pins.Count >= MaxPins)
            {
                _lastAction = "pin-limit"; _lastError = "max-pins";
                if (_notify != null) _notify("DSH " + UiText.T("pinImage"), UiText.T("tooManyImages") + " (" + MaxPins + ")");
                return null;
            }
            try
            {
                if (_allHidden)
                {
                    _allHidden = false;
                    for (int i = 0; i < _pins.Count; i++) _pins[i].ShowAgain();
                }
                PinWindow pin = new PinWindow(this, _nextId++, image, leftPx, topPx, scale, source);
                _pins.Add(pin);
                SelectPin(pin);
                pin.Show();
                try { pin.Activate(); } catch { }
                Log.Info("pin: created id=" + pin.Id + " source=" + (source ?? "") + " left=" + leftPx + " top=" + topPx + " size=" + pin.WidthPx + "x" + pin.HeightPx);
                return pin;
            }
            catch (Exception ex)
            {
                _lastAction = "pin-failed"; _lastError = ex.GetType().Name;
                Log.Exception("pin create", ex);
                return null;
            }
        }

        /// <summary>Selects one pin (blue glow); all other pins become inactive (gray-white glow).</summary>
        public void SelectPin(PinWindow pin)
        {
            if (pin == null || !_pins.Contains(pin)) return;
            if (ReferenceEquals(_selectedPin, pin)) return;
            _selectedPin = pin;
            for (int i = 0; i < _pins.Count; i++) _pins[i].SetSelected(ReferenceEquals(_pins[i], pin));
        }

        /// <summary>Global mouse-down: the pin under the cursor is selected, any other click clears selection.</summary>
        public void HandlePinMouseDown(int x, int y)
        {
            for (int i = _pins.Count - 1; i >= 0; i--)
            {
                PinWindow pin = _pins[i];
                if (!pin.ClickThrough && pin.ContainsWindowPoint(x, y)) { SelectPin(pin); return; }
            }
            ClearPinSelection();
        }

        /// <summary>Clicking outside every pin clears the selected state of all pins.</summary>
        public void ClearPinSelection()
        {
            if (_selectedPin == null) return;
            _selectedPin = null;
            for (int i = 0; i < _pins.Count; i++) _pins[i].SetSelected(false);
        }

        public void OnPinClosed(PinWindow pin)
        {
            if (pin == null) return;
            _pins.Remove(pin);
            if (ReferenceEquals(_selectedPin, pin)) _selectedPin = null;
            if (!_suppressHistory) AddClosedHistory(pin);
            if (_pins.Count == 0) _allHidden = false;
            Log.Info("pin: closed id=" + pin.Id + " remaining=" + _pins.Count);
        }

        private void AddClosedHistory(PinWindow pin)
        {
            try
            {
                if (pin == null || pin.LogicalImage == null) return;
                string path = pin.HistoryFilePath;
                if (string.IsNullOrEmpty(path)) path = SaveScreenshotHistory(pin.LogicalImage, "closed-pin");
                PinHistoryEntry e = new PinHistoryEntry(path);
                e.Image = pin.LogicalImage;
                e.LeftPx = pin.LeftPx; e.TopPx = pin.TopPx;
                e.Scale = pin.ScaleFactor; e.Opacity = pin.PinOpacity;
                e.Source = pin.PinSource;
                MarkHistoryFileConsumed(path);
                _closedHistory.Add(e);
                if (_closedHistory.Count > MaxPinHistory)
                {
                    // Evict only the window state. The PNG is still available for recall.
                    _consumedHistoryFiles.Remove(_closedHistory[0].HistoryPath);
                    _closedHistory.RemoveAt(0);
                }
                Log.Info("pin: history push count=" + _closedHistory.Count);
            }
            catch (Exception ex) { Log.Exception("pin history push", ex); }
        }

        private void RestoreClosedPin(PinHistoryEntry rec)
        {
            PinWindow pin = PinBitmap(rec.Image, rec.LeftPx, rec.TopPx, rec.Scale, rec.Source);
            if (pin == null) return;
            _closedHistory.Remove(rec);
            if (rec.Opacity > 0) pin.RestoreOpacity(rec.Opacity);
            pin.HistoryFilePath = rec.HistoryPath;
            _lastAction = "pin-history"; _lastError = "";
            Log.Info("pin: restored history id=" + pin.Id + " remaining=" + _closedHistory.Count + " source=" + (rec.Source ?? ""));
        }

        // ------------------------------------------------------------------
        // persistent screenshot history
        // ------------------------------------------------------------------
        public static string DefaultPinHistoryDir()
        {
            return Path.Combine(Log.DataDirectory, "pin-history");
        }

        private string GetPinHistoryDir()
        {
            string configured = _cfg != null ? (_cfg.PinSaveDir ?? "").Trim() : "";
            if (configured.Length == 0) return DefaultPinHistoryDir();
            try
            {
                configured = Environment.ExpandEnvironmentVariables(configured);
                return Path.GetFullPath(configured);
            }
            catch { return configured; }
        }

        private static int RetentionDays(string mode)
        {
            switch ((mode ?? "").Trim().ToLowerInvariant())
            {
                case "1d": return 1;
                case "3d": return 3;
                case "7d": return 7;
                case "1m": return 30;
                case "forever": return 0;
                default: return 7;
            }
        }

        /// <summary>Delete auto-saved screenshot history older than the configured retention period.</summary>
        public void PruneScreenshotHistory()
        {
            try
            {
                int days = RetentionDays(_cfg != null ? _cfg.PinHistoryRetention : "7d");
                string dir = GetPinHistoryDir();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                if (days <= 0) return;
                DateTime cutoff = DateTime.UtcNow.AddDays(-days);
                int removed = 0;
                string[] files = Directory.GetFiles(dir, "DSH_PinHistory_*.png", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < files.Length; i++)
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(files[i]) < cutoff)
                        {
                            File.Delete(files[i]);
                            _consumedHistoryFiles.Remove(files[i]);
                            removed++;
                        }
                    }
                    catch (Exception ex) { Log.Warn("pin history prune skip: " + ex.GetType().Name); }
                }
                if (removed > 0) Log.Info("pin history: pruned expired files count=" + removed + " retention=" + (_cfg != null ? _cfg.PinHistoryRetention : ""));
            }
            catch (Exception ex) { Log.Exception("pin history prune", ex); }
        }

        private string[] ListScreenshotHistoryFiles()
        {
            try
            {
                string dir = GetPinHistoryDir();
                if (Directory.Exists(dir)) return Directory.GetFiles(dir, "DSH_PinHistory_*.png", SearchOption.TopDirectoryOnly);
            }
            catch (Exception ex) { Log.Exception("pin history list", ex); }
            return new string[0];
        }

        internal List<PinHistoryEntry> GetRecallCandidates()
        {
            string dir = GetPinHistoryDir();
            for (int i = _closedHistory.Count - 1; i >= 0; i--)
            {
                PinHistoryEntry cached = _closedHistory[i];
                if (IsRecallableHistoryFile(cached.HistoryPath, dir)) continue;
                _closedHistory.RemoveAt(i);
                if (!string.IsNullOrEmpty(cached.HistoryPath)) _consumedHistoryFiles.Remove(cached.HistoryPath);
                Log.Info("pin: dropped cached history without a file in the current history folder: " + (Path.GetFileName(cached.HistoryPath ?? "") ?? ""));
            }
            var entries = new List<PinHistoryEntry>(_closedHistory);
            foreach (string file in ListScreenshotHistoryFiles())
            {
                // Open pins and cached closed pins already own their copy of the image.
                if (!_consumedHistoryFiles.Contains(file)) entries.Add(new PinHistoryEntry(file));
            }
            entries.Sort((a, b) => string.CompareOrdinal(b.SortName, a.SortName));
            return entries;
        }

        private static bool IsRecallableHistoryFile(string path, string directory)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                if (!File.Exists(path)) return false;
                string fullPath = Path.GetFullPath(path);
                string root = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                return fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static BitmapSource LoadScreenshotHistoryImage(string path)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    if (bmp.PixelWidth > 0 && bmp.PixelHeight > 0) return bmp;
                }
            }
            catch (Exception ex) { Log.Warn("pin history: cannot load " + Path.GetFileName(path) + " (" + ex.GetType().Name + ")"); }
            return null;
        }

        public void MarkHistoryFileConsumed(string path)
        {
            if (!string.IsNullOrEmpty(path)) _consumedHistoryFiles.Add(path);
        }

        private static string NewHistoryFileName()
        {
            return "DSH_PinHistory_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff") + ".png";
        }

        /// <summary>Auto-save a successful screenshot PNG into the persistent pin-history folder.</summary>
        public string SaveScreenshotHistory(BitmapSource image, string action)
        {
            if (image == null) return "";
            try
            {
                PruneScreenshotHistory();
                string dir = GetPinHistoryDir();
                Directory.CreateDirectory(dir);
                string path = ScreenCaptureService.UniquePath(dir, NewHistoryFileName());
                string err;
                if (!ScreenCaptureService.SavePng(image, path, out err))
                {
                    Log.Warn("pin history: save failed action=" + (action ?? "") + " error=" + (err ?? ""));
                    return "";
                }
                _lastHistorySavedPath = path;
                Log.Info("pin history: saved action=" + (action ?? "") + " file=" + Path.GetFileName(path) + " w=" + image.PixelWidth + " h=" + image.PixelHeight);
                return path;
            }
            catch (Exception ex) { Log.Exception("pin history save", ex); return ""; }
        }

        private void RestoreNextPin()
        {
            PruneScreenshotHistory();
            foreach (PinHistoryEntry entry in GetRecallCandidates())
            {
                if (entry.Image != null)
                {
                    RestoreClosedPin(entry);
                    return;
                }
                string file = entry.HistoryPath;
                BitmapSource img = LoadScreenshotHistoryImage(file);
                if (img == null) { _consumedHistoryFiles.Add(file); continue; }
                PinWindow pin = PinCenteredAtCursor(img, "history");
                if (pin == null) return;
                pin.HistoryFilePath = file;
                _consumedHistoryFiles.Add(file);
                _lastAction = "pin-history-file"; _lastError = "";
                Log.Info("pin: restored screenshot history file=" + Path.GetFileName(file) + " id=" + pin.Id + " w=" + img.PixelWidth + " h=" + img.PixelHeight);
                return;
            }
            PinFromClipboard();
        }

        public void ClosePin(PinWindow pin)
        {
            if (pin == null) return;
            try { pin.Close(); } catch (Exception ex) { Log.Exception("pin close", ex); }
        }

        public void CloseAllPins()
        {
            PinWindow[] copy = _pins.ToArray();
            _allHidden = false;
            _selectedPin = null;
            bool previousSuppress = _suppressHistory;
            _suppressHistory = true;
            try
            {
                for (int i = 0; i < copy.Length; i++)
                {
                    try { copy[i].Close(); } catch { }
                }
            }
            finally { _suppressHistory = previousSuppress; }
            _pins.Clear();
            _closedHistory.Clear();
            _consumedHistoryFiles.Clear();
        }

        // ------------------------------------------------------------------
        // hide all / click-through recovery
        // ------------------------------------------------------------------
        public void ToggleHideAllPins()
        {
            if (_pins.Count == 0) return;
            _allHidden = !_allHidden;
            for (int i = 0; i < _pins.Count; i++)
            {
                if (_allHidden) _pins[i].Hide();
                else _pins[i].ShowAgain();
            }
            _lastAction = _allHidden ? "pins-hidden" : "pins-shown";
            Log.Info("pin: all hidden=" + _allHidden + " count=" + _pins.Count);
        }

        public void CancelAllClickThrough()
        {
            bool any = false;
            for (int i = 0; i < _pins.Count; i++)
            {
                if (_pins[i].ClickThrough) { _pins[i].SetClickThrough(false); any = true; }
            }
            _lastAction = "pin-clickthrough-cancelled-all";
            _lastError = "";
            Log.Info("pin: cancel all click-through any=" + any);
        }

        public void ToggleClickThroughAtCursor()
        {
            Native.POINT p;
            if (!Native.GetCursorPos(out p)) { CancelAllClickThrough(); return; }
            ToggleClickThroughAtPoint(p.X, p.Y);
        }

        public void ToggleClickThroughAtPoint(int x, int y)
        {
            for (int i = _pins.Count - 1; i >= 0; i--)
            {
                PinWindow pin = _pins[i];
                if (!pin.ContainsScreenPoint(x, y)) continue;
                pin.SetClickThrough(!pin.ClickThrough);
                _lastAction = pin.ClickThrough ? "pin-clickthrough-on" : "pin-clickthrough-off";
                _lastError = "";
                Log.Info("pin: click-through toggle id=" + pin.Id + " on=" + pin.ClickThrough);
                return;
            }
            CancelAllClickThrough();
        }

        // ------------------------------------------------------------------
        // copy / save (logical image: rotate/flip applied, no UI scale/opacity)
        // ------------------------------------------------------------------
        public void CopyPin(PinWindow pin)
        {
            if (pin == null) return;
            BitmapSource img = pin.LogicalImage;
            bool ok = ScreenCaptureService.SetClipboardImage(img);
            _lastAction = ok ? "pin-copy" : "pin-copy-failed";
            _lastError = ok ? "" : "clipboard";
            if (ok) { _lastCopiedW = img.PixelWidth; _lastCopiedH = img.PixelHeight; }
            Log.Info("pin: copy id=" + pin.Id + " ok=" + ok + " w=" + img.PixelWidth + " h=" + img.PixelHeight);
            if (!ok && _notify != null) _notify("DSH " + UiText.T("pinImage"), UiText.T("copyFailed"));
        }

        public void SavePin(PinWindow pin)
        {
            if (pin == null) return;
            try
            {
                SaveFileDialog dlg = new SaveFileDialog();
                dlg.Title = UiText.T("saveImage");
                dlg.Filter = "PNG (*.png)|*.png";
                dlg.DefaultExt = ".png";
                dlg.AddExtension = true;
                dlg.FileName = "DSH_Pin_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".png";
                try { string dir = GetPinHistoryDir(); Directory.CreateDirectory(dir); dlg.InitialDirectory = dir; } catch { }
                if (dlg.ShowDialog(pin) == true) SavePinTo(pin, dlg.FileName);
            }
            catch (Exception ex) { Log.Exception("pin save dialog", ex); }
        }

        public bool SavePinTo(PinWindow pin, string path)
        {
            if (pin == null || string.IsNullOrEmpty(path)) return false;
            BitmapSource img = pin.LogicalImage;
            string err;
            bool ok = ScreenCaptureService.SavePng(img, path, out err);
            if (ok)
            {
                _lastAction = "pin-save"; _lastError = "";
                _lastSavedPath = path; _lastSavedW = img.PixelWidth; _lastSavedH = img.PixelHeight;
                try { _lastSavedBytes = new FileInfo(path).Length; } catch { _lastSavedBytes = 0; }
                Log.Info("pin: save ok id=" + pin.Id + " w=" + img.PixelWidth + " h=" + img.PixelHeight + " bytes=" + _lastSavedBytes);
            }
            else
            {
                _lastAction = "pin-save-failed"; _lastError = err ?? "save-failed";
                Log.Warn("pin: save failed " + (err ?? ""));
            }
            return ok;
        }

        // ------------------------------------------------------------------
        // dev state and hooks
        // ------------------------------------------------------------------
        public PinWindow PinByIndex(int index)
        {
            if (index < 0 || index >= _pins.Count) return null;
            return _pins[index];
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
            d["historyCount"] = _closedHistory.Count;
            d["selectedId"] = _selectedPin != null ? _selectedPin.Id : 0;
            try
            {
                string[] hfiles = ListScreenshotHistoryFiles();
                int unconsumed = 0;
                for (int i = 0; i < hfiles.Length; i++) if (!_consumedHistoryFiles.Contains(hfiles[i])) unconsumed++;
                d["historyDir"] = GetPinHistoryDir();
                d["historyFileCount"] = hfiles.Length;
                d["historyUnconsumed"] = unconsumed;
                d["lastHistorySavedPath"] = _lastHistorySavedPath;
                d["pinHistoryRetention"] = _cfg != null ? _cfg.PinHistoryRetention : "";
            }
            catch { }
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

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _pinHotkey.Dispose(); } catch { }
            try { _clickThroughHotkey.Dispose(); } catch { }
            CloseAllPins();
            Log.Info("pin manager disposed");
        }
    }
}
