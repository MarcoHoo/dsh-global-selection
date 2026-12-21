using System;
using System.Runtime.InteropServices;
using Com = DshGlobalSelection.RecordingCom;

namespace DshGlobalSelection
{
    // All MF operations, including shutdown, run on one MTA worker. A synchronous
    // sink writer applies backpressure; the producer skips late frames instead of
    // growing an unbounded queue of desktop copies.
    internal sealed class Mp4Writer : IDisposable
    {
        public const int AudioRate = 48000;
        public const long Second = TimeSpan.TicksPerSecond;
        private readonly VideoFormat _format;
        private bool _started;
        private IntPtr _sink;
        private int _video, _audio = -1;
        public int Frames { get; private set; }

        public Mp4Writer(string path, VideoFormat format, bool audio, bool hardware)
        {
            _format = format;
            IntPtr attributes = IntPtr.Zero;
            try
            {
                Com.Check(MFStartup(0x20070, 0));
                _started = true;
                Com.Check(MFCreateAttributes(out attributes, 1));
                Set(attributes, EnableHardware, hardware ? 1 : 0);
                Com.Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, attributes, out _sink));
                _video = AddStream(false);
                if (audio) _audio = AddStream(true);
                Com.Check(Com.Method<Com.Simple>(_sink, 5)(_sink)); // BeginWriting
            }
            catch { Dispose(); throw; }
            finally { Com.Release(ref attributes); }
        }

        private int AddStream(bool audio)
        {
            IntPtr input = IntPtr.Zero, output = IntPtr.Zero;
            try
            {
                Com.Check(MFCreateMediaType(out output));
                Com.Check(MFCreateMediaType(out input));
                if (audio) { AudioType(output, true); AudioType(input, false); }
                else { VideoType(output, true); VideoType(input, false); }
                int index;
                Com.Check(Com.Method<AddStreamFn>(_sink, 3)(_sink, output, out index));
                Com.Check(Com.Method<SetInputFn>(_sink, 4)(_sink, index, input, IntPtr.Zero));
                return index;
            }
            finally { Com.Release(ref input); Com.Release(ref output); }
        }

        private void VideoType(IntPtr type, bool encoded)
        {
            Set(type, MajorType, Video);
            Set(type, Subtype, encoded ? H264 : Rgb32);
            Set(type, InterlaceMode, 2); // progressive
            Pair(type, FrameSize, _format.Width, _format.Height);
            Pair(type, FrameRate, VideoFormat.Fps, 1);
            Pair(type, PixelAspect, 1, 1);
            if (encoded) Set(type, AverageBitrate, _format.Bitrate);
            else Set(type, DefaultStride, _format.Width * 4);
        }

        private static void AudioType(IntPtr type, bool encoded)
        {
            Set(type, MajorType, Audio);
            Set(type, Subtype, encoded ? Aac : Pcm);
            Set(type, Channels, 2);
            Set(type, SamplesPerSecond, AudioRate);
            Set(type, Bits, 16);
            Set(type, BytesPerSecond, encoded ? 20000 : AudioRate * 4);
            if (!encoded) Set(type, Alignment, 4);
        }

        public void VideoFrame(IntPtr data, long time, long duration)
        {
            if (data == IntPtr.Zero) throw new ArgumentNullException("data");
            Write(_video, data, null, checked(_format.Width * _format.Height * 4), time, duration);
            Frames++;
        }

        public void AudioFrames(short[] samples, int frames, long first)
        {
            if (_audio < 0 || frames < 1 || frames > samples.Length / 2) throw new ArgumentException("Audio buffer");
            long time = AudioTime(first);
            Write(_audio, IntPtr.Zero, samples, frames * 4, time, AudioTime(first + frames) - time);
        }

        public static long AudioTime(long frames) { return frames * Second / AudioRate; }

        private void Write(int stream, IntPtr image, short[] pcm, int bytes, long time, long duration)
        {
            IntPtr buffer = IntPtr.Zero, sample = IntPtr.Zero, dst;
            try
            {
                Com.Check(MFCreateMemoryBuffer(bytes, out buffer));
                Com.Check(Com.Method<LockFn>(buffer, 3)(buffer, out dst, IntPtr.Zero, IntPtr.Zero));
                try
                {
                    if (pcm != null) Marshal.Copy(pcm, 0, dst, bytes / 2);
                    else CopyMemory(dst, image, new UIntPtr((uint)bytes));
                }
                finally { Com.Check(Com.Method<Com.Simple>(buffer, 4)(buffer)); }
                Com.Check(Com.Method<Com.SetInt>(buffer, 6)(buffer, bytes));
                Com.Check(MFCreateSample(out sample));
                Com.Check(Com.Method<AddBufferFn>(sample, 42)(sample, buffer));
                Com.Check(Com.Method<SetTimeFn>(sample, 36)(sample, time));
                Com.Check(Com.Method<SetTimeFn>(sample, 38)(sample, duration));
                Com.Check(Com.Method<WriteSampleFn>(_sink, 6)(_sink, stream, sample));
            }
            finally { Com.Release(ref sample); Com.Release(ref buffer); }
        }

        public void Finish()
        {
            if (Frames == 0) throw new InvalidOperationException("No frame to finalize.");
            Com.Check(Com.Method<Com.Simple>(_sink, 11)(_sink)); // Finalize (synchronous)
        }

        public void Dispose()
        {
            Com.Release(ref _sink);
            if (_started) { _started = false; MFShutdown(); }
        }

        private static void Set(IntPtr type, Guid attr, Guid value)
        {
            Com.Check(Com.Method<SetGuidFn>(type, 24)(type, ref attr, ref value));
        }

        private static void Set(IntPtr type, Guid attr, int value)
        {
            Com.Check(Com.Method<Set32Fn>(type, 21)(type, ref attr, value));
        }

        private static void Pair(IntPtr type, Guid attr, int a, int b)
        {
            Com.Check(Com.Method<Set64Fn>(type, 22)(type, ref attr, ((long)a << 32) | (uint)b));
        }

        // mfapi.h, mfobjects.h, mfreadwrite.h, mmreg.h
        private static readonly Guid EnableHardware = new Guid("a634a91c-822b-41b9-a494-4de4643612b0");
        private static readonly Guid MajorType = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        private static readonly Guid Subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        private static readonly Guid Video = new Guid("73646976-0000-0010-8000-00aa00389b71");
        private static readonly Guid Audio = new Guid("73647561-0000-0010-8000-00aa00389b71");
        private static readonly Guid H264 = new Guid("34363248-0000-0010-8000-00aa00389b71");
        private static readonly Guid Rgb32 = new Guid("00000016-0000-0010-8000-00aa00389b71");
        private static readonly Guid Pcm = new Guid("00000001-0000-0010-8000-00aa00389b71");
        private static readonly Guid Aac = new Guid("00001610-0000-0010-8000-00aa00389b71");
        private static readonly Guid InterlaceMode = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        private static readonly Guid FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        private static readonly Guid FrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        private static readonly Guid PixelAspect = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
        private static readonly Guid AverageBitrate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        private static readonly Guid DefaultStride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        private static readonly Guid Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        private static readonly Guid SamplesPerSecond = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        private static readonly Guid Bits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        private static readonly Guid BytesPerSecond = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        private static readonly Guid Alignment = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d");

        private delegate int SetGuidFn(IntPtr self, ref Guid attr, ref Guid value);
        private delegate int Set32Fn(IntPtr self, ref Guid attr, int value);
        private delegate int Set64Fn(IntPtr self, ref Guid attr, long value);
        private delegate int AddStreamFn(IntPtr self, IntPtr media, out int stream);
        private delegate int SetInputFn(IntPtr self, int stream, IntPtr media, IntPtr props);
        private delegate int LockFn(IntPtr self, out IntPtr address, IntPtr max, IntPtr length);
        private delegate int AddBufferFn(IntPtr self, IntPtr buffer);
        private delegate int SetTimeFn(IntPtr self, long time);
        private delegate int WriteSampleFn(IntPtr self, int stream, IntPtr sample);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFStartup(int version, int flags);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFShutdown();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateAttributes(out IntPtr attributes, int count);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateMediaType(out IntPtr type);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateMemoryBuffer(int bytes, out IntPtr buffer);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("mfplat.dll", ExactSpelling = true)] private static extern int MFCreateSample(out IntPtr sample);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int MFCreateSinkWriterFromURL(string url, IntPtr byteStream, IntPtr attributes, out IntPtr sink);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
        private static extern void CopyMemory(IntPtr dst, IntPtr src, UIntPtr size);
    }
}
