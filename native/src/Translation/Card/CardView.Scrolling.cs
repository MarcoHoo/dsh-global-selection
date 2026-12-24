using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal sealed partial class CardView
    {
        private ScrollContentPresenter _sourceContentPresenter;
        private ScrollContentPresenter _translationContentPresenter;
        private bool _sourceFadeActive;
        private bool _translationFadeActive;

        // auto-scroll state
        private ScrollViewer _resultScroll;
        private ScrollViewer _sourceScroll;
        private bool _stick = true;
        private bool _suppressScrollTracking;

        /// <summary>
        /// Fade the bottom lines of a text box when its content overflows vertically.
        /// The mask is applied to the inner ScrollContentPresenter, so the thin
        /// scrollbar stays fully visible and the fade reveals the real card/source
        /// background underneath instead of matching a solid colour.
        /// Returns true while the box overflows and a fade mask is active.
        /// </summary>
        private static bool ApplyBottomFade(TextBox box, ScrollContentPresenter presenter)
        {
            if (box == null || presenter == null) return false;
            bool overflow = box.Visibility == Visibility.Visible
                && box.ActualHeight > 1
                && box.ExtentHeight > box.ViewportHeight + 0.5;
            if (!overflow)
            {
                if (presenter.OpacityMask != null) presenter.OpacityMask = null;
                return false;
            }
            // Once the scrollbar is at the bottom (the last line is fully visible),
            // remove the mask so the final line is not dimmed. The fade returns when
            // the user scrolls back up. A small tolerance avoids flicker near the end.
            double scrollable = box.ExtentHeight - box.ViewportHeight;
            if (scrollable <= 0.5 || box.VerticalOffset >= scrollable - 1.0)
            {
                if (presenter.OpacityMask != null) presenter.OpacityMask = null;
                return false;
            }
            double h = presenter.ActualHeight > 1 ? presenter.ActualHeight : box.ActualHeight;
            if (h <= 1) return false;
            double fade = Math.Min(FadeHeight, h * 0.55);
            if (fade < 10) fade = Math.Min(10, h * 0.6);
            double start = Math.Max(0.0, 1.0 - fade / h);
            double tail = 1.0 - start;
            LinearGradientBrush mask = new LinearGradientBrush();
            mask.StartPoint = new Point(0, 0);
            mask.EndPoint = new Point(0, 1);
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.0));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), start));
            // Deeper-than-linear ease-out: the text is already quite faint by the
            // time the viewport clips its last line, avoiding a visible cut edge.
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(190, 0, 0, 0), Math.Min(1.0, start + tail * 0.22)));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(105, 0, 0, 0), Math.Min(1.0, start + tail * 0.47)));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(32, 0, 0, 0), Math.Min(1.0, start + tail * 0.72)));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(8, 0, 0, 0), Math.Min(1.0, start + tail * 0.88)));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0));
            mask.Freeze();
            presenter.OpacityMask = mask;
            return true;
        }

        private static ScrollContentPresenter FindContentPresenter(TextBox box)
        {
            if (box == null) return null;
            try
            {
                box.ApplyTemplate();
                return FindVisualChild<ScrollContentPresenter>(box);
            }
            catch { return null; }
        }

        private void UpdateFadeMasks()
        {
            try
            {
                AttachScrollHooks();
                AttachSourceScrollHooks();
                if (_sourceContentPresenter == null && _sourceBox != null) _sourceContentPresenter = FindContentPresenter(_sourceBox);
                if (_translationContentPresenter == null && _translationBox != null) _translationContentPresenter = FindContentPresenter(_translationBox);
                _sourceFadeActive = ApplyBottomFade(_sourceBox, _sourceContentPresenter);
                _translationFadeActive = ApplyBottomFade(_translationBox, _translationContentPresenter);
            }
            catch (Exception ex) { Log.Exception("bottom fade", ex); }
        }

        // ------------------------------------------------------------------
        // auto-scroll while streaming
        // ------------------------------------------------------------------
        private void AttachScrollHooks()
        {
            if (_resultScroll != null) return;
            try
            {
                _translationBox.ApplyTemplate();
                ScrollViewer sv = _translationBox.Template.FindName("PART_ContentHost", _translationBox) as ScrollViewer;
                if (sv == null)
                {
                    sv = FindVisualChild<ScrollViewer>(_translationBox);
                }
                if (sv != null)
                {
                    _resultScroll = sv;
                    sv.ScrollChanged += OnResultScrollChanged;
                }
            }
            catch { }
        }

        private void AttachSourceScrollHooks()
        {
            if (_sourceScroll != null) return;
            try
            {
                _sourceBox.ApplyTemplate();
                ScrollViewer sv = _sourceBox.Template.FindName("PART_ContentHost", _sourceBox) as ScrollViewer;
                if (sv == null) sv = FindVisualChild<ScrollViewer>(_sourceBox);
                if (sv != null)
                {
                    _sourceScroll = sv;
                    sv.ScrollChanged += delegate { UpdateFadeMasks(); };
                }
            }
            catch { }
        }

        private void OnResultScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            UpdateFadeMasks();
            if (_suppressScrollTracking) return;
            // Content growth alone must not cancel stickiness; an explicit offset change
            // (user wheel/drag or our own ScrollToEnd) decides whether we follow the end.
            if (e.ExtentHeightChange != 0) return;
            if (Math.Abs(e.VerticalChange) > 0.01)
            {
                ScrollViewer sv = _resultScroll;
                if (sv != null)
                {
                    double gap = sv.ExtentHeight - sv.VerticalOffset - sv.ViewportHeight;
                    _stick = gap <= 14;
                }
            }
        }

        private void ScheduleScrollToEnd()
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                try
                {
                    if (!_stick) return;
                    AttachScrollHooks();
                    if (_resultScroll != null)
                    {
                        _resultScroll.ScrollToEnd();
                    }
                    else
                    {
                        _translationBox.ScrollToEnd();
                    }
                    _stick = true;
                }
                catch { }
            }), DispatcherPriority.Loaded);
        }

        private static T FindVisualChild<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) return null;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                DependencyObject c = VisualTreeHelper.GetChild(root, i);
                T t = c as T;
                if (t != null) return t;
                T deeper = FindVisualChild<T>(c);
                if (deeper != null) return deeper;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // thin themed scrollbars (XAML only for the ScrollBar template)
        // ------------------------------------------------------------------
        private void TryInstallThinScrollBars()
        {
            try
            {
                Resources["ScrollThumbBrush"] = _palette.ScrollThumb;
                Resources["ScrollThumbHoverBrush"] = _palette.ScrollThumbHover;
                string xaml =
                    "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ScrollBar}'>"
                    + "<Setter Property='OverridesDefaultStyle' Value='True'/>"
                    + "<Setter Property='Background' Value='Transparent'/>"
                    + "<Setter Property='Width' Value='10'/>"
                    + "<Setter Property='MinWidth' Value='10'/>"
                    + "<Setter Property='Template'><Setter.Value>"
                    + "<ControlTemplate TargetType='{x:Type ScrollBar}'><Grid Background='Transparent'>"
                    + "<Track x:Name='PART_Track' IsDirectionReversed='True' Focusable='False'>"
                    + "<Track.DecreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageUpCommand}' Focusable='False' IsTabStop='False'><RepeatButton.Template><ControlTemplate TargetType='{x:Type RepeatButton}'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>"
                    + "<Track.Thumb><Thumb Focusable='False' IsTabStop='False'><Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'><Border x:Name='thumb' Background='{DynamicResource ScrollThumbBrush}' CornerRadius='3' Margin='4,2,2,2'/><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='thumb' Property='Background' Value='{DynamicResource ScrollThumbHoverBrush}'/></Trigger><Trigger Property='IsDragging' Value='True'><Setter TargetName='thumb' Property='Background' Value='{DynamicResource ScrollThumbHoverBrush}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>"
                    + "<Track.IncreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageDownCommand}' Focusable='False' IsTabStop='False'><RepeatButton.Template><ControlTemplate TargetType='{x:Type RepeatButton}'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>"
                    + "</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>";
                Style style = XamlReader.Parse(xaml) as Style;
                if (style != null) Resources[typeof(ScrollBar)] = style;
            }
            catch (Exception ex)
            {
                Log.Exception("thin scrollbar style (falling back to default)", ex);
            }
        }
    }
}
