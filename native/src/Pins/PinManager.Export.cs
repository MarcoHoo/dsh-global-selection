using System;
using System.IO;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace DshScreenKit
{
    internal sealed partial class PinManager
    {
        public void CopyPin(PinWindow pin)
        {
            if (pin == null) return;
            var image = PinImageService.Freeze(pin.LogicalImage);
            uint sequence = ClipboardProtection.Sequence();
            var task = _files.Run(() => ScreenCaptureService.EncodePng(image), PinImageService.Size(image));
            ImageFileQueue.Observe(_dispatcher, task, png => {
                if (!_disposed) CopyResult(image, ClipboardWriter.SetImage(image, png, sequence));
            }, delegate { if (!_disposed) CopyResult(image, false); });
        }

        private void CopyResult(BitmapSource image, bool ok)
        {
            _lastAction = ok ? "pin-copy" : "pin-copy-failed";
            _lastError = ok ? "" : "clipboard";
            if (ok) { _lastCopiedW = image.PixelWidth; _lastCopiedH = image.PixelHeight; }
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
                try { dlg.InitialDirectory = GetPinHistoryDir(); } catch { }
                if (dlg.ShowDialog(pin) == true) SavePinTo(pin, dlg.FileName);
            }
            catch (Exception ex) { Log.Exception("pin save dialog", ex); }
        }

        public void SavePinTo(PinWindow pin, string path)
        {
            if (pin == null || string.IsNullOrEmpty(path)) return;
            BitmapSource image = PinImageService.Freeze(pin.LogicalImage);
            var task = _files.Run(delegate {
                string error;
                if (!ScreenCaptureService.SavePng(image, path, out error)) throw new IOException(error);
                return new FileInfo(path).Length;
            }, PinImageService.Size(image));
            ImageFileQueue.Observe(_dispatcher, task, delegate(long length) {
                if (_disposed) return;
                _lastAction = "pin-save";
                _lastError = "";
                _lastSavedPath = path;
                _lastSavedW = image.PixelWidth;
                _lastSavedH = image.PixelHeight;
                _lastSavedBytes = length;
            }, delegate(Exception ex) {
                _lastAction = "pin-save-failed";
                _lastError = ex.GetType().Name;
                Log.Warn("pin save failed: " + _lastError);
                if (!_disposed && _notify != null) _notify(UiText.T("pinImage"), UiText.T("saveError"));
            });
        }
    }
}
