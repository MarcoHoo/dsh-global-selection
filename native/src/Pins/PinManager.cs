using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    internal sealed partial class PinManager : IDisposable
    {
        private const int MaxPins = 50;

        private readonly HelperConfig _cfg;
        private readonly Action<string, string> _notify;
        private readonly Func<bool> _screenshotActive;
        private readonly Func<bool> _screenshotPinShortcut;
        internal readonly HotkeyBinding PinShortcut;
        internal readonly HotkeyBinding ClickThroughShortcut;
        private readonly List<PinWindow> _pins = new List<PinWindow>();
        private bool _configInitialized;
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

        private bool _suppressHistory;
        private string _lastHistorySavedPath = "";

        public PinManager(HostBridge host, HelperConfig cfg, Action<string, string> notify, Func<bool> screenshotActive, Func<bool> screenshotPinShortcut)
        {
            _cfg = cfg;
            _history = new PinHistoryStore(_files);
            _maintenance.Tick += MaintainHistory;
            _notify = notify;
            _screenshotActive = screenshotActive;
            _screenshotPinShortcut = screenshotPinShortcut;
            PinShortcut = new HotkeyBinding("pinHotkey", c => c.PinHotkey, OnPinHotkey);
            ClickThroughShortcut = new HotkeyBinding("pinClickThroughHotkey", c => c.PinClickThroughHotkey, ToggleClickThroughAtCursor);
        }

        public int Count { get { return _pins.Count; } }
        public bool PinsHidden { get { return _allHidden; } }
        public bool IsPinHotkeyRegistered { get { return PinShortcut.IsRegistered; } }
        public string PinHotkeyError { get { return PinShortcut.LastError; } }
        public bool IsClickThroughHotkeyRegistered { get { return ClickThroughShortcut.IsRegistered; } }
        public string ClickThroughHotkeyError { get { return ClickThroughShortcut.LastError; } }

        // ------------------------------------------------------------------
        // config / hotkeys
        // ------------------------------------------------------------------
        public void ApplyConfig(HelperConfig previous)
        {
            try
            {
                if (_disposed) return;
                bool initial = !_configInitialized || previous == null;
                _configInitialized = true;
                if (!_cfg.ScreenshotEnabled) CloseAllPins();
                else if (previous != null && previous.UiLanguage != _cfg.UiLanguage)
                    foreach (PinWindow pin in _pins) pin.RefreshLanguage();
                if (initial || previous.PinSaveDir != _cfg.PinSaveDir || previous.PinHistoryRetention != _cfg.PinHistoryRetention)
                    MaintainHistory(null, EventArgs.Empty);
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
                if (TryRecoverOffscreenPin()) return;
                // Sample the pointer at keypress, before enumerating or decoding history files.
                Native.RECT work;
                Native.POINT cursor = PinPlacement.Cursor(out work);
                RestoreNextPin(cursor, work);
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
                        BitmapSource img = ClipboardReader.GetImage();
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
            PinWindow pin = PinFittedClipboardImage(img);
            if (pin != null)
            {
                _lastAction = "pin-clipboard"; _lastError = "";
                Log.Info("pin: clipboard pinned id=" + pin.Id + " w=" + img.PixelWidth + " h=" + img.PixelHeight + " scale=" + Math.Round(pin.ScaleFactor, 3));
            }
            return pin != null;
        }

        private PinWindow PinFittedClipboardImage(BitmapSource img)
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
            return PinBitmap(img, position.X, position.Y, sc, "clipboard");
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

        public void OnPinClosed(PinWindow pin)
        {
            if (pin == null) return;
            _pins.Remove(pin);
            if (ReferenceEquals(_selectedPin, pin)) _selectedPin = null;
            if (!_suppressHistory) AddClosedHistory(pin);
            if (_pins.Count == 0) _allHidden = false;
            Log.Info("pin: closed id=" + pin.Id + " remaining=" + _pins.Count);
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
            Observe(_history.Reset(), null, "reset");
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

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _maintenance.Stop();
            _maintenance.Tick -= MaintainHistory;
            CloseAllPins();
            if (!_files.Flush(1800)) Log.Warn("pin history: queue busy at shutdown");
            Log.Info("pin manager disposed");
        }
    }
}
