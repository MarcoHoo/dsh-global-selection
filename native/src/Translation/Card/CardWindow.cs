using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal sealed partial class CardWindow : Window
    {
        private const int TranslationTimeoutSeconds = 120;

        private readonly CardView _view;
        private readonly HostBridge _host;
        private readonly DispatcherTimer _timeoutTimer;
        private Palette _palette;
        private HelperConfig _config;
        private IntPtr _hwnd;
        private Native.POINT _anchor;

        private readonly TranslationSession _session = new TranslationSession();
        private DispatcherOperation _pendingFrame;

        private bool _open;
        private bool _silentClose;
        private bool _placed;
        private bool _flipY;
        private bool _freeLayout;   // user moved/resized the card; anchor placement is suspended
        private bool _moving;
        private bool _resizing;
        private bool _resetting;
        private DispatcherTimer _resetTimer;
        private double _resizeMaxWidth = 1200;
        private double _resizeMaxHeight = 1200;

        // User geometry survives between cards during this helper session: the next
        // translation opens where the user left the previous card (and with its size
        // if they resized it). Double-clicking the header forgets both and restores
        // automatic placement/size. Physical outer-window pixels, including shadow.
        private static bool _savedHasPosition;
        private static bool _savedHasSize;
        private static int _savedLeft;
        private static int _savedTop;
        private static int _savedWidth;
        private static int _savedHeight;
        // User-chosen source text-box height (DIP) survives between cards in this
        // helper session, like the position/size above. NaN means automatic.
        private static double _savedSourceHeight = double.NaN;

        // Last target picked from the card dropdown in this helper session. Null
        // means "no explicit choice yet" so the plugin setting (targetLanguage)
        // supplies the initial selection; picking 自动判断 stores "auto".
        private static string _lastTargetChoice;

        /// <summary>Raised after the window has closed (for any reason).</summary>
        public event Action<CardWindow> CardClosed;

        public CardView View { get { return _view; } }
        public IntPtr Hwnd { get { return _hwnd; } }
        public bool IsOpen { get { return _open; } }
        public bool HasActiveRequest { get { return _session.Active; } }
        public string CurrentRequestId { get { return _session.Id; } }
        public long ExStyle
        {
            get
            {
                try { return _hwnd != IntPtr.Zero ? Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64() : 0; }
                catch { return 0; }
            }
        }

        public CardWindow(Palette palette, HelperConfig cfg, HostBridge host)
        {
            _palette = palette;
            _config = cfg;
            _host = host;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = true;
            Width = CardView.WindowWidth;
            SizeToContent = SizeToContent.Height;
            MaxHeight = CardView.ShadowMargin * 2 + 520;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = Ui.Font;

            _view = new CardView(palette, cfg.ShowSource);
            Content = _view;

            _view.CloseRequested += delegate { CloseByUser(); };
            _view.StopRequested += delegate { Stop(); };
            _view.RetryRequested += delegate { Retry(); };
            _view.CopyRequested += delegate { DoCopy(); };
            _view.DragRequested += delegate { OnHeaderDragRequested(); };
            _view.ResetLayoutRequested += delegate { ResetLayout(); };
            _view.TargetLanguageChanged += delegate(string code) { OnTargetLanguageChanged(code); };
            _view.HistoryEntrySelected += delegate(HistoryEntry entry) { OpenHistoryEntry(entry); };
            _view.HistoryEntryDeleted += delegate(string id) { OnHistoryEntryDeleted(id); };
            _view.ResizeGrip.DragStarted += OnResizeStarted;
            _view.ResizeGrip.DragDelta += OnResizeDelta;
            _view.ResizeGrip.DragCompleted += OnResizeCompleted;
            _view.SourceResizeStarted += delegate { _view.CloseLanguageMenu(); };
            _view.SourceResizeCompleted += OnSourceResizeCompleted;
            _view.SourceHeightReset += OnSourceHeightReset;

            SourceInitialized += OnSourceInitialized;
            SizeChanged += delegate
            {
                if (!_open || !IsVisible || _resizing || _moving || _resetting) return;
                Reposition();
                // Inside SizeChanged the HWND may not reflect the new auto height
                // yet (GetWindowRect still returns the previous one). Re-run once
                // the update has settled so flipped cards that grow upward above a
                // bottom anchor are placed with their final height.
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_open && IsVisible && !_resizing && !_moving && !_resetting) Reposition();
                }), DispatcherPriority.Loaded);
            };
            DpiChanged += delegate
            {
                if (_open && IsVisible && !_moving && !_resizing && !_resetting) Dispatcher.BeginInvoke(new Action(Reposition), DispatcherPriority.Loaded);
            };
            PreviewKeyDown += OnPreviewKeyDown;
            Closing += OnClosing;
            Closed += OnClosed;

            _timeoutTimer = new DispatcherTimer();
            _timeoutTimer.Interval = TimeSpan.FromSeconds(TranslationTimeoutSeconds);
            _timeoutTimer.Tick += delegate
            {
                _timeoutTimer.Stop();
                if (!_session.Active) return;
                Log.Warn("translation timed out after " + TranslationTimeoutSeconds + "s");

                CancelRequest(TranslationState.Failed);

                _view.ApplyError(null, "timeout");
            };

            // Reset shrinks the card in place; moving it back to the anchor waits
            // briefly so the mouse-up of the reset double-click is processed while
            // the window is still under the pointer. Moving synchronously on
            // mouse-down made the global hook see an "outside" click and close the
            // card instead of resetting it.
            _resetTimer = new DispatcherTimer();
            _resetTimer.Interval = TimeSpan.FromMilliseconds(160);
            _resetTimer.Tick += delegate
            {
                _resetTimer.Stop();
                _resetting = false;
                if (_open && IsVisible) Reposition();
            };
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            try
            {
                long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
                ex |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                ex &= ~Native.WS_EX_APPWINDOW;
                Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
            }
            catch (Exception ex) { Log.Exception("card exstyle", ex); }
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (_view.LanguageMenuOpen) _view.CloseLanguageMenu();
                else CloseByUser();
            }
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            try { _timeoutTimer.Stop(); } catch { }
            try { _resetTimer.Stop(); } catch { }
            _view.CloseLanguageMenu();

            if (_silentClose) _session.End(TranslationState.Stopped);
            else CancelRequest(TranslationState.Stopped);
            DiscardFrame();

        }

        private void OnClosed(object sender, EventArgs e)
        {
            _open = false;
            Action<CardWindow> h = CardClosed;
            if (h != null) h(this);
        }

        private void OpenWindow(Native.POINT anchorPx)
        {
            _anchor = anchorPx;
            _placed = false;
            _open = true;
            _moving = false;
            _resizing = false;
            _resetting = false;
            _freeLayout = false;
            try { _resetTimer.Stop(); } catch { }

            Native.RECT work, mon;
            uint dpi = 144;
            Native.TryGetWorkArea(anchorPx, out work, out mon, out dpi);
            double s = dpi / 96.0;

            bool restorePosition = _savedHasPosition;
            bool restoreSize = _savedHasSize;
            if (restoreSize)
            {
                Native.POINT refPt = restorePosition
                    ? new Native.POINT { X = _savedLeft + Math.Max(1, _savedWidth) / 2, Y = _savedTop + Math.Max(1, _savedHeight) / 2 }
                    : anchorPx;
                Native.RECT savedWork, savedMon;
                uint savedDpi = dpi;
                Native.TryGetWorkArea(refPt, out savedWork, out savedMon, out savedDpi);
                double ss = savedDpi >= 96 ? savedDpi / 96.0 : s;
                int minW = (int)Math.Round(CardView.MinWindowWidth * ss);
                int minH = (int)Math.Round(CardView.MinWindowHeight * ss);
                int maxW = Math.Max(minW, savedWork.Width - (int)Math.Round(8 * ss));
                int maxH = Math.Max(minH, savedWork.Height - (int)Math.Round(8 * ss));
                int tw = Math.Min(Math.Max(_savedWidth, minW), maxW);
                int th = Math.Min(Math.Max(_savedHeight, minH), maxH);
                MaxWidth = double.PositiveInfinity;
                MaxHeight = double.PositiveInfinity;
                MinWidth = CardView.MinWindowWidth;
                MinHeight = CardView.MinWindowHeight;
                SizeToContent = SizeToContent.Manual;
                Width = tw / ss;
                Height = th / ss;
            }
            if (restorePosition)
            {
                Native.POINT refPt = new Native.POINT
                {
                    X = _savedLeft + Math.Max(1, _savedWidth) / 2,
                    Y = _savedTop + Math.Max(1, _savedHeight) / 2
                };
                Native.RECT savedWork, savedMon;
                uint savedDpi = dpi;
                Native.TryGetWorkArea(refPt, out savedWork, out savedMon, out savedDpi);
                double ss = savedDpi >= 96 ? savedDpi / 96.0 : s;
                _freeLayout = true;
                try
                {
                    Left = _savedLeft / ss;
                    Top = _savedTop / ss;
                }
                catch { }
            }
            else
            {
                try
                {
                    Left = anchorPx.X / s - 26 - CardView.ShadowMargin;
                    Top = anchorPx.Y / s + 18 - CardView.ShadowMargin;
                }
                catch { }
            }

            Show();
            UpdateLayout();
            // A remembered source height may not fit a restored manual window
            // size in this session; clamp it so the translation body stays usable.
            if (_view.ClampSourceHeight()) UpdateLayout();
            if (_freeLayout) PlaceSavedPosition();
            else Reposition();
            try { Activate(); } catch { }
            try
            {
                if (!IsActive && _hwnd != IntPtr.Zero) Native.SetForegroundWindow(_hwnd);
            }
            catch { }
            Reposition();
            try
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_open && IsVisible && !_resizing && !_moving && !_resetting) Reposition();
                }), DispatcherPriority.Loaded);
            }
            catch { }
        }

        private void DoCopy()
        {
            string t = _view.ResultText;
            if (string.IsNullOrEmpty(t)) return;
            bool ok = ClipboardWriter.SetText(t);
            _view.ShowCopyFeedback(ok);
            Log.Info("copy-result ok=" + ok + " chars=" + t.Length);
        }

        public void CloseByUser()
        {
            if (!_open) return;
            Close();
        }

        public void CloseSilently()
        {
            _silentClose = true;
            try { if (IsVisible) Close(); } catch { }
        }

        public static void ResetSessionTarget() { _lastTargetChoice = null; }

        public void ApplyConfig(HelperConfig cfg)
        {
            _config = cfg;
            _view.SetShowSource(cfg.ShowSource);
            Palette p = Theme.Resolve(cfg.Appearance);
            if (!ReferenceEquals(p, _palette))
            {
                _palette = p;
                _view.ApplyPalette(p);
                if (_open) Dispatcher.BeginInvoke(new Action(Reposition), DispatcherPriority.Loaded);
            }
        }
    }
}
