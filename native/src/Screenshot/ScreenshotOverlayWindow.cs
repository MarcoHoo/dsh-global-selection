using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    internal sealed partial class ScreenshotOverlayWindow : Window, IRecordingEditor
    {
        public event Action CopyRequested;
        public event Action PinRequested;
        public event Action SaveRequested;
        public event Action CancelRequested;

        private readonly BitmapSource _snapshot;
        private readonly Native.RECT _bounds;
        private readonly Palette _p;
        private readonly bool _autoCopy;
        private readonly double _dpiScale;
        private readonly Grid _root = new Grid();

        private bool _hasSelection;
        private bool _closing;

        private Int32Rect _selection;

        public ScreenshotOverlayWindow(BitmapSource snapshot, Native.RECT bounds, Palette palette, bool autoCopy,
            int initialStrokeWidth = DefaultWidthPx, double initialTextFontSizePx = DefaultTextFontSizePx,
            string initialTextFontFamily = null, RecordingQuality initialRecordingQuality = SettingDefaults.DefaultRecordingQuality,
            bool startInVideoMode = false)
        {
            _videoMode = startInVideoMode;
            _recordOptions = new RecordingOptions(initialRecordingQuality);
            _snapshot = snapshot;
            _bounds = bounds;
            _p = palette;
            _autoCopy = autoCopy;
            _strokeWidth = initialStrokeWidth < MinWidthPx ? MinWidthPx : (initialStrokeWidth > MaxWidthPx ? MaxWidthPx : initialStrokeWidth);
            _initialTextFontSizePx = Math.Max(MinFontPx, Math.Min(MaxFontPx, initialTextFontSizePx));
            _textFontSizePx = _initialTextFontSizePx;
            _dpiScale = 1.0;
            try
            {
                Native.RECT work, mon; uint dpi;
                if (Native.TryGetWorkArea(new Native.POINT(bounds.Left + 1, bounds.Top + 1), out work, out mon, out dpi) && dpi >= 48) _dpiScale = dpi / 96.0;
            }
            catch { }

            Title = "DSH " + UiText.T("groupScreenshot");
            WindowStyle = WindowStyle.None;
            // The frozen desktop already covers the whole HWND. Keep the dimming
            // inside WPF so a dual-4K drag never needs a layered window.
            AllowsTransparency = false;
            Background = Brushes.Black;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = Ui.Font;
            Cursor = Cursors.Cross;
            Left = bounds.Left / _dpiScale;
            Top = bounds.Top / _dpiScale;
            Width = bounds.Width / _dpiScale;
            Height = bounds.Height / _dpiScale;

            _initialTextFontFamily = initialTextFontFamily;
            BuildVisualTree();
            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            SizeChanged += delegate { OnRootSizeChanged(); };
            PreviewKeyDown += OnPreviewKeyDown;
            PreviewMouseWheel += OnPreviewMouseWheel;
            Closed += delegate { _closing = true; CancelSelectionFrame(); _textEditing = false; };
        }

        // ------------------------------------------------------------------
        // public state (also used by the controller/dev hooks)
        // ------------------------------------------------------------------
        public IntPtr Hwnd { get { try { return new WindowInteropHelper(this).Handle; } catch { return IntPtr.Zero; } } }
        public bool HasSelection { get { return _hasSelection; } }
        public bool IsDragging { get { return _drag.Kind != Gesture.None; } }
        public Int32Rect SelectionPx { get { return _selection; } }
        public bool ToolbarVisible { get { return _toolbarStack != null && _toolbarStack.Visibility == Visibility.Visible && _hasSelection; } }
        public bool StylePanelVisible { get { return _stylePanel != null && _stylePanel.Visibility == Visibility.Visible; } }
        public string StatusText { get { return _statusMessage; } }
        public bool StatusIsError { get { return _statusIsError; } }
        public string HintText { get { return _hint != null && _hint.Visibility == Visibility.Visible && _hintText != null ? _hintText.Text : ""; } }
        public string InfoText { get { return _infoChip != null && _infoChip.Visibility == Visibility.Visible && _infoText != null ? _infoText.Text : ""; } }
        public string ToolName { get { return _tool.ToString(); } }
        public int AnnotationCount { get { return _annotations.Count; } }
        public int RedoCount { get { return _history.RedoCount; } }
        public bool CanUndo { get { return _history.CanUndo; } }
        public bool CanRedo { get { return _history.RedoCount > 0; } }
        public int HandleCount { get { return _hasSelection ? 8 : 0; } }
        public double ToolbarWidthDip { get { return _toolbarStack != null && _toolbarStack.ActualWidth > 1 ? _toolbarStack.ActualWidth : 0; } }
        public double ToolbarHeightDip { get { return _toolbarStack != null && _toolbarStack.ActualHeight > 1 ? _toolbarStack.ActualHeight : 0; } }
        public double PxPerDip { get { double w = RootW; return w > 1 ? _snapshot.PixelWidth / w : 1.0; } }

        public string Phase
        {
            get
            {
                switch (_drag.Kind)
                {
                    case Gesture.Select: return "dragging";
                    case Gesture.Resize: return "resizing";
                    case Gesture.Move: return "moving";
                    case Gesture.Annotate: return "drawing";
                }
                return _hasSelection ? "selected" : "idle";
            }
        }

        public List<ScreenshotAnnotation> GetAnnotationsCopy()
        {
            return new List<ScreenshotAnnotation>(_annotations);
        }

        // ------------------------------------------------------------------
        // status, request events and close
        // ------------------------------------------------------------------
        public void SetStatus(string text, bool isError)
        {
            _statusIsError = isError;
            _statusMessage = text ?? "";
            if (_toast == null) return;
            if (_statusMessage.Length == 0) { _toast.Visibility = Visibility.Collapsed; return; }
            _toastText.Text = _statusMessage;
            _toastText.Foreground = isError ? ToastErr : ToastOk;
            _toast.Visibility = Visibility.Visible;
            PositionToast();
        }

        public void ResetStatus()
        {
            _statusIsError = false; _statusMessage = "";
            if (_toast != null) _toast.Visibility = Visibility.Collapsed;
        }

        private void RaiseCopy() { if (!_videoMode && !_closing && _hasSelection && _drag.Kind == Gesture.None) { Action a = CopyRequested; if (a != null) a(); } }
        private void RaisePin() { if (!_videoMode && !_closing && _hasSelection && _drag.Kind == Gesture.None && _selection.Width > 0 && _selection.Height > 0) { Action a = PinRequested; if (a != null) a(); } }
        private void RaiseSave() { if (!_videoMode && !_closing && _hasSelection && _drag.Kind == Gesture.None) { Action a = SaveRequested; if (a != null) a(); } }
        private void RaiseCancel() { if (!_closing && !HandleRecordingCancel()) RequestClose(); }
        private void RequestClose() { Action a = CancelRequested; if (a != null) a(); }

        /// <summary>
        /// Global pin hotkey while the screenshot overlay is open: behave like the pin button
        /// (commit an active text edit first, then pin the current selection).
        /// </summary>
        public bool TryPinFromShortcut()
        {
            if (_closing || _videoMode) return false;
            if (_textEditing) CommitActiveText();
            if (!_hasSelection || _drag.Kind != Gesture.None || _selection.Width <= 0 || _selection.Height <= 0) return false;
            RaisePin();
            return true;
        }

        public void CloseSilently()
        {
            _closing = true;
            CancelSelectionFrame();
            try { _root.ReleaseMouseCapture(); } catch { }
            try { Close(); } catch { }
        }
    }
}
