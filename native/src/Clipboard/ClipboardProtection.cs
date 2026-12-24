using System;
using System.Windows;

namespace DshScreenKit
{
    // An unreadable sequence, a changing owner or a protected format is
    // never permission to read or replace anything.
    internal struct ClipboardStamp
    {
        internal readonly uint Sequence, OwnerPid;
        internal readonly IntPtr Owner;

        internal ClipboardStamp(uint sequence, IntPtr owner, uint pid)
        {
            Sequence = sequence;
            Owner = owner;
            OwnerPid = pid;
        }

        internal bool Matches(ClipboardStamp other)
        {
            return Sequence != 0 && Sequence == other.Sequence && Owner == other.Owner && OwnerPid == other.OwnerPid;
        }

        internal bool IsFrom(uint targetPid)
        {
            return Sequence != 0 && Owner != IntPtr.Zero && targetPid != 0 && OwnerPid == targetPid;
        }
    }

    internal static class ClipboardProtection
    {
        public static uint Sequence()
        {
            try { return Native.GetClipboardSequenceNumber(); } catch { return 0; }
        }

        // Only inspect metadata. WPS cell data can outlive the foreground
        // WPS window. Flushing a cloned WPS object can crash inside OLE.
        private static bool ProtectedOwnerOrFormat(uint pid)
        {
            string owner = Native.ProcessNameOfPid(pid);
            return (pid != 0 && string.IsNullOrEmpty(owner)) || AppRules.IsWpsProcess(owner)
                || Native.IsClipboardFormatAvailable((uint)DataFormats.GetDataFormat("WPS Spreadsheets 6.0 Format").Id)
                || Native.IsClipboardFormatAvailable((uint)DataFormats.GetDataFormat("Kingsoft Data Descriptor").Id);
        }

        public static bool IsProtectedClipboard() { return Inspect().Sequence == 0; }

        internal static ClipboardStamp Inspect()
        {
            try
            {
                uint sequence = Sequence();
                if (sequence == 0) return default(ClipboardStamp);
                IntPtr owner = Native.GetClipboardOwner();
                uint pid = owner == IntPtr.Zero ? 0 : Native.PidOfWindow(owner);
                if ((owner != IntPtr.Zero && pid == 0) || ProtectedOwnerOrFormat(pid) ||
                    owner != Native.GetClipboardOwner() || sequence != Sequence()) return default(ClipboardStamp);
                return new ClipboardStamp(sequence, owner, pid);
            }
            catch { return default(ClipboardStamp); }
        }
    }
}
