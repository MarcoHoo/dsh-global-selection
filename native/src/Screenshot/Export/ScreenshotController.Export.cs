using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotController
    {
        private void StoreScreenshotHistory(BitmapSource crop, string action, PinWindow pin = null, byte[] encoded = null)
        {
            if (_pins == null) return;
            try { _pins.SaveScreenshotHistory(crop, action, pin, encoded); }
            catch (Exception ex)
            {
                Log.Warn("queue screenshot history failed: " + ex.GetType().Name);
                if (_notify != null) _notify(UiText.T("pinImage") + " · " + UiText.T("history"), UiText.T("saveError"));
            }
        }

        // ------------------------------------------------------------------
        // output actions
        // ------------------------------------------------------------------
        private BitmapSource CurrentCrop(out string error, bool forPin = false)
        {
            error = "";
            if (_overlay == null || _snapshot == null || !_overlay.HasSelection)
            {
                error = "no selection";
                return null;
            }
            Int32Rect sel = _overlay.SelectionPx;
            List<ScreenshotAnnotation> anns = _overlay.GetAnnotationsCopy();
            if (anns.Count > 0)
            {
                BitmapSource composed = ScreenshotAnnotationRenderer.RenderExport(_snapshot.Image, sel, anns);
                if (composed == null) error = "compose failed";
                return composed;
            }
            BitmapSource crop = ScreenCaptureService.Crop(_snapshot.Image, sel, forPin);
            if (crop == null) error = "empty selection";
            return crop;
        }

        private void OnCopyRequested()
        {
            if (_overlay == null || _busy) return;
            try
            {
                string error;
                var crop = CurrentCrop(out error);
                if (crop == null) { Fail("copy-failed", UiText.T("invalidSelection"), error); return; }
                Export(crop, null);
            }
            catch (Exception ex) { Fail("copy-failed", UiText.Shortcut("clipboardFailed", "Ctrl+S"), ex.GetType().Name); }
        }

        private void OnSaveRequested()
        {
            if (_overlay == null || _busy) return;
            _busy = true;
            bool pending = false;
            try
            {
                string err;
                BitmapSource crop = CurrentCrop(out err);
                if (crop == null) { _lastAction = "save-failed"; _lastError = err; _overlay.SetStatus(UiText.T("invalidSelection"), true); return; }
                string dir = ScreenCaptureService.DefaultScreenshotSaveDir();
                SaveFileDialog dlg = new SaveFileDialog();
                dlg.Title = UiText.T("saveScreenshot");
                dlg.Filter = "PNG (*.png)|*.png";
                dlg.DefaultExt = ".png";
                dlg.AddExtension = true;
                dlg.OverwritePrompt = true;
                dlg.FileName = ScreenCaptureService.BuildFileName(DateTime.Now);
                try { Directory.CreateDirectory(dir); dlg.InitialDirectory = dir; } catch { try { if (Directory.Exists(dir)) dlg.InitialDirectory = dir; } catch { } }
                bool? res = null;
                try { res = dlg.ShowDialog(_overlay); } catch { try { res = dlg.ShowDialog(); } catch { res = null; } }
                if (res != true)
                {
                    _overlay.ActivateAndFocus();
                    return;
                }
                string path = dlg.FileName;
                if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) path += ".png";
                Export(crop, path);
                pending = true;
            }
            catch (Exception ex)
            {
                Log.Exception("screenshot save dialog", ex);
                if (_overlay != null) _overlay.SetStatus(UiText.T("saveError") + " · " + Short(ex.Message), true);
                _lastAction = "save-failed"; _lastError = ex.GetType().Name;
            }
            finally { if (!pending) _busy = false; }
        }


        private void OnPinRequested()
        {
            if (_overlay == null || _busy) return;
            if (_pins == null)
            {
                _overlay.SetStatus(UiText.T("pinFailed"), true);
                return;
            }
            string err;
            BitmapSource crop = CurrentCrop(out err, true);
            if (crop == null) { Fail("pin-failed", UiText.T("invalidSelection"), err); return; }
            Int32Rect sel = _overlay.SelectionPx;
            int screenX = _snapshot.Bounds.Left + sel.X;
            int screenY = _snapshot.Bounds.Top + sel.Y;
            PinWindow pin = _pins.PinBitmap(crop, screenX, screenY, 1.0, "screenshot");
            if (pin == null)
            {
                _overlay.SetStatus(UiText.T("pinFailed"), true);
                return;
            }
            _lastAction = "pin";
            _lastError = "";
            Log.Info("screenshot: pin ok w=" + crop.PixelWidth + " h=" + crop.PixelHeight + " at " + screenX + "," + screenY);
            StoreScreenshotHistory(crop, "pin", pin);
            CloseAfterSuccess();
        }

        /// <summary>Called from the global pin hotkey while this screenshot session is active.</summary>
        public bool TryPinFromShortcut()
        {
            if (_disposed || _overlay == null || _busy || Recording.Active) return false;
            return _overlay.TryPinFromShortcut();
        }

        private readonly ScreenshotExporter _exporter = new ScreenshotExporter();

        private void Export(BitmapSource crop, string path)
        {
            ScreenshotOverlayWindow editor = _overlay;
            bool save = path != null;
            bool copy = !save || _cfg.ScreenshotAutoCopy;
            uint sequence = copy ? ClipboardProtection.Sequence() : 0;
            var image = PinImageService.Freeze(crop);
            var task = _exporter.Encode(image, path);
            editor.SetExporting(true);
            _busy = true;
            ImageFileQueue.Observe(_dispatcher, task, delegate(byte[] png)
            {
                if (_disposed || _overlay != editor) return;
                try
                {
                    bool copied = copy && ClipboardWriter.SetImage(image, png, sequence);
                    if (!save && !copied)
                    {
                        Fail("copy-failed", UiText.Shortcut("clipboardFailed", "Ctrl+S"), "clipboard changed or unavailable");
                        return;
                    }
                    _lastAction = save ? "save" : "copy";
                    _lastError = copy && !copied ? "copy-after-save-failed" : "";
                    _lastAutoCopied = copied;
                    if (save)
                    {
                        _lastSavedPath = path;
                        _lastSavedW = image.PixelWidth;
                        _lastSavedH = image.PixelHeight;
                        _lastSavedBytes = png.Length;
                    }
                    Log.Info("screenshot: " + _lastAction + " ok w=" + image.PixelWidth + " h=" + image.PixelHeight);
                    StoreScreenshotHistory(image, _lastAction, null, png);
                    if (copy && !copied && _notify != null)
                        _notify("DSH " + UiText.T("groupScreenshot"), UiText.T("savedNotCopied"));
                    CloseAfterSuccess();
                }
                finally { FinishExport(editor); }
            }, delegate(Exception ex)
            {
                if (_disposed) return;
                if (_overlay == editor)
                {
                    FinishExport(editor);
                    Fail(save ? "save-failed" : "copy-failed", save ? UiText.T("saveError") :
                        UiText.Shortcut("clipboardFailed", "Ctrl+S"), ex.GetType().Name);
                }
                else if (save && _notify != null)
                    _notify(UiText.T("groupScreenshot"), UiText.T("saveError"));
            });
        }

        private void FinishExport(ScreenshotOverlayWindow editor)
        {
            if (_overlay != editor) return;
            _busy = false;
            editor.SetExporting(false);
        }

        private void Fail(string action, string userMessage, string detail)
        {
            _lastAction = action;
            _lastError = detail ?? "";
            Log.Warn("screenshot: " + action + " " + Short(detail ?? ""));
            if (_overlay != null) _overlay.SetStatus(userMessage, true);
        }

        private static string Short(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace('\r', ' ').Replace('\n', ' ');
            return s.Length <= 180 ? s : s.Substring(0, 180) + "...";
        }
    }
}
