// Narrow x64 COM bridge for Windows Media Foundation and Core Audio.
// Slots include IUnknown and inherited methods, as in the Windows SDK C vtables.
using System;
using System.Runtime.InteropServices;

namespace DshGlobalSelection
{
    internal static class RecordingCom
    {
        public static T Method<T>(IntPtr obj, int slot) where T : class
        {
            if (obj == IntPtr.Zero) throw new ObjectDisposedException(typeof(T).Name);
            IntPtr address = Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        public static void Check(int hr)
        {
            if (hr < 0) Marshal.ThrowExceptionForHR(hr, new IntPtr(-1));
        }

        public static void Release(ref IntPtr obj)
        {
            if (obj == IntPtr.Zero) return;
            Marshal.Release(obj);
            obj = IntPtr.Zero;
        }

        public delegate int Simple(IntPtr self);
        public delegate int SetInt(IntPtr self, int value);
        public delegate int GetInt(IntPtr self, out int value);
        public delegate int GetPtr(IntPtr self, out IntPtr value);
    }
}
