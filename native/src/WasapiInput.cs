using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Com = DshGlobalSelection.RecordingCom;

namespace DshGlobalSelection
{
    // Shared mode, native mix format. The only difference between the two
    // sources is the endpoint direction and the render-loopback flag.
    internal sealed class WasapiInput : IRecordingAudio
    {
        private readonly bool _microphone;
        private IntPtr _client, _capture;
        private bool _running, _float;
        private int _channels, _rate, _bits;
        private float[] _values;
        private byte[] _pcm;
        public string EndpointId { get; private set; }

        public static IRecordingAudio Open(bool microphone, string id)
        {
            return new WasapiInput(microphone, id);
        }

        public static List<RecordingDevice> Devices(bool microphone)
        {
            var devices = new List<RecordingDevice>();
            IntPtr enumerator = Enumerator(), collection = IntPtr.Zero;
            try
            {
                Com.Check(Com.Method<EnumFn>(enumerator, 3)(enumerator, microphone ? 1 : 0, 1, out collection));
                int count;
                Com.Check(Com.Method<Com.GetInt>(collection, 3)(collection, out count));
                for (int i = 0; i < count; i++)
                {
                    IntPtr device = IntPtr.Zero;
                    try
                    {
                        Com.Check(Com.Method<ItemFn>(collection, 4)(collection, i, out device));
                        devices.Add(new RecordingDevice(DeviceId(device), FriendlyName(device)));
                    }
                    catch (COMException) { } // device removed during enumeration
                    finally { Com.Release(ref device); }
                }
                return devices;
            }
            finally { Com.Release(ref collection); Com.Release(ref enumerator); }
        }

        private static string DeviceId(IntPtr device)
        {
            IntPtr id;
            Com.Check(Com.Method<Com.GetPtr>(device, 5)(device, out id));
            try { return Marshal.PtrToStringUni(id); }
            finally { Marshal.FreeCoTaskMem(id); }
        }

        private static string FriendlyName(IntPtr device)
        {
            IntPtr store;
            Com.Check(Com.Method<ItemFn>(device, 4)(device, 0, out store));
            var name = new PropertyKey { Id = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Index = 14 };
            var value = new PropVariant();
            try
            {
                Com.Check(Com.Method<GetPropertyFn>(store, 5)(store, ref name, out value));
                return value.Type == 31 ? Marshal.PtrToStringUni(value.String) : DeviceId(device);
            }
            finally { PropVariantClear(ref value); Com.Release(ref store); }
        }

        private static IntPtr Enumerator()
        {
            Guid cls = new Guid("bcde0395-e52f-467c-8e3d-c4579291692e");
            Guid iid = new Guid("a95664d2-9614-4f35-a746-de8db63617e6");
            IntPtr value;
            Com.Check(CoCreateInstance(ref cls, IntPtr.Zero, 1, ref iid, out value));
            return value;
        }

        private WasapiInput(bool microphone, string id)
        {
            _microphone = microphone;
            IntPtr enumerator = IntPtr.Zero, device = IntPtr.Zero, format = IntPtr.Zero;
            try
            {
                enumerator = Enumerator();
                if (string.IsNullOrEmpty(id))
                    Com.Check(Com.Method<DefaultFn>(enumerator, 4)(enumerator, microphone ? 1 : 0, 0, out device));
                else
                    Com.Check(Com.Method<DeviceFn>(enumerator, 5)(enumerator, id, out device));
                EndpointId = DeviceId(device);
                Guid clientId = new Guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2");
                Com.Check(Com.Method<ActivateFn>(device, 3)(device, ref clientId, 23, IntPtr.Zero, out _client));
                Com.Check(Com.Method<Com.GetPtr>(_client, 8)(_client, out format));
                _channels = Marshal.ReadInt16(format, 2);
                _rate = Marshal.ReadInt32(format, 4);
                _bits = Marshal.ReadInt16(format, 14);
                int tag = (ushort)Marshal.ReadInt16(format, 0);
                if (tag == 0xfffe && Marshal.ReadInt16(format, 16) >= 22) tag = Marshal.ReadInt32(format, 24);
                _float = tag == 3;
                if ((_float ? _bits != 32 : tag != 1 || (_bits != 16 && _bits != 24 && _bits != 32))
                    || _channels < 1 || _channels > 32 || _rate < 8000 || _rate > 384000 ||
                    Marshal.ReadInt16(format, 12) != _channels * (_bits / 8))
                    throw new NotSupportedException("Unsupported mix format");
                // AUDCLNT_STREAMFLAGS_LOOPBACK only applies to render endpoints.
                Com.Check(Com.Method<InitFn>(_client, 3)(_client, 0, microphone ? 0 : 0x20000,
                    Mp4Writer.Second, 0, format, IntPtr.Zero));
                Guid captureId = new Guid("c8adbd64-e71e-48a0-a4de-185c395cd317");
                Com.Check(Com.Method<ServiceFn>(_client, 14)(_client, ref captureId, out _capture));
            }
            catch (Exception ex) { Dispose(); throw new AudioDeviceException(microphone, ex); }
            finally
            {
                if (format != IntPtr.Zero) Marshal.FreeCoTaskMem(format);
                Com.Release(ref device); Com.Release(ref enumerator);
            }
        }

        public void Start()
        {
            try
            {
                Com.Check(Com.Method<Com.Simple>(_client, 10)(_client));
                _running = true;
            }
            catch (Exception ex) { throw new AudioDeviceException(_microphone, ex); }
        }

        public void Drain(AudioTrack track)
        {
            ReadPackets(track);
        }

        // A null destination is used by the opt-in connection test. Only
        // packet counts leave WASAPI, no samples are read into the helper.
        internal int ReadPackets(AudioTrack track)
        {
            int count = 0;
            try
            {
                var pending = Com.Method<Com.GetInt>(_capture, 5);
                var acquire = Com.Method<BufferFn>(_capture, 3);
                var release = Com.Method<Com.SetInt>(_capture, 4);
                for (int packet = 0; packet < 128; packet++)
                {
                    int frames, flags;
                    Com.Check(pending(_capture, out frames));
                    if (frames == 0) break;
                    IntPtr ptr;
                    long devicePosition, timestamp;
                    int hr = acquire(_capture, out ptr, out frames, out flags, out devicePosition, out timestamp);
                    Com.Check(hr);
                    if (frames <= 0) break;
                    try
                    {
                        count++;
                        if (track == null) continue;
                        long now = RecordingTime.Now;
                        if ((flags & 4) != 0 || timestamp <= 0 || Math.Abs(now - timestamp) > 2 * Mp4Writer.Second)
                            timestamp = now - (long)frames * Mp4Writer.Second / _rate;
                        float[] data = null;
                        if ((flags & 2) == 0 && ptr != IntPtr.Zero) data = Samples(ptr, checked(frames * _channels));
                        track.Append(timestamp, data, frames, _rate, _channels);
                    }
                    finally { Com.Check(release(_capture, frames)); }
                }
                return count;
            }
            catch (Exception ex) { throw new AudioDeviceException(_microphone, ex); }
        }

        private float[] Samples(IntPtr data, int count)
        {
            if (_values == null || _values.Length < count) _values = new float[count];
            if (_float) Marshal.Copy(data, _values, 0, count);
            else
            {
                int stride = _bits / 8;
                int size = checked(count * stride);
                if (_pcm == null || _pcm.Length < size) _pcm = new byte[size];
                Marshal.Copy(data, _pcm, 0, size);
                for (int i = 0, j = 0; i < count; i++, j += stride)
                {
                    int value = _pcm[j] | (_pcm[j + 1] << 8);
                    if (stride >= 3) value |= _pcm[j + 2] << 16;
                    if (stride == 4) value |= _pcm[j + 3] << 24;
                    _values[i] = (value << (32 - _bits)) / 2147483648f;
                }
            }
            return _values;
        }

        public void Dispose()
        {
            if (_running) { Com.Method<Com.Simple>(_client, 11)(_client); _running = false; }
            Com.Release(ref _capture);
            Com.Release(ref _client);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey { public Guid Id; public int Index; }
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct PropVariant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public IntPtr String; }
        private delegate int EnumFn(IntPtr self, int flow, uint state, out IntPtr devices);
        private delegate int ItemFn(IntPtr self, int index, out IntPtr item);
        private delegate int GetPropertyFn(IntPtr self, ref PropertyKey key, out PropVariant value);
        private delegate int DefaultFn(IntPtr self, int flow, int role, out IntPtr device);
        private delegate int DeviceFn(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string id, out IntPtr device);
        private delegate int ActivateFn(IntPtr self, ref Guid iid, int context, IntPtr activation, out IntPtr client);
        private delegate int InitFn(IntPtr self, int mode, int flags, long duration, long period, IntPtr format, IntPtr session);
        private delegate int ServiceFn(IntPtr self, ref Guid iid, out IntPtr service);
        private delegate int BufferFn(IntPtr self, out IntPtr data, out int frames, out int flags, out long position, out long timestamp);
        [DllImport("ole32.dll")] private static extern int CoCreateInstance(ref Guid cls, IntPtr outer, int context, ref Guid iid, out IntPtr instance);
        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
    }
}
