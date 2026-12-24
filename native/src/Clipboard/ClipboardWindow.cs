using System;
using System.Threading;

namespace DshScreenKit
{
    // A distinct message-only HWND makes the lock exclusive even when
    // another clipboard client opens with a null HWND. It also supplies
    // the required owner when an explicit copy calls EmptyClipboard.
    internal sealed class ClipboardWindow : System.Windows.Forms.NativeWindow, IDisposable
    {
        internal ClipboardWindow()
        {
            CreateHandle(new System.Windows.Forms.CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
        }

        internal bool TryOpen() { return Native.OpenClipboard(Handle); }

        // Keep the successful lock through enumeration and capture. Probing,
        // closing and reopening allows another clipboard viewer to get in.
        internal bool TryOpenForBackup(ClipboardStamp expected)
        {
            for (int i = 0; i < 6; i++)
            {
                if (!expected.Matches(ClipboardProtection.Inspect())) return false;
                if (TryOpen()) return true;
                if (i < 5) Thread.Sleep(10 + i * 5);
            }
            return false;
        }

        public void Dispose() { DestroyHandle(); }
    }
}
