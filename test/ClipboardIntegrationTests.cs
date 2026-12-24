// Only run with SelectionTests.exe --overwrite-test-clipboard. This writes real
// synthetic data. No keystrokes, interaction with other apps or original data reads.
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;

namespace DshScreenKit
{
    internal static class ClipboardIntegrationTests
    {
        private static readonly byte[] Rtf = Encoding.ASCII.GetBytes(@"{\rtf1\ansi original}" + "\0");
        private static readonly byte[] Html = Encoding.UTF8.GetBytes("<html><body>original</body></html>\0");

        internal static void Run()
        {
            var transaction = new ClipboardTransaction(new SystemClipboardAccess());
            Clipboard.Clear();
            WaitForFixture();
            var empty = ClipboardSnapshot.Capture();
            SelectionTests.Check(empty.Captured && !empty.HadContent, "empty backup");
            Put("temporary");
            SelectionTests.Check(transaction.Restore(empty, ClipboardProtection.Inspect()) &&
                !Clipboard.ContainsText(), "guarded clear");

            Console.WriteLine("PASS real clipboard empty backup and guarded clear");
            // Materialise all three formats before the test. Delayed rendering by an
            // outside clipboard viewer would legitimately invalidate a backup.
            using (var owner = new ClipboardWindow())
            {
                WriteFixture(owner.Handle, "original 多行\r\n🎯", true);
            }
            WaitForFixture();
            var snapshot = ClipboardSnapshot.Capture();
            SelectionTests.Check(snapshot.Captured && snapshot.HadContent && !snapshot.HasReduced, "native rich backup");
            Put("temporary");
            var copied = ClipboardProtection.Inspect();
            // ReadText is one nonblocking probe. The transaction polls the
            // same owner and sequence for up to 170 ms if a viewer has it.
            SelectionTests.Check(SpinWait.SpinUntil(() => ClipboardReader.ReadText(copied) == "temporary", 170),
                "Unicode reader");
            SelectionTests.Check(transaction.Restore(snapshot, copied), "rich text restore");
            ClipboardPayload[] rich;
            SelectionTests.Check(ReadText() == "original 多行\r\n🎯" &&
                ClipboardPayload.InspectAndCaptureText(ClipboardProtection.Inspect(), out rich) == ClipboardContent.Text &&
                ContainsBytes(rich, DataFormats.Rtf, Rtf) && ContainsBytes(rich, DataFormats.Html, Html),
                "Unicode, RTF and HTML payloads are retained");
            Put("new");
            SelectionTests.Check(!transaction.Restore(snapshot, copied) && ReadText() == "new", "stale restoration");
            SelectionTests.Check(ClipboardWriter.SetText("explicit\ncopy") && ReadText() == "explicit\r\ncopy",
                "explicit text copy");

            Console.WriteLine("PASS real clipboard Unicode, RTF, HTML, explicit copy and stale restore");
            var image = PinManager.MakeDevPattern(37, 19);
            SelectionTests.Check(ClipboardWriter.SetImage(image), "image copy");
            WaitForFixture();
            var picture = ClipboardSnapshot.Capture();
            Put("temporary");
            SelectionTests.Check(picture.Captured && transaction.Restore(picture, ClipboardProtection.Inspect()), "image restore");
            var restored = ClipboardReader.GetImage();
            SelectionTests.Check(restored != null && restored.PixelWidth == 37 && restored.PixelHeight == 19 &&
                Clipboard.ContainsData("PNG"), "bitmap and PNG");
            Console.WriteLine("PASS real clipboard Bitmap and PNG");
            Put("original");
            using (var transactionSource = new LocalCopy())
            using (var self = System.Diagnostics.Process.GetCurrentProcess())
            {
                var read = new ClipboardTransaction(transactionSource).Run((uint)self.Id, () => true);
                SelectionTests.Check(read.Status == SelectionStatus.Success && read.Text == "local selection" &&
                    ReadText() == "original", "local transaction with real owner " + read.Status);
            }
            Console.WriteLine("PASS real clipboard owner validation, read and restore without SendInput");
            VerifyBusyClipboard(false);
            VerifyBusyClipboard(true);
            DataObject protectedCopy = null;
            foreach (string format in new[] { "Kingsoft Data Descriptor", "WPS Spreadsheets 6.0 Format" })
            {
                protectedCopy = new DataObject();
                protectedCopy.SetData(format, new System.IO.MemoryStream(new byte[] { 1, 2, 3 }), false);
                Clipboard.SetDataObject(protectedCopy, false);
                SelectionTests.Check(ClipboardProtection.IsProtectedClipboard() && !ClipboardSnapshot.Capture().Captured &&
                    ClipboardProtection.Inspect().Sequence == 0, "protected " + format);
            }
            // Remove only our own test format.
            if (Clipboard.IsCurrent(protectedCopy))
                Clipboard.Clear();
            Console.WriteLine("PASS WPS format protection after switching owner");
        }

        private static string ReadText()
        {
            // The independent WPF assertion can race clipboard viewers even
            // after a successful write. Retry the assertion read only.
            uint stamp = ClipboardProtection.Sequence();
            for (int i = 0; ; i++)
            {
                try { return Clipboard.GetText(); }
                catch (COMException ex)
                {
                    if (ex.HResult != unchecked((int)0x800401D0) || i >= 4 || ClipboardProtection.Sequence() != stamp) throw;
                    Thread.Sleep(35);
                }
            }
        }

        private static void Put(string sample)
        {
            SelectionTests.Check(ClipboardWriter.SetText(sample), "write fixture");
            WaitForFixture();
        }

        private static void WaitForFixture()
        {
            Thread.Sleep(75);
        }

        // GlobalSize can include allocator padding after the terminator.
        private static bool ContainsBytes(ClipboardPayload[] formats, string name, byte[] expected)
        {
            uint id = (uint)DataFormats.GetDataFormat(name).Id;
            foreach (var entry in formats)
            {
                if (entry.Format != id || entry.Bytes.Length < expected.Length) continue;
                for (int i = 0; i < expected.Length; i++)
                    if (entry.Bytes[i] != expected[i]) return false;
                return true;
            }
            return false;
        }

        private static void WriteFixture(IntPtr owner, string text, bool rich)
        {
            var data = new System.Collections.Generic.List<ClipboardPayload>();
            data.Add(new ClipboardPayload(13, Encoding.Unicode.GetBytes(text + "\0")));
            if (rich) data.Add(new ClipboardPayload((uint)DataFormats.GetDataFormat(DataFormats.Rtf).Id, Rtf));
            if (rich) data.Add(new ClipboardPayload((uint)DataFormats.GetDataFormat(DataFormats.Html).Id, Html));
            SelectionTests.Check(SpinWait.SpinUntil(() => Native.OpenClipboard(owner), 1500), "fixture write lock");
            try { SelectionTests.Check(ClipboardWriter.WriteWhileOpen(data.ToArray()), "fixture write"); }
            finally { Native.CloseClipboard(); }
        }

        // Exercise the full transaction without sending a shortcut to the
        // user's foreground app. A message-only window owns this test copy.
        private sealed class LocalCopy : IClipboardAccess, IDisposable
        {
            private readonly ClipboardWindow _owner = new ClipboardWindow();
            private readonly SystemClipboardAccess _access = new SystemClipboardAccess();
            public void Dispose() { _owner.Dispose(); }
            public ClipboardStamp Inspect() { return _access.Inspect(); }
            public bool ModifiersDown() { return false; }
            public IClipboardBackup Capture(ClipboardStamp expected) { return _access.Capture(expected); }
            public bool SendCopy()
            {
                WriteFixture(_owner.Handle, "local selection", false);
                return true;
            }
            public string ReadText(ClipboardStamp expected) { return _access.ReadText(expected); }
            public void Wait(int ms) { _access.Wait(ms); }
        }

        private static void VerifyBusyClipboard(bool newCopy)
        {
            Put("before");
            var snapshot = ClipboardSnapshot.Capture();
            SelectionTests.Check(snapshot.Captured && !snapshot.HasReduced, "native plain-text backup before contention");
            Put("temporary");
            var expected = ClipboardProtection.Inspect();
            using (var ready = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            {
                bool locked = false;
                var holder = new Thread(delegate()
                {
                    var window = new System.Windows.Forms.NativeWindow();
                    window.CreateHandle(new System.Windows.Forms.CreateParams { Parent = new IntPtr(-3) });
                    try
                    {
                        for (int i = 0; i < 15 && !locked; i++)
                        {
                            locked = Native.OpenClipboard(window.Handle);
                            if (!locked) Thread.Sleep(10);
                        }
                        ready.Set();
                        if (locked) release.Wait(5000);
                    }
                    finally
                    {
                        if (locked) Native.CloseClipboard();
                        window.DestroyHandle();
                    }
                });
                holder.IsBackground = true;
                holder.Start();
                try
                {
                    SelectionTests.Check(ready.Wait(2000) && locked, "hold clipboard");
                    if (Native.OpenClipboard(IntPtr.Zero))
                    {
                        Native.CloseClipboard();
                        throw new Exception("fixture did not hold clipboard exclusively");
                    }
                    SelectionTests.Check(!ClipboardSnapshot.Capture(expected).Captured,
                        "a locked clipboard is never an empty backup");
                    // Force one genuine Windows write failure, then let another
                    // copy win before the transaction's next guarded attempt.
                    var backup = new FirstAttempt(snapshot, delegate
                    {
                        release.Set();
                        SelectionTests.Check(holder.Join(2000), "release clipboard");
                        if (newCopy) Put("new user copy");
                    });
                    bool restored = new ClipboardTransaction(new SystemClipboardAccess()).Restore(backup, expected);
                    SelectionTests.Check(backup.Attempts == 1 || !newCopy, "no second write after user copy");
                    bool correct = ReadText() == (newCopy ? "new user copy" : "before");
                    SelectionTests.Check(restored == !newCopy && correct, "contention, copy=" + newCopy +
                        " attempts=" + backup.Attempts + " restored=" + restored + " match=" + correct +
                        " originalStamp=" + expected.Sequence + " now=" + ClipboardProtection.Sequence());
                }
                finally { release.Set(); holder.Join(2000); }
            }
            Console.WriteLine("PASS real clipboard locked on first restore, concurrent copy=" + newCopy);
        }

        private sealed class FirstAttempt : IClipboardBackup
        {
            private readonly IClipboardBackup _backup;
            private readonly Action _release;
            public bool HadContent { get { return _backup.HadContent; } }
            public bool HasReduced { get { return _backup.HasReduced; } }
            internal int Attempts;
            internal FirstAttempt(IClipboardBackup backup, Action release) { _backup = backup; _release = release; }
            public bool TryRestore(ClipboardStamp expected, bool reduced)
            {
                Attempts++;
                bool success = _backup.TryRestore(expected, reduced);
                if (Attempts == 1)
                {
                    SelectionTests.Check(!success, "lock must prevent first write");
                    _release();
                }
                return success;
            }
        }
    }
}
