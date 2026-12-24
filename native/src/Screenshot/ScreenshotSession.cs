using System;
using System.Drawing;
using System.Windows;

namespace DshScreenKit
{
    // A capture owns one suspension of selection input. Closing the overlay
    // during recording transfers ownership to the encoder until completion.
    internal sealed class ScreenshotSession : IDisposable
    {
        private enum Owner { None, Editor, Recording }
        private Owner _owner;
        private readonly Action _suspend, _resume;

        public ScreenshotSession(Action suspend, Action resume)
        {
            _suspend = suspend;
            _resume = resume;
        }

        public bool Active { get { return _owner != Owner.None; } }
        public int Generation { get; private set; }

        public void Begin()
        {
            if (Active) throw new InvalidOperationException("Capture already in progress");
            _owner = Owner.Editor;
            Generation++;
            try { _suspend(); }
            catch { Dispose(); throw; }
        }

        public void EditorClosed(bool recording)
        {
            if (_owner != Owner.Editor) return;
            if (recording) _owner = Owner.Recording;
            else Dispose();
        }

        public void RecordingFinished()
        {
            if (_owner == Owner.Recording) Dispose();
        }

        public void Dispose()
        {
            if (!Active) return;
            _owner = Owner.None;
            _resume();
        }

        public static Rectangle ScreenArea(Native.RECT bounds, Int32Rect selection)
        {
            return new Rectangle(bounds.Left + selection.X, bounds.Top + selection.Y, selection.Width, selection.Height);
        }
    }
}
