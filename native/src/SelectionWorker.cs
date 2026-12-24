// One reusable, supervised process for all cross-application text reads.
// The worker has no hook, clipboard commands, files, tray, or network API.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DshScreenKit
{
    internal sealed class SelectionRequest
    {
        internal IntPtr Frame;
        internal uint Pid;
        internal string ProcessName;
        internal Native.POINT Anchor, Down;
        internal CaptureTrigger Trigger;
        internal string Pane = "";
        internal int Geometry { get { return Trigger == CaptureTrigger.Hotkey ? 0 : Trigger == CaptureTrigger.Click ? 1 : 2; } }

        internal Dictionary<string, object> Encode()
        {
            return new Dictionary<string, object> {
                { "frame", Frame.ToInt64() }, { "pid", Pid }, { "process", ProcessName },
                { "ax", Anchor.X }, { "ay", Anchor.Y }, { "dx", Down.X }, { "dy", Down.Y },
                { "trigger", (int)Trigger }, { "pane", Pane }
            };
        }

        internal static SelectionRequest Decode(Dictionary<string, object> data)
        {
            return new SelectionRequest {
                Frame = new IntPtr(Convert.ToInt64(data["frame"])), Pid = Convert.ToUInt32(data["pid"]),
                ProcessName = Json.Str(data, "process"), Pane = Json.Str(data, "pane"),
                Anchor = new Native.POINT((int)data["ax"], (int)data["ay"]),
                Down = new Native.POINT((int)data["dx"], (int)data["dy"]),
                Trigger = (CaptureTrigger)(int)data["trigger"]
            };
        }

        internal bool IsForeground()
        {
            return Frame != IntPtr.Zero && Pid != 0 && Native.GetForegroundWindow() == Frame &&
                Native.PidOfWindow(Frame) == Pid && !string.IsNullOrEmpty(ProcessName) &&
                string.Equals(Native.ProcessNameOfPid(Pid), ProcessName, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal sealed class SelectionWorker : IDisposable
    {
        internal const string Argument = "--selection-worker";
        private readonly object _sync = new object();
        private readonly string _argument;
        private Process _child;
        private int _generation, _busy;
        private bool _disposed;

        internal SelectionWorker(string argument = Argument) { _argument = argument; }
        internal int WorkerId { get { lock (_sync) return _child == null ? 0 : _child.Id; } }
        internal bool Busy { get { return Volatile.Read(ref _busy) != 0; } }

        private Process Connect(int generation)
        {
            lock (_sync)
            {
                if (_disposed || generation != _generation) return null;
                if (_child != null && !_child.HasExited) return _child;
            }
            var info = new ProcessStartInfo(typeof(SelectionWorker).Assembly.Location,
                _argument + " " + Process.GetCurrentProcess().Id)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            Process process = Process.Start(info);
            lock (_sync)
            {
                if (!_disposed && generation == _generation)
                {
                    if (_child != null) _child.Dispose();
                    _child = process;
                    return process;
                }
            }
            Terminate(process);
            return null;
        }

        private static void Terminate(Process process)
        {
            if (process == null) return;
            try
            {
                if (!process.HasExited) process.Kill();
                process.WaitForExit(1000);
            }
            catch { }
            finally { process.Dispose(); }
        }

        internal void Cancel()
        {
            Process old;
            lock (_sync) { _generation++; old = _child; _child = null; }
            if (old != null) Task.Run(() => Terminate(old));
        }

        public void Dispose()
        {
            lock (_sync) _disposed = true;
            Cancel();
        }

        // A length prefix avoids newline/encoding ambiguity and bounds IPC memory.
        internal static void Write(Stream stream, object packet)
        {
            byte[] data = Encoding.UTF8.GetBytes(Json.Serialize(packet));
            byte[] size = BitConverter.GetBytes(data.Length);
            stream.Write(size, 0, size.Length);
            stream.Write(data, 0, data.Length);
            stream.Flush();
        }

        internal static Dictionary<string, object> Read(Stream stream, int limit)
        {
            var reader = new BinaryReader(stream, Encoding.UTF8, true);
            int size = reader.ReadInt32();
            if (size <= 0 || size > limit) throw new InvalidDataException();
            byte[] data = reader.ReadBytes(size);
            if (data.Length != size) throw new EndOfStreamException();
            var packet = Json.ParseObject(Encoding.UTF8.GetString(data));
            if (packet == null) throw new InvalidDataException();
            return packet;
        }

        private UiaCaptureResult Exchange(int generation, SelectionRequest request)
        {
            try
            {
                var child = Connect(generation);
                if (child == null) return Miss("cancelled");
                Write(child.StandardInput.BaseStream, request.Encode());
                var reply = Read(child.StandardOutput.BaseStream, 2 * 1024 * 1024);
                string path = Json.Str(reply, "Path"), text = Json.Str(reply, "Text");
                if (string.IsNullOrEmpty(path) || text == null || text.Length > UiaCapture.MaxTextChars)
                    throw new InvalidDataException();
                return new UiaCaptureResult {
                    Path = path, Text = text, SelectionKnown = Json.Bool(reply, "SelectionKnown") == true,
                    Stale = Json.Bool(reply, "Stale") == true
                };
            }
            catch { return Miss("worker-error"); }
        }

        internal static UiaCaptureResult Miss(string path)
        {
            return new UiaCaptureResult { Path = path, SelectionKnown = true };
        }

        internal async Task<UiaCaptureResult> Query(SelectionRequest request, int timeoutMs)
        {
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return Miss("busy");
            Task<UiaCaptureResult> read = null;
            try
            {
                int generation;
                lock (_sync)
                {
                    if (_disposed) return Miss("cancelled");
                    generation = _generation;
                }
                var sw = Stopwatch.StartNew();
                read = Task.Run(() => Exchange(generation, request));
                var completed = await Task.WhenAny(read, Task.Delay(timeoutMs)).ConfigureAwait(false);
                lock (_sync) if (_disposed || generation != _generation) return Miss("cancelled");
                var result = completed == read ? read.Result : Miss("timeout");
                if (result.Path == "timeout" || result.Path == "worker-error")
                {
                    Cancel();
                }
                result.ElapsedMs = sw.ElapsedMilliseconds;
                return result;
            }
            finally
            {
                // Even a stalled launch can hold at most one pending I/O task.
                if (read == null || read.IsCompleted) Interlocked.Exchange(ref _busy, 0);
                else ReleaseAfter(read);
            }
        }

        private async void ReleaseAfter(Task<UiaCaptureResult> read)
        {
            try { await read.ConfigureAwait(false); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }

        // Only called in the child. Reject a changed target before consulting
        // accessibility APIs, and bind WPS reads to the captured editor identity.
        private static UiaCaptureResult Inspect(SelectionRequest request)
        {
            string proc = request.ProcessName;
            if (!request.IsForeground() ||
                AppRules.IsShellSurfaceForClicks(proc, Native.ClassNameOf(request.Frame))) return Miss("stale");
            if (request.Geometry != 0)
            {
                if (Native.RootWindowAt(request.Down.X, request.Down.Y) != request.Frame) return Miss("stale");
                int hit = Native.HitTestAt(request.Down);
                if (hit == int.MinValue) return Miss("hit-test-failed");
                if (hit >= 2 && hit <= 21) return Miss("non-client");
            }
            if (!request.IsForeground()) return Miss("stale");
            if (AppRules.IsWpsProcess(proc))
            {
                WpsCapture pane;
                if (WpsCapture.IsWebEditor(request.Frame) || !WpsCapture.TryResolve(request.Frame, out pane)
                    || pane == null || pane.Identity != request.Pane || !pane.IsCurrent()) return Miss("stale");
                string value = pane.ReadAsync(request.Trigger, request.Down, request.Anchor,
                    () => Native.GetForegroundWindow() == request.Frame).GetAwaiter().GetResult();
                if (!pane.IsCurrent()) return Miss("stale");
                if (value == null && pane.IsWriter && request.Trigger == CaptureTrigger.Hotkey)
                    return UiaCapture.TryCapture(pane.Editor, pane.EditorPid, proc, request.Anchor, request.Down, 0, true);
                return new UiaCaptureResult { Text = value ?? "", Path = "wps", SelectionKnown = true };
            }
            return UiaCapture.TryCapture(request.Frame, request.Pid, proc, request.Anchor, request.Down, request.Geometry);
        }

        internal static bool IsWorker(string[] args) { return args.Length == 2 && args[0] == Argument; }

        internal static int Run(string[] args)
        {
            try
            {
                // A provider may block forever, including while a pipe is closing.
                // Watch the original process handle independently of the read loop.
                using (Process parent = Process.GetProcessById(int.Parse(args[1])))
                {
                    parent.EnableRaisingEvents = true;
                    parent.Exited += delegate { Environment.Exit(0); };
                    if (parent.HasExited) return 0;
                    Stream input = Console.OpenStandardInput(), output = Console.OpenStandardOutput();
                    while (true)
                    {
                        var request = SelectionRequest.Decode(Read(input, 8192));
                        UiaCaptureResult result;
                        try
                        {
                            // UIA runs on MTA. WPS COM has a dedicated STA inside this worker.
                            result = Task.Run(() => Inspect(request)).GetAwaiter().GetResult();
                        }
                        catch (TimeoutException) { result = Miss("timeout"); }
                        catch { result = Miss("provider-error"); }
                        Write(output, result);
                        if (result.Path == "timeout") return 0;
                    }
                }
            }
            catch (EndOfStreamException) { return 0; }
            catch { return 1; }
        }
    }
}
