using System;

namespace DshScreenKit
{
    internal sealed partial class CardView
    {
        public bool DevClickHistoryTrash(string id) { return _sidebar.DevClickHistoryTrash(id); }
        public bool DevSetHistoryHover(string id, bool hover) { return _sidebar.DevSetHistoryHover(id, hover); }
        public int HistoryTrashVisibleCount { get { return _sidebar.HistoryTrashVisibleCount; } }

        public double HistoryScrollViewportHeight { get { return _sidebar.Scroller != null ? _sidebar.Scroller.ViewportHeight : 0; } }
        public double HistoryScrollExtentHeight { get { return _sidebar.Scroller != null ? _sidebar.Scroller.ExtentHeight : 0; } }
        public double HistoryScrollableHeight { get { return _sidebar.Scroller != null ? _sidebar.Scroller.ScrollableHeight : 0; } }
        public double HistoryScrollVerticalOffset { get { return _sidebar.Scroller != null ? _sidebar.Scroller.VerticalOffset : 0; } }
        public double HistoryScrollActualHeight { get { return _sidebar.Scroller != null ? _sidebar.Scroller.ActualHeight : 0; } }
        public double HistoryScrollDesiredHeight { get { return _sidebar.Scroller != null ? _sidebar.Scroller.DesiredSize.Height : 0; } }
        public string HistoryScrollBarVisibility { get { return _sidebar.Scroller != null ? _sidebar.Scroller.ComputedVerticalScrollBarVisibility.ToString() : ""; } }
        public double SidebarActualHeight { get { return _sidebar != null ? _sidebar.ActualHeight : 0; } }
        public double SidebarHostActualHeight { get { return _sidebarHost != null ? _sidebarHost.ActualHeight : 0; } }
        public double SidebarHostDesiredHeight { get { return _sidebarHost != null ? _sidebarHost.DesiredSize.Height : 0; } }
        public double SidebarDesiredHeight { get { return _sidebar != null ? _sidebar.DesiredSize.Height : 0; } }

        /// <summary>Dev/test helper: scroll the source or translation text to an offset.</summary>
        public void DevScrollText(string target, double offset)
        {
            try
            {
                if (string.Equals(target, "source", StringComparison.Ordinal))
                {
                    AttachSourceScrollHooks();
                    if (_sourceScroll != null) _sourceScroll.ScrollToVerticalOffset(offset);
                    else if (_sourceBox != null) _sourceBox.ScrollToVerticalOffset(offset);
                }
                else
                {
                    AttachScrollHooks();
                    if (_resultScroll != null) _resultScroll.ScrollToVerticalOffset(offset);
                    else if (_translationBox != null) _translationBox.ScrollToVerticalOffset(offset);
                }
            }
            catch { }
        }
    }
}
