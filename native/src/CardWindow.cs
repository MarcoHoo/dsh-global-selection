// CardWindow.cs - topmost activatable translation card host. Owns request ids,
// the 120s watchdog and the cancel/retry/stop/copy actions.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DshGlobalSelection
{
    internal sealed class CardWindow : Window
    {
        private const int TranslationTimeoutSeconds = 120;

        private readonly CardView _view;
        private readonly HostBridge _host;
        private readonly DispatcherTimer _timeoutTimer;
        private Palette _palette;
        private HelperConfig _config;
        private IntPtr _hwnd;
        private Native.POINT _anchor;
        private string _sourceText = "";
        private string _requestId = "";
        private bool _active;       // a request is in flight (thinking / translating)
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
        private string _targetLanguage = "auto";
        private string _historyId = "";

        /// <summary>Raised after the window has closed (for any reason).</summary>
        public event Action<CardWindow> CardClosed;

        public CardView View { get { return _view; } }
        public IntPtr Hwnd { get { return _hwnd; } }
        public bool IsOpen { get { return _open; } }
        public bool HasActiveRequest { get { return _active; } }
        public string CurrentRequestId { get { return _requestId; } }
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
                if (!_active) return;
                Log.Warn("translation timed out after " + TranslationTimeoutSeconds + "s");
                _active = false;
                try { _host.SendCancel(_requestId); } catch { }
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
            if (_active)
            {
                _active = false;
                if (!_silentClose)
                {
                    try { _host.SendCancel(_requestId); } catch { }
                }
            }
        }

        private void OnClosed(object sender, EventArgs e)
        {
            _open = false;
            Action<CardWindow> h = CardClosed;
            if (h != null) h(this);
        }

        private static string NewId()
        {
            return Guid.NewGuid().ToString("N");
        }

        // ------------------------------------------------------------------
        // open / actions
        // ------------------------------------------------------------------
        public void OpenForSelection(string text, Native.POINT anchorPx)
        {
            _sourceText = text ?? "";
            _active = false;
            _requestId = "";
            _view.SetShowSource(_config.ShowSource);
            _view.SetSource(_sourceText);
            _view.SetSourceHeight(_savedSourceHeight);
            string initialTarget = _lastTargetChoice ?? _config.TargetLanguage;
            if (!CardView.IsTargetLanguage(initialTarget)) initialTarget = _config.TargetLanguage;
            if (!CardView.IsTargetLanguage(initialTarget)) initialTarget = "auto";
            _targetLanguage = initialTarget;
            _historyId = "";
            _view.RefreshHistory("");
            _view.SetTargetChoice(_targetLanguage);
            _view.ShowLoading();
            OpenWindow(anchorPx);
            StartNewRequest();
        }

        /// <summary>
        /// Open the card directly for the History toolbar action, without a
        /// selection or a translation request. Shows the most recent saved
        /// translation, or the empty-history hint when there is none.
        /// </summary>
        public void OpenHistory(Native.POINT anchorPx)
        {
            _active = false;
            _requestId = "";
            _view.SetShowSource(_config.ShowSource);
            List<HistoryEntry> entries = HistoryStore.All();
            if (entries.Count > 0)
            {
                HistoryEntry latest = entries[0];
                _historyId = latest.Id;
                _sourceText = latest.Source ?? "";
                _targetLanguage = CardView.IsTargetLanguage(latest.TargetChoice) ? latest.TargetChoice : "auto";
                _view.SetSource(_sourceText);
                _view.SetSourceHeight(_savedSourceHeight);
                _view.SetTargetChoice(_targetLanguage);
                _view.ShowHistory(latest, _targetLanguage);
                _view.RefreshHistory(_historyId);
                OpenWindow(anchorPx);
                Log.Info("opening history card anchor=" + anchorPx.X + "," + anchorPx.Y + " entries=" + entries.Count
                    + " latest=" + (latest.Id.Length > 8 ? latest.Id.Substring(0, 8) : latest.Id)
                    + " chars=" + _sourceText.Length + " targetChoice=" + _targetLanguage);
            }
            else
            {
                _historyId = "";
                _sourceText = "";
                string initialTarget = _lastTargetChoice ?? _config.TargetLanguage;
                _targetLanguage = CardView.IsTargetLanguage(initialTarget) ? initialTarget : "auto";
                _view.SetSource("");
                _view.SetSourceHeight(_savedSourceHeight);
                _view.SetTargetChoice(_targetLanguage);
                _view.ShowHistoryEmpty();
                _view.RefreshHistory("");
                OpenWindow(anchorPx);
                Log.Info("opening history card anchor=" + anchorPx.X + "," + anchorPx.Y + " entries=0");
            }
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

        private void StartNewRequest()
        {
            _requestId = NewId();
            _active = true;
            _timeoutTimer.Stop();
            _timeoutTimer.Start();
            _host.SendTranslate(_requestId, _sourceText, _targetLanguage);
            Log.Info("translate requested id=" + _requestId.Substring(0, 8) + " chars=" + _sourceText.Length + " targetChoice=" + _targetLanguage);
        }

        private void OnTargetLanguageChanged(string code)
        {
            if (!_open || !CardView.IsTargetLanguage(code)) return;
            // The same auto choice can resolve to a different language on an older result.
            _targetLanguage = code;
            _lastTargetChoice = code;
            Log.Info("target language selected: " + code);
            if (string.IsNullOrEmpty(_sourceText))
            {
                // History card opened with an empty history: there is nothing to
                // translate yet. Keep the dropdown label/choice for the next card.
                return;
            }
            string old = _requestId;
            _active = false;
            _timeoutTimer.Stop();
            if (old.Length > 0)
            {
                try { _host.SendCancel(old); } catch { }
            }
            _view.ShowLoading();
            StartNewRequest();
            Reposition();
        }

        private void OpenHistoryEntry(HistoryEntry entry)
        {
            if (!_open || entry == null) return;
            string old = _requestId;
            bool hadActive = _active;
            _active = false;
            _timeoutTimer.Stop();
            if (old.Length > 0)
            {
                try { _host.SendCancel(old); } catch { }
            }
            _historyId = entry.Id;
            _sourceText = entry.Source ?? "";
            _targetLanguage = CardView.IsTargetLanguage(entry.TargetChoice) ? entry.TargetChoice : "auto";
            _view.SetSource(_sourceText);
            _view.SetTargetChoice(_targetLanguage);
            _view.ShowHistory(entry, _targetLanguage);
            Reposition();
            Log.Info("history opened id=" + (entry.Id.Length > 8 ? entry.Id.Substring(0, 8) : entry.Id)
                + " chars=" + _sourceText.Length + " targetChoice=" + _targetLanguage + (hadActive ? " cancelled=1" : ""));
        }

        /// <summary>
        /// A single history row was deleted with its hover trash button. If it was
        /// not the selected entry the displayed translation stays as is; if it was
        /// selected, show the next available entry or the empty-history view.
        /// </summary>
        private void OnHistoryEntryDeleted(string id)
        {
            if (string.IsNullOrEmpty(id) || !_open) return;
            if (!string.Equals(id, _historyId, StringComparison.Ordinal)) return;
            List<HistoryEntry> entries = HistoryStore.All();
            if (entries.Count > 0)
            {
                HistoryEntry next = entries[0];
                _view.RefreshHistory(next.Id);
                OpenHistoryEntry(next);
                return;
            }
            _historyId = "";
            _sourceText = "";
            _requestId = "";
            _active = false;
            _timeoutTimer.Stop();
            _view.SetSource("");
            _view.ShowHistoryEmpty();
            _view.RefreshHistory("");
            Reposition();
            Log.Info("history deleted: selected entry removed; history empty");
        }

        public void Retry()
        {
            if (!_open || string.IsNullOrEmpty(_sourceText)) return;
            string old = _requestId;
            _active = false;
            _timeoutTimer.Stop();
            if (old.Length > 0)
            {
                try { _host.SendCancel(old); } catch { }
            }
            _view.ShowLoading();
            StartNewRequest();
            Reposition();
        }

        public void Stop()
        {
            if (!_open) return;
            if (_view.State != CardView.CardState.Loading && _view.State != CardView.CardState.Streaming) return;
            bool wasActive = _active;
            _active = false;
            _timeoutTimer.Stop();
            if (wasActive)
            {
                try { _host.SendCancel(_requestId); } catch { }
                Log.Info("translation stopped by user id=" + _requestId.Substring(0, 8));
            }
            _view.ShowStopped();
            Reposition();
        }

        private void DoCopy()
        {
            string t = _view.ResultText;
            if (string.IsNullOrEmpty(t)) return;
            bool ok = ClipboardService.SetText(t);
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

        // ------------------------------------------------------------------
        // host messages (already filtered by id)
        // ------------------------------------------------------------------
        private bool IsCurrent(Dictionary<string, object> msg)
        {
            string id = Json.Str(msg, "id");
            return _active && id != null && id == _requestId;
        }

        public void HandleStatus(Dictionary<string, object> msg)
        {
            if (!IsCurrent(msg)) return;
            _view.ApplyStatus(Json.Str(msg, "phase"), Json.Str(msg, "target"), Json.Str(msg, "targetLabel"), Json.Str(msg, "route"));
        }

        public void HandleDelta(Dictionary<string, object> msg)
        {
            if (!IsCurrent(msg)) return;
            _view.ApplyDelta(Json.Str(msg, "text"));
        }

        public void HandleDone(Dictionary<string, object> msg)
        {
            if (!IsCurrent(msg)) return;
            _active = false;
            _timeoutTimer.Stop();
            string text = Json.Str(msg, "text");
            _view.ApplyDone(text, Json.Str(msg, "route"), Json.Str(msg, "targetLabel"));
            bool saved = false;
            if (_view.State == CardView.CardState.Done)
            {
                HistoryEntry entry = HistoryStore.Record(_historyId, _sourceText, _view.ResultText,
                    _targetLanguage, _view.TargetLabel, _view.RouteText, _view.ResolvedTarget);
                if (entry != null)
                {
                    _historyId = entry.Id;
                    _view.RefreshHistory(_historyId);
                    saved = true;
                }
            }
            Log.Info("translation done id=" + _requestId.Substring(0, 8) + " chars=" + (text == null ? 0 : text.Length) + " state=" + _view.State + " history=" + (saved ? "saved" : "none"));
        }

        public void HandleError(Dictionary<string, object> msg)
        {
            if (!IsCurrent(msg)) return;
            _active = false;
            _timeoutTimer.Stop();
            _view.ApplyError(Json.Str(msg, "message"), Json.Str(msg, "errorKey"));
            Log.Info("translation error id=" + _requestId.Substring(0, 8) + " (message not logged)");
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

        // ------------------------------------------------------------------
        // geometry
        // ------------------------------------------------------------------
        private void PlaceSavedPosition()
        {
            if (_hwnd == IntPtr.Zero || !_savedHasPosition) return;
            try
            {
                Native.RECT wr;
                if (!Native.GetWindowRect(_hwnd, out wr)) return;
                Native.POINT refPt = new Native.POINT
                {
                    X = _savedLeft + Math.Max(1, _savedWidth) / 2,
                    Y = _savedTop + Math.Max(1, _savedHeight) / 2
                };
                Native.RECT work, mon;
                uint dpi;
                if (!Native.TryGetWorkArea(refPt, out work, out mon, out dpi))
                {
                    work.Left = 0; work.Top = 0; work.Right = 3840; work.Bottom = 2100;
                }
                int x = _savedLeft, y = _savedTop;
                if (x + wr.Width > work.Right) x = work.Right - wr.Width;
                if (x < work.Left) x = work.Left;
                if (y + wr.Height > work.Bottom) y = work.Bottom - wr.Height;
                if (y < work.Top) y = work.Top;
                Native.SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0,
                    Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            }
            catch (Exception ex) { Log.Exception("card saved position", ex); }
        }

        public void Reposition()
        {
            if (_hwnd == IntPtr.Zero || _resizing || _resetting) return;
            try
            {
                Native.RECT wr;
                if (!Native.GetWindowRect(_hwnd, out wr)) return;
                int w = wr.Width, h = wr.Height;
                if (w <= 0 || h <= 0) return;

                int dpi = Native.DpiForWindowSafe(_hwnd);
                if (dpi < 48) dpi = 96;
                double s = dpi / 96.0;

                Native.RECT work, mon;
                uint mdpi;
                Native.POINT refPt = _freeLayout
                    ? new Native.POINT { X = wr.Left + w / 2, Y = wr.Top + h / 2 }
                    : _anchor;
                if (!Native.TryGetWorkArea(refPt, out work, out mon, out mdpi))
                {
                    work.Left = 0; work.Top = 0; work.Right = 3840; work.Bottom = 2100;
                }

                // Once the user has moved/resized the card it owns its position.
                // Content changes (loading → streaming → done) may still grow an
                // auto-height card, so only clamp the window inside the current
                // monitor's work area instead of snapping back to the selection.
                if (_freeLayout)
                {
                    int fx = wr.Left, fy = wr.Top;
                    if (fx + w > work.Right) fx = work.Right - w;
                    if (fx < work.Left) fx = work.Left;
                    if (fy + h > work.Bottom) fy = work.Bottom - h;
                    if (fy < work.Top) fy = work.Top;
                    if (fx != wr.Left || fy != wr.Top)
                    {
                        Native.SetWindowPos(_hwnd, IntPtr.Zero, fx, fy, 0, 0,
                            Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                    }
                    return;
                }

                int shadow = (int)Math.Round(CardView.ShadowMargin * s);
                int cardW = w - 2 * shadow;
                int cardH = h - 2 * shadow;
                if (cardW <= 0 || cardH <= 0) return;
                int edge = (int)Math.Round(10 * s);
                int gapDown = (int)Math.Round(20 * s);
                int gapUp = (int)Math.Round(14 * s);

                if (!_placed)
                {
                    int spaceBelow = work.Bottom - edge - (_anchor.Y + gapDown);
                    // Prefer below; flip above when less than ~350 DIP is available.
                    _flipY = spaceBelow < (int)Math.Round(350 * s);
                    _placed = true;
                }

                int cardLeft = _anchor.X - (int)Math.Round(26 * s);
                if (cardLeft < work.Left + edge) cardLeft = work.Left + edge;
                if (cardLeft + cardW > work.Right - edge) cardLeft = work.Right - edge - cardW;

                int cardTop;
                if (_flipY) cardTop = _anchor.Y - gapUp - cardH;
                else cardTop = _anchor.Y + gapDown;
                if (cardTop < work.Top + edge) cardTop = work.Top + edge;
                if (cardTop + cardH > work.Bottom - edge) cardTop = work.Bottom - edge - cardH;
                if (cardTop < work.Top + edge) cardTop = work.Top + edge;

                int x = cardLeft - shadow;
                int y = cardTop - shadow;
                Native.SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0,
                    Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            }
            catch (Exception ex) { Log.Exception("card reposition", ex); }
        }

        // ------------------------------------------------------------------
        // user layout: drag header, resize grip, double-click reset
        // ------------------------------------------------------------------
        private void OnHeaderDragRequested()
        {
            if (!_open || _resizing || _resetting) return;
            Native.RECT before = Native.GetWindowRectSafe(_hwnd);
            _moving = true;
            try
            {
                try { DragMove(); }
                catch (InvalidOperationException) { return; }
            }
            catch (Exception ex)
            {
                Log.Exception("card drag", ex);
            }
            finally
            {
                _moving = false;
            }
            if (!_open) return;
            Native.RECT after = Native.GetWindowRectSafe(_hwnd);
            if (after.Left != before.Left || after.Top != before.Top)
            {
                _freeLayout = true;
                Reposition();
                RememberPosition();
                Log.Info("card moved to " + after.Left + "," + after.Top);
            }
        }

        private void OnResizeStarted(object sender, DragStartedEventArgs e)
        {
            if (!_open || _resizing || _resetting) return;
            try
            {
                Native.RECT wr;
                if (!Native.GetWindowRect(_hwnd, out wr)) return;
                Native.POINT refPt = new Native.POINT { X = wr.Left + wr.Width / 2, Y = wr.Top + wr.Height / 2 };
                Native.RECT work, mon;
                uint dpi;
                if (!Native.TryGetWorkArea(refPt, out work, out mon, out dpi))
                {
                    work.Left = 0; work.Top = 0; work.Right = 3840; work.Bottom = 2100;
                }
                double s = Native.DpiForWindowSafe(_hwnd) / 96.0;
                if (s < 0.5) s = 1.0;
                _resizeMaxWidth = Math.Max(CardView.MinWindowWidth, (work.Right - wr.Left) / s);
                _resizeMaxHeight = Math.Max(CardView.MinWindowHeight, (work.Bottom - wr.Top) / s);
                _resizing = true;
                _freeLayout = true;
                MinWidth = CardView.MinWindowWidth;
                MinHeight = CardView.MinWindowHeight;
                MaxWidth = double.PositiveInfinity;
                MaxHeight = double.PositiveInfinity;
                if (SizeToContent != SizeToContent.Manual)
                {
                    double curW = ActualWidth;
                    double curH = ActualHeight;
                    SizeToContent = SizeToContent.Manual;
                    Width = curW;
                    Height = curH;
                }
            }
            catch (Exception ex)
            {
                _resizing = false;
                Log.Exception("card resize start", ex);
            }
        }

        private void OnResizeDelta(object sender, DragDeltaEventArgs e)
        {
            if (!_resizing) return;
            try
            {
                Width = Math.Min(Math.Max(Width + e.HorizontalChange, CardView.MinWindowWidth), _resizeMaxWidth);
                Height = Math.Min(Math.Max(Height + e.VerticalChange, CardView.MinWindowHeight), _resizeMaxHeight);
            }
            catch (Exception ex) { Log.Exception("card resize delta", ex); }
        }

        private void OnResizeCompleted(object sender, DragCompletedEventArgs e)
        {
            if (!_resizing) return;
            _resizing = false;
            try
            {
                _freeLayout = true;
                Reposition();
                RememberSize();
                _savedSourceHeight = _view.SourceHeight;
                Native.RECT wr = Native.GetWindowRectSafe(_hwnd);
                Log.Info("card resized to " + wr.Width + "x" + wr.Height);
            }
            catch (Exception ex) { Log.Exception("card resize complete", ex); }
        }

        private void OnSourceResizeCompleted(object sender, EventArgs e)
        {
            if (!_open) return;
            try
            {
                _savedSourceHeight = _view.SourceHeight;
                Reposition();
                Log.Info("source height adjusted: box=" + _view.SourceBoxHeight.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                    + "dip body=" + _view.BodyHeight.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "dip");
            }
            catch (Exception ex) { Log.Exception("source height complete", ex); }
        }

        private void OnSourceHeightReset(object sender, EventArgs e)
        {
            _savedSourceHeight = double.NaN;
            if (!_open) return;
            try
            {
                Reposition();
                Log.Info("source height reset to default");
            }
            catch (Exception ex) { Log.Exception("source height reset", ex); }
        }

        private void RememberPosition()
        {
            Native.RECT wr = Native.GetWindowRectSafe(_hwnd);
            if (wr.Width <= 0 || wr.Height <= 0) return;
            _savedHasPosition = true;
            _savedLeft = wr.Left;
            _savedTop = wr.Top;
        }

        private void RememberSize()
        {
            Native.RECT wr = Native.GetWindowRectSafe(_hwnd);
            if (wr.Width <= 0 || wr.Height <= 0) return;
            _savedHasPosition = true;
            _savedHasSize = true;
            _savedLeft = wr.Left;
            _savedTop = wr.Top;
            _savedWidth = wr.Width;
            _savedHeight = wr.Height;
        }

        private void ResetLayout()
        {
            if (!_open) return;
            try
            {
                _freeLayout = false;
                _placed = false;
                _resizing = false;
                _moving = false;
                _resetting = true;
                _savedHasPosition = false;
                _savedHasSize = false;
                _savedSourceHeight = double.NaN;
                _view.SetSourceHeight(double.NaN);
                MinWidth = 0;
                MinHeight = 0;
                MaxWidth = double.PositiveInfinity;
                SizeToContent = SizeToContent.Height;
                MaxHeight = CardView.ShadowMargin * 2 + 520;
                Width = CardView.WindowWidth;
                Height = double.NaN;
                UpdateLayout();
                _resetTimer.Stop();
                _resetTimer.Start();
                Log.Info("card layout reset to automatic");
            }
            catch (Exception ex) { Log.Exception("card layout reset", ex); }
        }

        public Native.RECT CardRectPhysical()
        {
            Native.RECT r = Native.GetWindowRectSafe(_hwnd);
            if (_hwnd == IntPtr.Zero) return r;
            double s = Native.DpiForWindowSafe(_hwnd) / 96.0;
            int shadow = (int)Math.Round(CardView.ShadowMargin * s);
            r.Left += shadow; r.Top += shadow; r.Right -= shadow; r.Bottom -= shadow;
            return r;
        }

        // ------------------------------------------------------------------
        // dev/test helpers (used only when the process was started with --dev)
        // ------------------------------------------------------------------
        public string DevClick(string target)
        {
            if (!_open) return "card-not-open";
            Button b = null;
            switch (target)
            {
                case "copy": b = _view.CopyButton; break;
                case "stop":
                case "retry":
                case "action": b = _view.ActionButton; break;
                case "close": b = _view.CloseButton; break;
                default: return "unknown-target";
            }
            if (b == null || b.Visibility != Visibility.Visible || !b.IsEnabled) return "not-clickable";
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, b));
            return "ok";
        }

        public Dictionary<string, object> DevState()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            Native.RECT r = CardRectPhysical();
            d["open"] = _open;
            d["state"] = _view.State.ToString();
            d["active"] = _active;
            d["requestId"] = _requestId;
            d["chip"] = _view.ChipText;
            d["targetLanguage"] = _targetLanguage;
            d["languageLabel"] = _view.LanguageButtonText;
            d["historyId"] = _historyId;
            d["historyCount"] = HistoryStore.All().Count;
            d["historySelected"] = _view.SelectedHistoryId;
            d["historyEmptyVisible"] = _view.HistoryEmptyVisible;
            d["sidebarHeight"] = Math.Round(_view.SidebarActualHeight, 2);
            d["sidebarHostHeight"] = Math.Round(_view.SidebarHostActualHeight, 2);
            d["sidebarHostDesired"] = Math.Round(_view.SidebarHostDesiredHeight, 2);
            d["sidebarDesired"] = Math.Round(_view.SidebarDesiredHeight, 2);
            d["cardViewHeight"] = Math.Round(_view.CardActualHeight, 2);
            d["layoutHeight"] = Math.Round(_view.LayoutActualHeight, 2);
            d["historyScrollHeight"] = Math.Round(_view.HistoryScrollActualHeight, 2);
            d["historyScrollDesired"] = Math.Round(_view.HistoryScrollDesiredHeight, 2);
            d["historyScrollBar"] = _view.HistoryScrollBarVisibility;
            d["historyViewport"] = Math.Round(_view.HistoryScrollViewportHeight, 2);
            d["historyExtent"] = Math.Round(_view.HistoryScrollExtentHeight, 2);
            d["historyScrollable"] = Math.Round(_view.HistoryScrollableHeight, 2);
            d["historyOffset"] = Math.Round(_view.HistoryScrollVerticalOffset, 2);
            d["historyTrashVisible"] = _view.HistoryTrashVisibleCount;
            d["route"] = _view.RouteText;
            d["result"] = _view.ResultText;
            d["resultLength"] = _view.ResultText.Length;
            d["copyLabel"] = _view.CopyLabel;
            d["copyVisible"] = _view.CopyVisible;
            d["actionLabel"] = _view.ActionLabel;
            d["actionVisible"] = _view.ActionVisible;
            d["sourceVisible"] = _view.SourceVisible;
            d["sourceHeight"] = double.IsNaN(_view.SourceHeight) ? -1.0 : Math.Round(_view.SourceHeight, 2);
            d["sourceBoxHeight"] = Math.Round(_view.SourceBoxHeight, 2);
            d["bodyHeight"] = Math.Round(_view.BodyHeight, 2);
            d["bodyNaturalHeight"] = Math.Round(_view.BodyNaturalHeight, 2);
            d["translationExtentHeight"] = Math.Round(_view.TranslationExtentHeight, 2);
            d["translationViewportHeight"] = Math.Round(_view.TranslationViewportHeight, 2);
            d["translationOffset"] = Math.Round(_view.TranslationVerticalOffset, 2);
            d["sourceExtentHeight"] = Math.Round(_view.SourceExtentHeight, 2);
            d["sourceViewportHeight"] = Math.Round(_view.SourceViewportHeight, 2);
            d["sourceOffset"] = Math.Round(_view.SourceVerticalOffset, 2);
            d["sourceFade"] = _view.SourceFadeActive;
            d["translationFade"] = _view.TranslationFadeActive;
            try { d["sourceGripRect"] = ElementRectPhysical(_view.SourceResizeGrip); } catch { }
            try { d["sourceBoxRect"] = ElementRectPhysical(_view.SourceTextBox); } catch { }
            try { d["sourceBlockRect"] = ElementRectPhysical(_view.SourceBlock); } catch { }
            try { d["sourceGripCursor"] = _view.SourceResizeGrip.Cursor != null ? _view.SourceResizeGrip.Cursor.ToString() : ""; } catch { }
            try { d["sourceGripHitTop"] = _view.SourceGripHitAt(0.5, 0.08); } catch { }
            try { d["sourceGripHitCenter"] = _view.SourceGripHitAt(0.5, 0.5); } catch { }
            try { d["sourceGripHitBottom"] = _view.SourceGripHitAt(0.5, 0.9); } catch { }
            try { d["sourceGripHitBottomEdge"] = _view.SourceGripHitAt(0.5, 0.98); } catch { }
            try { d["resizeGripRect"] = ElementRectPhysical(_view.ResizeGrip); } catch { }
            d["errorVisible"] = _view.ErrorVisible;
            d["loadingVisible"] = _view.LoadingVisible;
            d["errorMessage"] = _view.ErrorMessage;
            d["rect"] = new int[] { r.Left, r.Top, r.Width, r.Height };
            d["dpi"] = Native.DpiForWindowSafe(_hwnd);
            d["exStyle"] = ExStyle;
            return d;
        }

        private static int[] ElementRectPhysical(FrameworkElement el)
        {
            if (el == null || !el.IsVisible || el.ActualWidth <= 0 || el.ActualHeight <= 0) return new int[0];
            Point a = el.PointToScreen(new Point(0, 0));
            Point b = el.PointToScreen(new Point(el.ActualWidth, el.ActualHeight));
            return new int[] {
                (int)Math.Round(a.X), (int)Math.Round(a.Y),
                (int)Math.Round(b.X - a.X), (int)Math.Round(b.Y - a.Y)
            };
        }
    }
}
