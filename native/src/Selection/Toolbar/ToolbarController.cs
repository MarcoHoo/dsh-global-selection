using System;
using System.Diagnostics;

namespace DshScreenKit
{
    internal interface ISelectionDisplay
    {
        void Begin(Native.POINT anchor, CaptureTrigger trigger, string process);
        void Complete(string text, string process);
    }

    internal sealed class ToolbarController : ISelectionDisplay, IDisposable
    {
        private readonly HostBridge _host;
        private readonly HelperConfig _cfg;
        private readonly Func<bool> _enabled;
        private readonly ToolbarTimer _toolbarTimer;
        private readonly ToolbarWindow _toolbar;
        private CardWindow _card;
        private Palette _palette;
        private bool _disposed;
        private readonly int _myPid;
        private string _selectionText = "";
        private Native.POINT _anchor;
        private CaptureTrigger _selectionTrigger;
        private uint _captureStartedAt;

        internal Action Dismissed;
        internal Func<IntPtr> TrayMenuHwndProvider;
        internal ToolbarWindow Toolbar { get { return _toolbar; } }
        internal CardWindow Card { get { return _card; } }
        internal Palette Palette { get { return _palette; } }
        internal Native.POINT Anchor { get { return _anchor; } }
        internal int SelectionLength { get { return _selectionText.Length; } }

        internal ToolbarController(HostBridge host, HelperConfig cfg, Palette palette, Func<bool> enabled)
        {
            _enabled = enabled;
            _host = host;
            _cfg = cfg;
            _palette = palette;
            _myPid = Process.GetCurrentProcess().Id;
            _toolbar = new ToolbarWindow(palette);
            _toolbar.View.SetSelectionAvailable(false);
            _toolbar.View.TranslateClicked += delegate { OnTranslateClicked(); };
            _toolbar.View.CopyClicked += delegate { OnCopyClicked(); };
            _toolbar.View.HistoryClicked += delegate { OnHistoryClicked(); };

            _toolbarTimer = new ToolbarTimer(HideToolbar);
        }

        internal void ApplyConfig(HelperConfig previous)
        {
            Palette p = Theme.Resolve(_cfg.Appearance);
            bool paletteChanged = !ReferenceEquals(p, _palette);
            bool languageChanged = previous == null || previous.UiLanguage != _cfg.UiLanguage;
            if (languageChanged)
            {
                _toolbar.View.RefreshLanguage();
                if (_card != null) _card.View.RefreshLanguage();
            }
            if (paletteChanged || languageChanged)
            {
                _palette = p;
                _toolbar.ApplyPalette(p);
            }
            if (previous != null && previous.TargetLanguage != _cfg.TargetLanguage)
                CardWindow.ResetSessionTarget();
            if (_card != null) _card.ApplyConfig(_cfg);
            if (previous == null || previous.ToolbarTimeoutSeconds != _cfg.ToolbarTimeoutSeconds)
                _toolbarTimer.UpdateTimeout(_cfg.ToolbarTimeoutSeconds);
        }

        public void Begin(Native.POINT anchor, CaptureTrigger trigger, string process)
        {
            Clear();
            _selectionTrigger = trigger;
            _anchor = anchor;
            _captureStartedAt = unchecked((uint)Environment.TickCount);
            if (trigger == CaptureTrigger.Hotkey) ShowToolbar("", process);
        }

        public void Complete(string text, string process)
        {
            if (_selectionTrigger == CaptureTrigger.Hotkey)
            {
                // Do not move the manual toolbar or restart its timer.
                if (_toolbar.IsShown) SetToolbarText(text);
            }
            else ShowToolbar(text, process);
        }

        internal void ClosePopups()
        {
            HideToolbar();
            if (_card != null) _card.CloseByUser();
        }

        internal bool IsOwnPoint(int x, int y)
        {
            try
            {
                IntPtr root = Native.RootWindowAt(x, y);
                if (root != IntPtr.Zero)
                {
                    if (root == _toolbar.Hwnd) return true;
                    if (_card != null && root == _card.Hwnd) return true;
                    if (Native.PidOfWindow(root) == _myPid) return true;
                }
            }
            catch { }
            // WindowFromPoint can report a window on the input desktop (e.g. the lock screen)
            // rather than our own topmost layered window. Fall back to the visible window rects
            // so clicks in our pill/card (including their shadow margins) are always "own".
            try
            {
                if (_toolbar.IsShown && PointInVisibleWindow(_toolbar.Hwnd, x, y)) return true;
                if (_card != null && _card.IsOpen)
                {
                    if (PointInVisibleWindow(_card.Hwnd, x, y)) return true;
                    IntPtr menu = _card.View.LanguageMenuHandle;
                    if (menu != IntPtr.Zero && PointInVisibleWindow(menu, x, y)) return true;
                }
                // Real-input finding: WindowFromPoint does not reliably return our layered WPF
                // tray-menu window, so clicks on the menu were treated as "outside", which closed
                // it on mouse-down before a row could handle its click. Include its window rect.
                IntPtr tm = TrayMenuHwndProvider != null ? TrayMenuHwndProvider() : IntPtr.Zero;
                if (tm != IntPtr.Zero && PointInVisibleWindow(tm, x, y)) return true;
            }
            catch { }
            return false;
        }

        private static bool PointInVisibleWindow(IntPtr hwnd, int x, int y)
        {
            if (hwnd == IntPtr.Zero) return false;
            if (!Native.IsWindowVisible(hwnd)) return false;
            Native.RECT r;
            if (!Native.GetWindowRect(hwnd, out r)) return false;
            return r.Contains(x, y);
        }

        private void SetToolbarText(string text)
        {
            _selectionText = string.IsNullOrWhiteSpace(text) ? "" : text;
            _toolbar.View.SetSelectionAvailable(_selectionText.Length > 0);
        }

        private void ShowToolbar(string text, string sourceProc)
        {
            SetToolbarText(text);
            _toolbarTimer.Stop();
            _toolbar.ShowAt(_anchor);
            _toolbarTimer.Show(_cfg.ToolbarTimeoutSeconds);
            uint totalMs = unchecked((uint)Environment.TickCount - _captureStartedAt);
            Log.Info("toolbar shown chars=" + text.Length + " trigger=" + _selectionTrigger + " proc=" + sourceProc
                + " anchor=" + _anchor.X + "," + _anchor.Y + " totalMs=" + totalMs);
        }

        // ------------------------------------------------------------------
        // toolbar actions
        // ------------------------------------------------------------------
        private void OnTranslateClicked()
        {
            if (_disposed || !_enabled() || !_toolbar.IsShown) return;
            if (string.IsNullOrEmpty(_selectionText)) return;
            try
            {
                string text = _selectionText;
                Native.POINT anchor = _anchor;
                HideToolbar();
                OpenCard(text, anchor);
            }
            catch (Exception ex) { Log.Exception("translate click", ex); }
        }

        private void OpenCard(string text, Native.POINT anchor)
        {
            CardWindow card = PrepareCard();
            Log.Info("opening card anchor=" + anchor.X + "," + anchor.Y + " chars=" + text.Length);
            card.OpenForSelection(text, anchor);
        }

        private CardWindow PrepareCard()
        {
            if (_card != null)
            {
                CardWindow old = _card;
                _card = null;
                try { old.CloseSilently(); } catch { }
            }
            CardWindow card = new CardWindow(_palette, _cfg, _host);
            _card = card;
            card.CardClosed += delegate(CardWindow c)
            {
                if (ReferenceEquals(_card, c)) _card = null;
            };
            return card;
        }

        private void OnHistoryClicked()
        {
            if (_disposed || !_enabled()) return;
            try
            {
                Native.POINT anchor = _anchor;
                HideToolbar();
                CardWindow card = PrepareCard();
                card.OpenHistory(anchor);
            }
            catch (Exception ex) { Log.Exception("history click", ex); }
        }

        private void OnCopyClicked()
        {
            if (_disposed || !_enabled() || !_toolbar.IsShown || string.IsNullOrEmpty(_selectionText)) return;
            try
            {
                bool ok = ClipboardWriter.SetText(_selectionText);
                _toolbar.View.SetFeedback(ok ? ToolbarFeedback.Copied : ToolbarFeedback.CopyFailed);
                _toolbarTimer.ShowCopyFeedback(ok);
                Log.Info("copy-selection ok=" + ok + " chars=" + _selectionText.Length);
            }
            catch (Exception ex) { Log.Exception("copy click", ex); }
        }

        internal void HideToolbar()
        {
            if (Dismissed != null) Dismissed();
            Clear();
        }

        private void Clear()
        {
            try
            {
                _toolbarTimer.Stop();
                if (_toolbar.IsShown) _toolbar.HideToolbar();
                SetToolbarText("");
                _toolbar.View.SetFeedback(ToolbarFeedback.None);
            }
            catch (Exception ex) { Log.Exception("hide toolbar", ex); }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _toolbarTimer.Stop(); } catch { }
            try
            {
                if (_card != null)
                {
                    CardWindow c = _card;
                    _card = null;
                    c.CloseSilently();
                }
            }
            catch { }
            try { if (_toolbar != null) _toolbar.Close(); } catch { }
        }
    }
}
