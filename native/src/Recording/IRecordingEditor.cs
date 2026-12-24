using System;

namespace DshScreenKit
{
    internal interface IRecordingEditor
    {
        IntPtr Hwnd { get; }
        bool IsVisible { get; }
        RecordingOptions Options { get; }
        void PreparingRecording(bool preparing);
        void SetStatus(string message, bool error);
        void ShowForScreenshot();
        void Hide();
        void CloseSilently();
    }
}
