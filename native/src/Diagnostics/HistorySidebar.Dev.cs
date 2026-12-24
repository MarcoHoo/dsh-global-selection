using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace DshScreenKit
{
    internal sealed partial class HistorySidebar
    {
        /// <summary>Dev/test helper: click the trash button built for a history entry.</summary>
        public bool DevClickHistoryTrash(string id)
        {
            Button trash = FindHistoryTrash(id);
            if (trash == null) return false;
            trash.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, trash));
            return true;
        }

        private Button FindHistoryTrash(string id)
        {
            if (_historyList == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _historyList.Children.Count; i++)
            {
                Button row = _historyList.Children[i] as Button;
                if (row == null) continue;
                Grid content = row.Content as Grid;
                if (content == null) continue;
                for (int j = 0; j < content.Children.Count; j++)
                {
                    Button trash = content.Children[j] as Button;
                    if (trash != null && string.Equals(trash.Tag as string, id, StringComparison.Ordinal)) return trash;
                }
            }
            return null;
        }

        /// <summary>Dev/test helper: raise the row's hover enter/leave handlers for a history row.</summary>
        public bool DevSetHistoryHover(string id, bool hover)
        {
            if (_historyList == null || string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < _historyList.Children.Count; i++)
            {
                Button row = _historyList.Children[i] as Button;
                if (row == null) continue;
                Grid content = row.Content as Grid;
                if (content == null) continue;
                bool match = false;
                for (int j = 0; j < content.Children.Count; j++)
                {
                    Button trash = content.Children[j] as Button;
                    if (trash != null && string.Equals(trash.Tag as string, id, StringComparison.Ordinal)) { match = true; break; }
                }
                if (!match) continue;
                MouseEventArgs args = new MouseEventArgs(Mouse.PrimaryDevice, 0);
                args.RoutedEvent = hover ? UIElement.MouseEnterEvent : UIElement.MouseLeaveEvent;
                row.RaiseEvent(args);
                return true;
            }
            return false;
        }

        public int HistoryTrashVisibleCount
        {
            get
            {
                int n = 0;
                if (_historyList == null) return 0;
                for (int i = 0; i < _historyList.Children.Count; i++)
                {
                    Button row = _historyList.Children[i] as Button;
                    Grid content = row != null ? row.Content as Grid : null;
                    if (content == null) continue;
                    for (int j = 0; j < content.Children.Count; j++)
                    {
                        Button trash = content.Children[j] as Button;
                        if (trash != null && trash.Tag != null && trash.Visibility == Visibility.Visible) n++;
                    }
                }
                return n;
            }
        }
    }
}
