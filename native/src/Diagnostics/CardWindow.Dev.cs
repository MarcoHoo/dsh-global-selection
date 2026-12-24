using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace DshScreenKit
{
    internal sealed partial class CardWindow
    {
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
            d["active"] = _session.Active;
            d["requestId"] = _session.Id;
            d["chip"] = _view.ChipText;
            d["targetLanguage"] = _session.Target;
            d["languageLabel"] = _view.LanguageButtonText;
            d["historyId"] = _session.HistoryId;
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
