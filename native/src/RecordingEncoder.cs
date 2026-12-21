// The Media Foundation platform and some hardware encoders retain kernel
// handles across shutdown cycles. Keep their lifetime to one movie. This
// process has no capture or device commands, just one read-only sample slot.
using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DshGlobalSelection
{
    internal sealed class RecordingEncoder : IRecordingWriter
    {
        public const string Argument = "--mp4-encoder";
        private const int Header = 16, MaxAudioFrames = 960;
        private const uint FileMapRead = 4;
        private readonly BlockingCollection<string> _replies = new BlockingCollection<string>();
        private readonly int _bytes;
        private readonly IntPtr _slot;
        private MemoryMappedFile _mapping;
        private MemoryMappedViewAccessor _view;
        private Process _process;
        private bool _faulted;
        public int Frames { get; private set; }

        public RecordingEncoder(string path, VideoFormat format, bool audio)
        {
            try
            {
                _bytes = checked(format.Width * format.Height * 4);
                _mapping = MemoryMappedFile.CreateNew(null, Header + Math.Max(_bytes, MaxAudioFrames * 4));
                _view = _mapping.CreateViewAccessor();
                _slot = _view.SafeMemoryMappedViewHandle.DangerousGetHandle();
                _process = Process.Start(new ProcessStartInfo(typeof(RecordingEncoder).Assembly.Location, Argument)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                });
                _process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    _replies.Add(e.Data ?? "eof");
                };
                _process.BeginOutputReadLine();
                _process.BeginErrorReadLine();
                // An unnamed mapping, readable only through the handle given to
                // this child. No frames on disk, no public pipe or command line data.
                IntPtr handle;
                if (!DuplicateHandle(new IntPtr(-1), _mapping.SafeMemoryMappedFileHandle.DangerousGetHandle(),
                    _process.Handle, out handle, FileMapRead, false, 0)) throw new Win32Exception();
                Request(string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3} {4}", handle.ToInt64(),
                    format.Width, format.Height, audio ? 1 : 0, Convert.ToBase64String(Encoding.UTF8.GetBytes(path))));
            }
            catch { Dispose(); throw; }
        }

        // Acknowledge each copy before reusing the slot. This bounds both memory
        // and latency when the GPU or the file system is slower than capture.
        private void Request(string command)
        {
            if (_faulted) throw new IOException("MP4 encoder unavailable");
            _faulted = true;
            _process.StandardInput.WriteLine(command);
            string reply;
            if (!_replies.TryTake(out reply, 8000)) throw new TimeoutException("MP4 encoder");
            if (reply != "ok") throw new IOException("MP4 encoder: " + reply);
            _faulted = false;
        }

        public void VideoFrame(IntPtr data, long time, long duration)
        {
            if (_faulted) throw new IOException("MP4 encoder unavailable");
            if (data == IntPtr.Zero) throw new ArgumentNullException("data");
            Marshal.WriteInt64(_slot, time);
            Marshal.WriteInt64(_slot, 8, duration);
            CopyMemory(IntPtr.Add(_slot, Header), data, new UIntPtr((uint)_bytes));
            Request("v");
            Frames++;
        }

        public void AudioFrames(short[] pcm, int frames, long first)
        {
            if (_faulted) throw new IOException("MP4 encoder unavailable");
            if (frames <= 0 || frames > MaxAudioFrames) throw new ArgumentOutOfRangeException("frames");
            Marshal.WriteInt64(_slot, first);
            Marshal.WriteInt32(_slot, 8, frames);
            Marshal.Copy(pcm, 0, IntPtr.Add(_slot, Header), frames * 2);
            Request("a");
        }

        public void Finish(long elapsed = 0) { Request("end"); }

        public void Dispose()
        {
            if (_process != null)
            {
                try
                {
                    try { _process.StandardInput.Close(); } catch (IOException) { }
                    if (!_process.WaitForExit(1500))
                    {
                        _process.Kill();
                        _process.WaitForExit(500);
                    }
                    if (_process.HasExited) _process.WaitForExit(); // drain async responses
                }
                catch (Exception ex) { Log.Exception("MP4 worker exit", ex); }
                finally { _process.Dispose(); _process = null; }
            }
            if (_view != null) { _view.Dispose(); _view = null; }
            if (_mapping != null) { _mapping.Dispose(); _mapping = null; }
        }

        // The WPF entry point is STA. Media Foundation runs on a dedicated MTA.
        public static int Run()
        {
            int result = 1;
            var thread = new Thread(delegate()
            {
                using (var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8))
                using (var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)))
                {
                    output.AutoFlush = true;
                    try { Encode(input, output); result = 0; }
                    catch (Exception ex)
                    {
                        try { output.WriteLine(ex.GetType().Name + " " + ex.HResult.ToString("X8")); } catch { }
                    }
                }
            });
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
            thread.Join();
            return result;
        }

        private static void Encode(TextReader input, TextWriter output)
        {
            string hello = input.ReadLine();
            if (string.IsNullOrEmpty(hello)) return;
            string[] fields = hello.Split(' ');
            if (fields.Length != 5) throw new InvalidDataException();
            var handle = new IntPtr(long.Parse(fields[0], CultureInfo.InvariantCulture));
            var format = new VideoFormat(int.Parse(fields[1], CultureInfo.InvariantCulture),
                int.Parse(fields[2], CultureInfo.InvariantCulture), RecordingQuality.Original);
            bool audio = fields[3] == "1";
            string path = Encoding.UTF8.GetString(Convert.FromBase64String(fields[4]));
            string name = Path.GetFileName(path);
            Guid id;
            if (!name.StartsWith(".dsh-", StringComparison.Ordinal) || !name.EndsWith(".part.mp4", StringComparison.Ordinal)
                || name.Length != 46 || !Guid.TryParseExact(name.Substring(5, 32), "N", out id)
                || new FileInfo(path).Length != 0) throw new InvalidDataException();
            int bytes = checked(Header + Math.Max(format.Width * format.Height * 4, MaxAudioFrames * 4));
            IntPtr slot = MapViewOfFile(handle, FileMapRead, 0, 0, new UIntPtr((uint)bytes));
            if (slot == IntPtr.Zero) throw new Win32Exception();
            try
            {
                var pcm = new short[MaxAudioFrames * 2];
                IntPtr samples = IntPtr.Add(slot, Header);
                Mp4Writer writer;
                try { writer = new Mp4Writer(path, format, audio, true); }
                catch (COMException) { writer = new Mp4Writer(path, format, audio, false); }
                using (writer)
                {
                    output.WriteLine("ok");
                    string command;
                    while ((command = input.ReadLine()) != null)
                    {
                        if (command == "end") { writer.Finish(); break; }
                        long time = Marshal.ReadInt64(slot);
                        if (command == "v") writer.VideoFrame(samples, time, Marshal.ReadInt64(slot, 8));
                        else if (command == "a" && audio)
                        {
                            int frames = Marshal.ReadInt32(slot, 8);
                            if (frames <= 0 || frames > MaxAudioFrames) throw new InvalidDataException();
                            Marshal.Copy(samples, pcm, 0, frames * 2);
                            writer.AudioFrames(pcm, frames, time);
                        }
                        else throw new InvalidDataException();
                        output.WriteLine("ok");
                    }
                    if (command == null)
                    {
                        // A cancelled countdown has no media. If the helper
                        // unexpectedly exits later, seal any data already written.
                        if (writer.Frames > 0) writer.Finish();
                        return;
                    }
                }
                output.WriteLine("ok");
            }
            finally { UnmapViewOfFile(slot); CloseHandle(handle); }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DuplicateHandle(IntPtr sourceProcess, IntPtr source, IntPtr targetProcess,
            out IntPtr target, uint access, bool inherit, int options);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr MapViewOfFile(IntPtr mapping, uint access, uint high, uint low, UIntPtr bytes);
        [DllImport("kernel32.dll")] private static extern bool UnmapViewOfFile(IntPtr slot);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
        private static extern void CopyMemory(IntPtr dst, IntPtr src, UIntPtr size);
    }
}
