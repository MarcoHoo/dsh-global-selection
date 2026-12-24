// The automatic suite never reads or writes the desktop clipboard.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace DshScreenKit
{
    internal static class ClipboardTests
    {
        private static void Check(bool ok, string message) { SelectionTests.Check(ok, message); }

        private sealed class Fake : IClipboardAccess, IClipboardBackup
        {
            internal ClipboardStamp Stamp = new ClipboardStamp(101, new IntPtr(88), 50);
            internal bool Current = true, Holding, Unreadable, SendFailed, NoChange, NoText, ThrowRead, Empty;
            internal int Copies, Reads, Attempts, Writes, Failures, Reduced;
            internal string Content = "A";
            internal Action OnCapture, OnCopy, OnRead, OnRetry;
            public bool HadContent { get { return !Empty; } }
            public bool HasReduced { get { return !Empty; } }
            public ClipboardStamp Inspect() { return Stamp; }
            public bool ModifiersDown() { return Holding; }
            public IClipboardBackup Capture(ClipboardStamp stamp)
            {
                if (OnCapture != null) OnCapture();
                return Unreadable ? null : this;
            }

            public bool SendCopy()
            {
                Copies++;
                if (SendFailed) return false;
                if (!NoChange)
                {
                    Content = "B";
                    Stamp = new ClipboardStamp(102, new IntPtr(99), 42);
                }
                if (OnCopy != null) OnCopy();
                return true;
            }

            public string ReadText(ClipboardStamp expected)
            {
                Reads++;
                if (OnRead != null) OnRead();
                if (ThrowRead) throw new InvalidOperationException();
                return NoText ? "" : " B\r\nC\0 ";
            }

            public bool TryRestore(ClipboardStamp expected, bool reduced)
            {
                Check(Stamp.Matches(expected), "unguarded write");
                Attempts++;
                if (reduced) Reduced++;
                if (Attempts <= Failures) throw new COMException();
                Content = Empty ? "" : "A";
                Stamp = new ClipboardStamp(103, new IntPtr(12), 10);
                Writes++;
                return true;
            }

            public void Wait(int ms)
            {
                if (ms >= 20 && OnRetry != null) OnRetry();
            }

            internal void CopyAgain()
            {
                Content = "user copy";
                Stamp = new ClipboardStamp(103, new IntPtr(99), 42);
            }

            internal SelectionResult Run()
            {
                return new ClipboardTransaction(this).Run(42, () => Current);
            }
        }

        internal static void Run()
        {
            var test = new Fake();
            var good = test.Run();
            Check(good.Status == SelectionStatus.Success && good.Text == "B\nC" &&
                test.Content == "A" && test.Copies == 1 && test.Writes == 1, "read, normalize, restore");
            test = new Fake { Failures = 4 };
            Check(test.Run().Status == SelectionStatus.Success && test.Reduced == 1 && test.Content == "A", "reduced fallback");
            test = new Fake { Empty = true };
            Check(test.Run().Status == SelectionStatus.Success && test.Content == "", "restore empty");
            test = new Fake { NoText = true };
            Check(test.Run().Text == "" && test.Content == "A", "no text is not a successful copy");
            test = new Fake { NoChange = true };
            Check(test.Run().Text == "" && test.Reads == 0 && test.Writes == 0, "unchanged clipboard");
            test = new Fake { SendFailed = true };
            Check(test.Run().Text == "" && test.Reads == 0 && test.Writes == 0 && test.Copies == 1, "send failure");

            foreach (var blocked in new[] {
                new Fake { Holding = true }, new Fake { Current = false }, new Fake { Unreadable = true },
                new Fake { Stamp = default(ClipboardStamp) }
            })
            {
                Check(blocked.Run().Text == "" && blocked.Copies == 0 && blocked.Writes == 0, "blocked before capture");
            }
            foreach (string change in new[] { "cancel", "copy", "protected", "modifier" })
            {
                test = new Fake();
                test.OnCapture = () => {
                    if (change == "copy") test.CopyAgain();
                    if (change == "cancel") test.Current = false;
                    if (change == "protected") test.Stamp = default(ClipboardStamp);
                    if (change == "modifier") test.Holding = true;
                };
                Check(test.Run().Text == "" && test.Copies == 0 && test.Writes == 0, "changed before send " + change);
            }
            test = new Fake();
            test.OnCopy = () => test.Current = false;
            Check(test.Run().Status == SelectionStatus.Cancelled && test.Reads == 0 && test.Content == "A",
                "cancellation after send still restores");
            test = new Fake { ThrowRead = true };
            bool failed = false;
            try { test.Run(); } catch (InvalidOperationException) { failed = true; }
            Check(failed && test.Content == "A", "read exception still restores");
            test = new Fake();
            test.OnCopy = () => test.Stamp = new ClipboardStamp(102, new IntPtr(89), 88);
            Check(test.Run().Text == "" && test.Reads == 0 && test.Writes == 0, "different process owns first change");
            test = new Fake();
            test.OnRead = test.CopyAgain;
            Check(test.Run().Text == "" && test.Content == "user copy" && test.Writes == 0, "new copy during read");
            Console.WriteLine("PASS transactional copy, empty and non-text, modifiers, protected, cancellation and read failures");

            foreach (bool empty in new[] { false, true })
            {
                // Interfere before every possible retry, especially the full -> reduced boundary.
                for (int attempt = 1; attempt < (empty ? 5 : 10); attempt++)
                {
                    test = new Fake { Failures = 10, Empty = empty };
                    test.OnRetry = () => { if (test.Attempts == attempt) test.CopyAgain(); };
                    var result = test.Run();
                    Check(result.Text == "" && test.Attempts == attempt && test.Writes == 0 &&
                        test.Content == "user copy", "preserve same-owner copy on retry " + attempt);
                }
            }
            foreach (var replacement in new[] {
                default(ClipboardStamp), new ClipboardStamp(102, new IntPtr(99), 1),
                new ClipboardStamp(102, new IntPtr(86), 42), new ClipboardStamp(102, IntPtr.Zero, 0)
            })
            {
                test = new Fake { Failures = 1 };
                test.OnRetry = () => test.Stamp = replacement;
                Check(test.Run().Text == "" && test.Attempts == 1 && test.Writes == 0, "owner/protection changed");
            }
            Console.WriteLine("PASS every full, reduced and empty restore retry preserves newer content");
            Timeouts();
        }

        private static void Timeouts()
        {
            var request = new SelectionRequest { Trigger = CaptureTrigger.Hotkey, ProcessName = "fixture", Pid = 42 };
            foreach (bool afterSend in new[] { false, true })
            using (var gate = new ManualResetEventSlim())
            using (var entered = new ManualResetEventSlim())
            {
                var test = new Fake();
                Action stall = () => { entered.Set(); gate.Wait(3000); };
                if (afterSend) test.OnCopy = stall; else test.OnCapture = stall;
                var copy = new ClipboardFallback(test, 250);
                var running = copy.ReadAsync(request, () => true);
                Check(entered.Wait(2000) && copy.BlocksReadOnly, "active transaction");
                Check(copy.ReadAsync(request, () => true).Result.Status == SelectionStatus.Busy, "no parallel copy");
                Check(running.Result.Status == SelectionStatus.Timeout && !copy.BlocksReadOnly, "read-only available");
                Check(copy.ReadAsync(request, () => true).Result.Status == SelectionStatus.Busy, "pending restore still exclusive");
                gate.Set();
                Check(SpinWait.SpinUntil(() => copy.ReadAsync(request, () => false).Result.Status == SelectionStatus.Cancelled, 2000),
                    "STA released");
                Check(test.Copies == (afterSend ? 1 : 0) && test.Content == "A", "no late copy / cleanup");
            }
            var fake = new Fake { ThrowRead = true };
            var fallback = new ClipboardFallback(fake);
            Check(fallback.ReadAsync(request, () => true).Result.Status == SelectionStatus.ProviderError &&
                fake.Content == "A" && !fallback.BlocksReadOnly, "STA exception");
            request.Trigger = CaptureTrigger.Drag;
            Check(fallback.ReadAsync(request, () => true).Result.Status == SelectionStatus.Blocked, "automatic fallback denied");
            request.Trigger = CaptureTrigger.Hotkey;
            request.ProcessName = "WPS";
            Check(fallback.ReadAsync(request, () => true).Result.Status == SelectionStatus.Blocked && fake.Copies == 1,
                "WPS fallback denied");
            Console.WriteLine("PASS exclusive STA, timeouts before/after copy, recovery and exceptions");
        }
    }
}
