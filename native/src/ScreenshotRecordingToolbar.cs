using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DshGlobalSelection
{
    internal sealed partial class ScreenshotOverlayWindow
    {
        private const double CommandOffset = RecordingModeSwitch.TrackWidth + RecordingModeSwitch.Gap;
        private bool _videoMode, _recordPreparing, _compact;
        private ScreenshotTool _draftTool;
        private Int32Rect _draftSelection;
        private StackPanel _primaryRow;
        private RecordingModeSwitch _modeSwitch;
        private Grid _recordPrompt;
        private ContextMenu _recordMenu;
        private readonly RecordingOptions _recordOptions;
        public event Action<RecordingOptions> RecordingRequested;
        public Func<bool, List<RecordingDevice>> GetRecordingDevices;
        public bool HasVisiblePins;
        public bool VideoMode { get { return _videoMode; } }
        internal RecordingOptions Options { get { return _recordOptions; } }

        private Rect SelectionMonitor()
        {
            Rect root = new Rect(0, 0, RootW, RootH);
            if (Hwnd == IntPtr.Zero || !_hasSelection) return root;
            Native.RECT work, mon;
            uint dpi;
            var anchor = new Native.POINT(_bounds.Left + _selection.X + _selection.Width - 1,
                _bounds.Top + _selection.Y + _selection.Height - 1);
            if (!Native.TryGetWorkArea(anchor, out work, out mon, out dpi)) return root;
            var part = Rect.Intersect(root, RectDip(mon.Left - _bounds.Left, mon.Top - _bounds.Top, mon.Width, mon.Height));
            return part.IsEmpty ? root : part;
        }

        private string RecordingHint()
        {
            if (!_videoMode) return "";
            return "  ·  " + UiText.Rec("ready")
                + (_annotations.Count > 0 ? "  ·  " + UiText.Rec("notice") : "")
                + (HasVisiblePins ? "  ·  " + UiText.Rec("pinHint") : "");
        }

        private void SelectMode(bool video)
        {
            if (_closing || _videoMode == video || !_hasSelection || _gesture != Gesture.None ||
                _recordPreparing || _recordPrompt != null) return;
            CommitActiveText();
            ResetStatus();
            if (video)
            {
                _draftTool = _tool;
                _draftSelection = _selection;
                _tool = ScreenshotTool.None;
            }
            else
            {
                _tool = _draftTool;
                if (_annotations.Count > 0 || _redo.Count > 0) _selection = _draftSelection;
            }
            _videoMode = video;
            _modeSwitch.Select(video, true);
            _annotationLayer.Visibility = video ? Visibility.Collapsed : Visibility.Visible;
            _labelWidth = 0;
            UpdateSelectionVisual();
            UpdateAnnotationSelectionVisual();
            RebuildToolbar();
            UpdateHoverCursor(_cursorX, _cursorY);
        }

        private void RebuildCommands()
        {
            if (_primaryRow == null)
            {
                _primaryRow = new StackPanel { Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent };
                _modeSwitch = new RecordingModeSwitch(SelectMode) { VerticalAlignment = VerticalAlignment.Top };
                _modeSwitch.Select(_videoMode, false);
                _primaryRow.Children.Add(_modeSwitch);
                _toolbarStack.Children.Insert(0, _primaryRow);
            }
            if (_primaryRow.Children.Count > 1) _primaryRow.Children.RemoveAt(1);
            double available = SelectionMonitor().Width - CommandOffset - 8;
            _compact = available < 426;
            StackPanel source = _videoMode ? RecordingCommands() : ScreenshotCommands();
            var lines = new StackPanel();
            if (_compact)
            {
                // Keep audio and both recording actions together on the second row.
                lines.Children.Add(CommandLine(source, _videoMode ? 4 : 7));
                if (!_videoMode) source.Children.RemoveAt(0); // screenshot separator
            }
            lines.Children.Add(CommandLine(source, source.Children.Count, _videoMode ? 2 : 0));
            var panel = new Border {
                CornerRadius = new CornerRadius(8), BorderBrush = BlueBrush, BorderThickness = new Thickness(1),
                Background = BgBrush, Width = Math.Max(170, Math.Min(426, available)),
                Margin = new Thickness(RecordingModeSwitch.Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top,
                Child = lines, Effect = RecordingModeSwitch.Shadow(), SnapsToDevicePixels = true
            };
            lines.SizeChanged += delegate
            {
                lines.Clip = new RectangleGeometry(new Rect(lines.RenderSize), 7, 7);
            };
            _primaryRow.Children.Add(panel);
        }

        private static Grid CommandLine(StackPanel source, int count, int fixedTail = 0)
        {
            var grid = new Grid { Height = 31 };
            for (int i = 0; i < count; i++)
            {
                FrameworkElement item = (FrameworkElement)source.Children[0];
                source.Children.RemoveAt(0);
                double weight = double.IsNaN(item.Width) ? 31.5 : item.Width;
                // Let WPF distribute rounding error instead of clipping the last cell at 125%/150%.
                // Keep the final recording icons at the same hit width as screenshot actions.
                var unit = i >= count - fixedTail ? GridUnitType.Pixel : GridUnitType.Star;
                var column = new ColumnDefinition { Width = weight == 1 ? new GridLength(7) : new GridLength(weight, unit) };
                grid.ColumnDefinitions.Add(column);
                if (weight != 1) item.Width = double.NaN;
                Grid.SetColumn(item, i);
                grid.Children.Add(item);
            }
            return grid;
        }

        private static Border Command(UIElement content, double width, string tip, Action<Border> click, bool primary)
        {
            var b = new Border { Child = content, Width = width, Height = 31, Background = primary ? BlueBrush : Brushes.Transparent,
                ToolTip = tip, Cursor = click == null ? Cursors.Arrow : Cursors.Hand };
            if (click == null) { b.Opacity = .45; return b; }
            b.MouseEnter += delegate { b.Background = primary ? Sb(0xff0965c8) : HoverBrush; };
            b.MouseLeave += delegate { b.Background = primary ? BlueBrush : Brushes.Transparent; };
            b.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; click(b); };
            return b;
        }

        private static Border TextCommand(string label, double width, Action click, bool primary)
        {
            TextBlock text = Ui.Text(label, 13, FontWeights.Medium, primary ? WhiteBrush : IconBrush);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            return Command(text, width, label, delegate { click(); }, primary);
        }

        private void SelectFormat(bool gif)
        {
            if (!_videoMode || _recordPreparing || _recordPrompt != null || gif == _recordOptions.Gif) return;
            if (_recordMenu != null) _recordMenu.IsOpen = false;
            _recordOptions.Gif = gif;
            ResetStatus();
            RebuildToolbar();
        }

        private Border FormatChoice(bool gif)
        {
            bool selected = _recordOptions.Gif == gif;
            string label = gif ? "GIF" : "MP4";
            var pair = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var dot = new Grid { Width = 14, Height = 14, Margin = new Thickness(0, 0, 5, 0) };
            dot.Children.Add(new Ellipse { Fill = WhiteBrush, Stroke = selected ? BlueBrush : IconBrush, StrokeThickness = 1.4 });
            if (selected) dot.Children.Add(new Ellipse { Fill = BlueBrush, Width = 8, Height = 8 });
            pair.Children.Add(dot);
            pair.Children.Add(Ui.Text(label, 13, FontWeights.Normal, IconBrush));
            return Command(pair, gif ? 54 : 66, gif ? UiText.Rec("gifSilent") : label, delegate { SelectFormat(gif); }, false);
        }

        private StackPanel RecordingCommands()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(FormatChoice(false));
            row.Children.Add(FormatChoice(true));
            row.Children.Add(MakeSep());
            var quality = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            quality.Children.Add(Ui.Text(QualityName(_recordOptions.CurrentQuality), 13, FontWeights.Normal, IconBrush));
            quality.Children.Add(ScreenshotToolbarIcons.Make("chevron", IconBrush, 14));
            row.Children.Add(Command(quality, 57, UiText.Rec("quality"), ShowQualities, false));
            row.Children.Add(SoundControls(false));
            row.Children.Add(SoundControls(true));
            row.Children.Add(MakeSep());
            row.Children.Add(MakeToolButton("close", false, true, UiText.Rec("exit"), RaiseCancel));
            row.Children.Add(MakeToolButton("record-start", false, true, UiText.Rec("start"), RequestRecording));
            return row;
        }

        private void ToggleSound(bool microphone)
        {
            if (!_videoMode || _recordPreparing || _recordOptions.Gif) return;
            if (microphone) _recordOptions.Microphone = !_recordOptions.Microphone;
            else _recordOptions.Speakers = !_recordOptions.Speakers;
            ResetStatus();
            RebuildToolbar();
        }

        private Grid SoundControls(bool mic)
        {
            bool on = !_recordOptions.Gif && (mic ? _recordOptions.Microphone : _recordOptions.Speakers);
            string name = UiText.Rec(mic ? "mic" : "system");
            string tip = name + " · " + UiText.Rec(on ? "on" : "off");
            if (!mic) tip += Environment.NewLine + UiText.Rec("systemHint");
            string icon = (mic ? "mic" : "speaker") + (on ? "" : "-muted");
            var row = new StackPanel();
            row.Children.Add(Command(ScreenshotToolbarIcons.Make(icon, IconBrush, 18), 25, tip, delegate { ToggleSound(mic); }, false));
            row.Children.Add(Command(ScreenshotToolbarIcons.Make("chevron", IconBrush, 14), 19,
                UiText.Rec("choose") + " · " + name, delegate(Border b) { ShowDevices(b, mic); }, false));
            Grid grid = CommandLine(row, 2);
            grid.Width = 44;
            if (_recordOptions.Gif)
            {
                grid.IsEnabled = false;
                grid.Opacity = .35;
                grid.Cursor = Cursors.Arrow;
                grid.ForceCursor = true;
                grid.ToolTip = UiText.Rec("gifSilent");
                ToolTipService.SetShowOnDisabled(grid, true);
                foreach (Border part in grid.Children) part.ToolTip = null;
            }
            return grid;
        }

        private static string QualityName(RecordingQuality quality)
        {
            return UiText.Rec(quality == RecordingQuality.Standard ? "sd" : (quality == RecordingQuality.High ? "hd" : "native"));
        }

        private void OpenChoices(Border owner, ContextMenu menu)
        {
            _recordMenu = menu;
            menu.PlacementTarget = owner;
            menu.Placement = PlacementMode.Bottom;
            menu.FontFamily = Ui.Font;
            menu.MinWidth = 165;
            menu.Closed += delegate { if (_recordMenu == menu) _recordMenu = null; };
            menu.IsOpen = true;
        }

        private void ShowQualities(Border owner)
        {
            var menu = new ContextMenu();
            foreach (RecordingQuality quality in Enum.GetValues(typeof(RecordingQuality)))
            {
                if (_recordOptions.Gif && quality == RecordingQuality.Original) continue;
                var size = new VideoFormat(_selection.Width, _selection.Height, quality, _recordOptions.Gif);
                var item = new MenuItem { Header = QualityName(quality) + "    " + size.Description, IsChecked = quality == _recordOptions.CurrentQuality };
                item.Click += delegate { _recordOptions.CurrentQuality = quality; ResetStatus(); RebuildToolbar(); };
                menu.Items.Add(item);
            }
            OpenChoices(owner, menu);
        }

        private void ShowDevices(Border owner, bool microphone)
        {
            if (!_videoMode || _recordPreparing || _recordOptions.Gif) return;
            try
            {
                List<RecordingDevice> devices = GetRecordingDevices(microphone);
                if (devices.Count == 0) { SetStatus(UiText.Rec("noDevice"), true); return; }
                var menu = new ContextMenu();
                devices.Insert(0, new RecordingDevice("", UiText.Rec("default")));
                string current = microphone ? _recordOptions.MicrophoneId : _recordOptions.SpeakersId;
                foreach (RecordingDevice device in devices)
                {
                    var item = new MenuItem { Header = new TextBlock { Text = device.Name, MaxWidth = 380,
                        TextTrimming = TextTrimming.CharacterEllipsis }, IsChecked = device.Id == current };
                    item.Click += delegate
                    {
                        if (microphone) _recordOptions.MicrophoneId = device.Id;
                        else _recordOptions.SpeakersId = device.Id;
                        ResetStatus();
                    };
                    menu.Items.Add(item);
                }
                OpenChoices(owner, menu);
            }
            catch (Exception ex) { Log.Exception("audio devices", ex); SetStatus(UiText.Rec("noDevice"), true); }
        }

        public void PreparingRecording(bool preparing)
        {
            _recordPreparing = preparing;
            _toolbarStack.IsEnabled = !preparing;
            if (preparing) SetStatus(UiText.Rec("preparing"), false);
            else ResetStatus();
        }

        private void RequestRecording()
        {
            if (!_videoMode || _recordPreparing || _closing || !_hasSelection || _gesture != Gesture.None || _recordPrompt != null) return;
            if (_annotations.Exists(delegate(ScreenshotAnnotation a) { return a.Kind == ScreenshotTool.Mosaic || a.Kind == ScreenshotTool.Blur; }))
                ConfirmRecordingAction(true);
            else StartRecording();
        }

        private void StartRecording()
        {
            Action<RecordingOptions> start = RecordingRequested;
            if (start != null) start(_recordOptions.ForCapture());
        }

        public bool HandleRecordingCancel()
        {
            if (!_videoMode) return false;
            if (_recordMenu != null && _recordMenu.IsOpen) { _recordMenu.IsOpen = false; return true; }
            if (_recordPrompt != null) { CloseRecordingPrompt(); return true; }
            if (_recordPreparing || _annotations.Count == 0) return false;
            ConfirmRecordingAction(false);
            return true;
        }

        private void CloseRecordingPrompt()
        {
            if (_recordPrompt == null) return;
            _root.Children.Remove(_recordPrompt);
            _recordPrompt = null;
        }

        private void ConfirmRecordingAction(bool start)
        {
            if (_recordPrompt != null) return;
            var shade = new Grid { Background = Sb(0x50000000), Cursor = Cursors.Arrow };
            var box = new StackPanel { Width = 340 };
            var text = Ui.Text(UiText.Rec(start ? "redaction" : "discard"), 14, FontWeights.Medium, IconBrush);
            text.TextWrapping = TextWrapping.Wrap;
            box.Children.Add(text);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(TextCommand(UiText.Rec(start ? "continue" : "discardNow"), 124, delegate
            {
                CloseRecordingPrompt();
                if (start) StartRecording(); else RequestClose();
            }, false));
            buttons.Children.Add(TextCommand(UiText.Rec("back"), 156, delegate { CloseRecordingPrompt(); SelectMode(false); }, true));
            box.Children.Add(buttons);
            Rect display = SelectionMonitor();
            shade.Children.Add(new Border { Child = box, Background = BgBrush, CornerRadius = new CornerRadius(8),
                Padding = new Thickness(18), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(Math.Max(4, display.Left + (display.Width - 376) / 2), Math.Max(4, display.Top + display.Height / 2 - 75), 0, 0) });
            Panel.SetZIndex(shade, 60);
            _root.Children.Add(shade);
            _recordPrompt = shade;
        }
    }

    internal sealed class RecordingDevice
    {
        public readonly string Id, Name;
        public RecordingDevice(string id, string name) { Id = id; Name = name; }
    }
}
