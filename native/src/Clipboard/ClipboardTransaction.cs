using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace DshScreenKit
{
    internal interface IClipboardBackup
    {
        bool HadContent { get; }
        bool HasReduced { get; }
        bool TryRestore(ClipboardStamp expected, bool reduced);
    }

    internal interface IClipboardAccess
    {
        ClipboardStamp Inspect();
        bool ModifiersDown();
        IClipboardBackup Capture(ClipboardStamp expected);
        bool SendCopy();
        string ReadText(ClipboardStamp expected);
        void Wait(int milliseconds);
    }

    internal sealed class SystemClipboardAccess : IClipboardAccess
    {
        public ClipboardStamp Inspect() { return ClipboardProtection.Inspect(); }
        public bool ModifiersDown() { return Native.AnyModifierDown(); }
        public IClipboardBackup Capture(ClipboardStamp expected)
        {
            var snapshot = ClipboardSnapshot.Capture(expected);
            return snapshot.Captured ? snapshot : null;
        }
        public bool SendCopy() { return Native.SendCtrlC(); }
        public string ReadText(ClipboardStamp expected) { return ClipboardReader.ReadText(expected); }
        public void Wait(int milliseconds) { Thread.Sleep(milliseconds); }
    }

    // A single STA owns both the backup and the cleanup. Cancellation may prevent
    // sending Ctrl+C or returning a result. It cannot interrupt a pending restore.
    internal sealed class ClipboardTransaction
    {
        private readonly IClipboardAccess _access;
        internal ClipboardTransaction(IClipboardAccess access) { _access = access; }

        internal SelectionResult Run(uint targetPid, Func<bool> current)
        {
            if (targetPid == 0 || !current()) return SelectionResult.Miss(SelectionStatus.Cancelled);
            for (int i = 0; i < 8 && _access.ModifiersDown() && current(); i++) _access.Wait(15);
            if (_access.ModifiersDown() || !current()) return SelectionResult.Miss(SelectionStatus.Blocked);

            var original = _access.Inspect();
            if (original.Sequence == 0) return SelectionResult.Miss(SelectionStatus.Blocked);
            var backup = _access.Capture(original);
            if (backup == null || !original.Matches(_access.Inspect()) || _access.ModifiersDown() || !current())
                return SelectionResult.Miss(SelectionStatus.Blocked);
            if (!_access.SendCopy()) return SelectionResult.Miss(SelectionStatus.ProviderError);

            var timer = Stopwatch.StartNew();
            ClipboardStamp copy = default(ClipboardStamp);
            string text = "";
            bool restored = false;
            try
            {
                long changedAt = 0;
                for (int i = 0; i < 80 && timer.ElapsedMilliseconds < 400; i++)
                {
                    if (i != 0) _access.Wait(5);
                    var stamp = _access.Inspect();
                    if (copy.Sequence == 0)
                    {
                        if (original.Matches(stamp)) continue;
                        if (stamp.Sequence == original.Sequence || !stamp.IsFrom(targetPid))
                            return SelectionResult.Miss(SelectionStatus.Stale);
                        // Pin the very first change. Never advance the expected
                        // sequence, even for another copy from the same window.
                        copy = stamp;
                        changedAt = timer.ElapsedMilliseconds;
                    }
                    if (!copy.Matches(stamp)) return SelectionResult.Miss(SelectionStatus.Stale);
                    if (!current()) break;
                    text = _access.ReadText(copy);
                    if (!copy.Matches(_access.Inspect())) return SelectionResult.Miss(SelectionStatus.Stale);
                    if (!string.IsNullOrEmpty(text) || timer.ElapsedMilliseconds - changedAt > 170) break;
                }
            }
            finally
            {
                if (copy.Sequence != 0)
                {
                    _access.Wait(6);
                    restored = Restore(backup, copy);
                }
            }
            if (!current()) return SelectionResult.Miss(SelectionStatus.Cancelled);
            if (copy.Sequence != 0 && !restored && !copy.Matches(_access.Inspect()))
                return SelectionResult.Miss(SelectionStatus.Stale);
            return SelectionResult.FromText(ClipboardReader.NormalizeText(text), "clipboard");
        }

        internal bool Restore(IClipboardBackup backup, ClipboardStamp expected)
        {
            if (backup == null || expected.Sequence == 0) return false;
            int full = backup.HadContent ? 4 : 5;
            int total = full + (backup.HasReduced ? 6 : 0);
            for (int i = 0; i < total; i++)
            {
                // Recheck on every retry, including clear and the first reduced attempt.
                if (!expected.Matches(_access.Inspect())) return false;
                try
                {
                    if (backup.TryRestore(expected, i >= full)) return true;
                }
                catch (ExternalException) { }
                if (i + 1 < total) _access.Wait(20 + (i >= full ? i - full : i) * 15);
            }
            Log.Warn("clipboard restore failed after retries");
            return false;
        }
    }
}
