// Two stationary copies of the same labels. Only the highlight clip moves.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace DshGlobalSelection
{
    internal sealed class RecordingModeSwitch : Border
    {
        public const double TrackWidth = 130, Gap = 8;
        private const double Half = 62;
        private readonly RectangleGeometry _clip = new RectangleGeometry(new Rect(0, 0, Half, 27), 5, 5);
        private readonly Action<bool> _change;
        private bool _video, _drag;
        private double _down, _start;

        public RecordingModeSwitch(Action<bool> change)
        {
            _change = change;
            Width = TrackWidth;
            Height = 33;
            Background = BrushFor(0xe3e8ef);
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(3);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            Effect = Shadow();
            var layers = new Grid { IsHitTestVisible = false };
            layers.Children.Add(Labels(BrushFor(0x586472)));
            var highlight = new Border { Background = Brushes.White, Clip = _clip,
                Child = Labels(BrushFor(0x0965c8)) };
            layers.Children.Add(highlight);
            Child = layers;
            ToolTip = UiText.Rec("shot") + " / " + UiText.Rec("record");
        }

        internal static DropShadowEffect Shadow()
        {
            return new DropShadowEffect { BlurRadius = 5, ShadowDepth = 1.5, Opacity = .21, Direction = 270 };
        }

        private static Brush BrushFor(int rgb)
        {
            var b = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            b.Freeze();
            return b;
        }

        private static Grid Labels(Brush color)
        {
            var row = new Grid();
            for (int i = 0; i < 2; i++)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var pair = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                pair.Children.Add(ScreenshotToolbarIcons.Make(i == 0 ? "capture-mode" : "video-mode", color, 15));
                TextBlock label = Ui.Text(UiText.Rec(i == 0 ? "shot" : "record"), 13, FontWeights.Medium, color);
                label.Margin = new Thickness(4, 0, 0, 0);
                pair.Children.Add(label);
                var fit = new Viewbox { Child = pair, StretchDirection = StretchDirection.DownOnly,
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(2, 0, 2, 0) };
                Grid.SetColumn(fit, i);
                row.Children.Add(fit);
            }
            return row;
        }

        private void Slide(double x, bool animate)
        {
            Rect current = _clip.Rect;
            Rect next = new Rect(x, 0, Half, 27);
            _clip.BeginAnimation(RectangleGeometry.RectProperty, null);
            _clip.Rect = next;
            if (animate && SystemParameters.ClientAreaAnimation && Math.Abs(current.X - x) > .01)
            {
                var motion = new RectAnimation(current, next, TimeSpan.FromMilliseconds(190))
                {
                    FillBehavior = FillBehavior.Stop,
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                _clip.BeginAnimation(RectangleGeometry.RectProperty, motion);
            }
        }

        public void Select(bool video, bool animate)
        {
            _video = video;
            Slide(video ? Half : 0, animate);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            Press(e.GetPosition(this).X);
            CaptureMouse();
        }

        internal void Press(double x)
        {
            _down = x;
            _start = _clip.Rect.X;
            _drag = false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!IsMouseCaptured) return;
            e.Handled = true;
            DragTo(e.GetPosition(this).X);
        }

        internal void DragTo(double x)
        {
            if (!_drag && Math.Abs(x - _down) < SystemParameters.MinimumHorizontalDragDistance) return;
            _drag = true;
            double left = (_down >= _start + 3 && _down < _start + 3 + Half) ? _start + x - _down : x - 3 - Half / 2;
            Slide(Math.Max(0, Math.Min(Half, left)), false);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!IsMouseCaptured) return;
            e.Handled = true;
            Release(e.GetPosition(this).X);
        }

        internal void Release(double x)
        {
            if (_drag) DragTo(x);
            bool video = _drag ? _clip.Rect.X >= Half / 2 : x >= TrackWidth / 2;
            _drag = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (_video != video) _change(video);
            else Select(_video, true);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if (_drag) { _drag = false; Select(_video, true); }
            base.OnLostMouseCapture(e);
        }
    }
}
