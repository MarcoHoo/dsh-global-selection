using System.Windows;
using System.Windows.Controls;

namespace DshScreenKit
{
    internal sealed partial class CardView
    {
        /// <summary>
        /// Hosts the sidebar in the card Grid without letting the sidebar's measured
        /// height determine the card height. It is arranged at the main pane's height.
        /// </summary>
        private sealed class SidebarHost : Decorator
        {
            protected override Size MeasureOverride(Size constraint)
            {
                if (Child != null) Child.Measure(new Size(constraint.Width, double.PositiveInfinity));
                return new Size(0, 0);
            }

            protected override Size ArrangeOverride(Size arrangeSize)
            {
                FrameworkElement child = Child as FrameworkElement;
                if (child != null)
                {
                    // The sidebar is measured with infinite height so history length
                    // never inflates the auto-height window (SidebarHost reports zero
                    // desired height). Give the child the final slot height explicitly
                    // before arranging it; otherwise WPF would arrange the Border at
                    // its huge DesiredSize and the ScrollViewer could not scroll.
                    child.Height = arrangeSize.Height;
                    child.Arrange(new Rect(0, 0, arrangeSize.Width, arrangeSize.Height));
                }
                return arrangeSize;
            }
        }
    }
}
