using System;
using System.IO;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal sealed partial class PinManager
    {
        private readonly ImageFileQueue _files = new ImageFileQueue();
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private readonly PinHistoryStore _history;
        private readonly DispatcherTimer _maintenance = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        private int _pendingRecalls;

        public static string DefaultPinHistoryDir()
        {
            return Path.Combine(Log.DataDirectory, SettingDefaults.PinSaveDirFolder);
        }

        private string GetPinHistoryDir()
        {
            string configured = (_cfg.PinSaveDir ?? "").Trim();
            if (configured.Length == 0) return DefaultPinHistoryDir();
            string dir = Path.GetFullPath(Environment.ExpandEnvironmentVariables(configured));
            return dir == Path.GetPathRoot(dir) ? dir : dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private void ConfigureHistory()
        {
            _history.Configure(GetPinHistoryDir(), SettingDefaults.PinHistoryDays(_cfg.PinHistoryRetention));
        }

        private void MaintainHistory(object sender, EventArgs args)
        {
            if (_disposed) return;
            try
            {
                ConfigureHistory();
                Observe(_history.Maintain(), null, "maintenance");
                _maintenance.Stop();
                if (_history.Current.Days > 0) _maintenance.Start();
            }
            catch (Exception ex) { HistoryError("maintenance", ex); }
        }

        private void HistoryError(string action, Exception ex)
        {
            _lastError = "pin-history-" + action + "-failed";
            Log.Warn("pin history " + action + " failed: " + ex.GetType().Name);
            if (_disposed || _notify == null || action == "maintenance") return;
            string label = UiText.T("pinImage") + " · " + UiText.T("history");
            string message = action == "recall" ? UiText.T("pinFailed") : UiText.T("saveError");
            _notify(label, message + " · " + ex.GetType().Name);
        }

        private void Observe<T>(Task<T> task, Action<T> completed, string action)
        {
            ImageFileQueue.Observe(_dispatcher, task, delegate(T value) {
                if (!_disposed && completed != null) completed(value);
            }, ex => HistoryError(action, ex));
        }

        public Task<string> SaveScreenshotHistory(BitmapSource image, string action, PinWindow pin = null, byte[] encoded = null)
        {
            ConfigureHistory();
            var ticket = pin != null ? new PinHistoryTicket() : null;
            if (pin != null) pin.HistoryTicket = ticket;
            var operation = _history.Save(image, ticket, encoded);
            Observe(operation, path => {
                _lastHistorySavedPath = path;
                if (_lastError == "pin-history-save-failed") _lastError = "";
                Log.Info("pin history: saved action=" + action);
            }, "save");
            return operation;
        }

        private void AddClosedHistory(PinWindow pin)
        {
            if (pin.LogicalImage == null || _disposed) return;
            try
            {
                ConfigureHistory();
                if (pin.HistoryTicket == null)
                    SaveScreenshotHistory(pin.LogicalImage, "closed-pin", pin);
                Observe(_history.Close(pin.HistoryTicket, pin.LogicalImage, pin.PinOpacity, pin.PinSource), null, "close");
            }
            catch (Exception ex) { HistoryError("close", ex); }
        }

        internal void RestoreNextPin(Native.POINT cursor, Native.RECT work)
        {
            if (_disposed || _pendingRecalls >= MaxPins) return;
            ConfigureHistory();
            var cache = _history.Current;
            _pendingRecalls++;
            ImageFileQueue.Observe(_dispatcher, _history.Take(), delegate(PinHistoryEntry entry) {
                _pendingRecalls--;
                if (_disposed) return;
                if (cache != _history.Current || !_cfg.ScreenshotEnabled || (_screenshotActive != null && _screenshotActive()))
                {
                    if (entry != null) Observe(_history.Release(entry.HistoryPath), null, "release");
                    return;
                }
                if (entry == null) { PinFromClipboard(); return; }
                var image = entry.Image;
                var pos = PinPlacement.Centered(cursor, work, image.PixelWidth, image.PixelHeight);
                PinWindow pin = PinBitmap(image, pos.X, pos.Y, 1.0, entry.Source ?? "history");
                if (pin == null) { Observe(_history.Release(entry.HistoryPath), null, "release"); return; }
                pin.HistoryFilePath = entry.HistoryPath;
                if (entry.Opacity > 0) pin.RestoreOpacity(entry.Opacity);
                _lastAction = entry.Source != null ? "pin-history" : "pin-history-file";
                _lastError = "";
            }, delegate(Exception ex) {
                _pendingRecalls--;
                HistoryError("recall", ex);
            });
        }
    }
}
