using System;
using System.Drawing;
using System.IO;
using System.Threading;

namespace DshGlobalSelection
{
    internal enum RecordingState { Preparing, Ready, Starting, Running, Paused, Saving, Finished }

    internal sealed class RecordingResult
    {
        public string Path, IncompletePath, Error;
        public AudioDeviceException DeviceError;
        public long Duration;
        public int Frames;
    }

    internal interface IRecordingWriter : IDisposable
    {
        int Frames { get; }
        void VideoFrame(IntPtr data, long time, long duration);
        void Finish(long elapsed);
    }

    // The UI only changes intent under _gate. Devices, frame memory and the
    // writer are owned by one MTA thread. No dispatcher, disk or driver calls
    // run under the gate. A new segment starts after every pause, even if a
    // rapid pause/resume happened entirely during one WriteSample call.
    internal sealed class RecordingSession
    {
        private readonly object _gate = new object();
        private readonly RecordingOptions _options;
        private readonly VideoFormat _format;
        private readonly bool _audio;
        private readonly Func<IVideoFrames> _openFrames;
        private readonly Func<bool, string, IRecordingAudio> _openAudio;
        private readonly Thread _worker;
        private RecordingState _state = RecordingState.Preparing;
        private long _elapsed, _origin;
        private int _segment;
        private bool _holdStart;
        private AudioDeviceException _lost;
        private string _reason;
        private IRecordingWriter _writer;
        private RecordingEncoder _mp4;
        private RecordingFiles _files;
        private DateTime _started;
        private string _operation;
        private long _nextSpaceCheck;

        public event Action<RecordingSession> Changed;
        public event Action<RecordingSession, RecordingResult> Completed;

        public RecordingSession(RecordingOptions options, Rectangle area, Rectangle monitor)
        {
            _options = options.ForCapture();
            _audio = _options.HasAudio;
            _format = new VideoFormat(area.Width, area.Height, _options.CurrentQuality, _options.Gif);
            var monitors = RecordingArea.Monitors(area, monitor);
            _openFrames = delegate { return new ScreenVideoFrames(area, monitors, _format); };
            _openAudio = WasapiInput.Open;
            _worker = new Thread(Worker) { IsBackground = true, Name = _options.Gif ? "DSH GIF" : "DSH MP4" };
            _worker.SetApartmentState(ApartmentState.MTA);
        }

        // Used by the native test suite to exercise the same encoder, clock and
        // state transitions without sampling the user's desktop or audio devices.
        internal RecordingSession(RecordingOptions options, Rectangle area, Func<IVideoFrames> frames,
            Func<bool, string, IRecordingAudio> audio) : this(options, area, area)
        {
            _openFrames = frames;
            _openAudio = audio;
        }

        public RecordingState State { get { lock (_gate) return _state; } }
        public AudioDeviceException LostDevice { get { lock (_gate) return _lost; } }
        public long Elapsed { get { lock (_gate) return ElapsedLocked(); } }
        private long ElapsedLocked() { return _elapsed + (_origin == 0 ? 0 : RecordingTime.Now - _origin); }
        public void Prepare() { _worker.Start(); }
        public bool Wait(int milliseconds) { return _worker.Join(milliseconds); }

        private void Notify()
        {
            var callback = Changed;
            if (callback != null) callback(this);
        }

        public void Begin()
        {
            lock (_gate)
            {
                if (_state != RecordingState.Ready) return;
                _state = RecordingState.Starting;
                Monitor.PulseAll(_gate);
            }
            Notify();
        }

        private void EndSegmentLocked()
        {
            _elapsed = ElapsedLocked();
            _origin = 0;
            _segment++;
            Monitor.PulseAll(_gate);
        }

        public bool Pause(bool forMenu = false)
        {
            lock (_gate)
            {
                if (forMenu && _state == RecordingState.Starting)
                {
                    // Opening a menu can race the very first capture or a resume.
                    // Discard any in-flight first frame, and reopen after dismissal.
                    _holdStart = true;
                    _segment++;
                    return false;
                }
                if (_state != RecordingState.Running) return false;
                EndSegmentLocked();
                _state = RecordingState.Paused;
            }
            Notify();
            return true;
        }

        public void MenuClosed()
        {
            lock (_gate)
            {
                _holdStart = false;
                Monitor.PulseAll(_gate);
            }
        }

        public void Resume(bool muteDisconnected)
        {
            lock (_gate)
            {
                if (_state != RecordingState.Paused) return;
                if (muteDisconnected && _lost != null)
                {
                    if (_lost.Microphone) _options.Microphone = false;
                    else _options.Speakers = false;
                }
                _lost = null;
                _state = RecordingState.Starting;
                Monitor.PulseAll(_gate);
            }
            Notify();
        }

        public void Stop(string reason)
        {
            lock (_gate)
            {
                if (_state == RecordingState.Saving || _state == RecordingState.Finished) return;
                EndSegmentLocked();
                _reason = reason;
                _state = RecordingState.Saving;
            }
            Notify();
        }

        private void Worker()
        {
            var result = new RecordingResult();
            AudioMixer audio = null;
            try
            {
                _operation = "storage";
                if (State == RecordingState.Saving) return;
                _files = new RecordingFiles(_options.Folder, _options.Gif);
                _operation = _options.Gif ? "storage" : "encoder";
                if (_options.Gif) _writer = new GifWriter(_files.Temporary, _format);
                else _writer = _mp4 = new RecordingEncoder(_files.Temporary, _format, _audio);
                if (State == RecordingState.Saving) return;
                if (_audio) audio = new AudioMixer(_options, _openAudio);
                lock (_gate)
                {
                    if (_state == RecordingState.Saving) return;
                    _state = RecordingState.Ready;
                }
                Notify();
                while (true)
                {
                    int segment;
                    lock (_gate)
                    {
                        while (_state == RecordingState.Ready || _state == RecordingState.Paused ||
                            (_state == RecordingState.Starting && _holdStart)) Monitor.Wait(_gate);
                        if (_state == RecordingState.Saving) break;
                        segment = _segment;
                    }
                    try
                    {
                        if (_audio && audio == null) audio = new AudioMixer(_options, _openAudio);
                        RecordSegment(segment, audio);
                    }
                    catch (AudioDeviceException ex)
                    {
                        if (_writer.Frames == 0) throw;
                        lock (_gate)
                        {
                            if (_state == RecordingState.Saving) break;
                            EndSegmentLocked();
                            _lost = ex;
                            _state = RecordingState.Paused;
                        }
                        Notify();
                    }
                    finally { if (audio != null) { audio.Dispose(); audio = null; } }
                }
            }
            catch (AudioDeviceException ex)
            {
                result.DeviceError = ex;
                Log.Warn("recording: audio unavailable " + ex.InnerException.GetType().Name);
            }
            catch (Exception ex)
            {
                result.Error = _operation ?? "failed";
                Log.Exception("recording " + result.Error, ex);
            }
            finally
            {
                if (audio != null) audio.Dispose();
                if (State != RecordingState.Saving) Stop(null);
                if (_reason != null) result.Error = _reason;
                result.Duration = Elapsed;
                try { Finish(result); }
                catch (Exception ex)
                {
                    result.Error = "failed";
                    if (_files != null && File.Exists(_files.Temporary)) result.IncompletePath = _files.Temporary;
                    Log.Exception("recording finalize", ex);
                }
                lock (_gate) _state = RecordingState.Finished;
                var callback = Completed;
                if (callback != null) callback(this, result);
            }
        }

        private void RecordSegment(int segment, AudioMixer audio)
        {
            _operation = "captureError";
            using (IVideoFrames source = _openFrames())
            {
                if (State != RecordingState.Starting) return;
                IntPtr frame = source.Capture();
                lock (_gate) { if (_state != RecordingState.Starting || segment != _segment) return; }
                long origin = RecordingTime.Now;
                long offset = Elapsed;
                if (audio != null) audio.Start(origin, RecordingTime.Samples(offset));
                lock (_gate)
                {
                    if (_state != RecordingState.Starting || segment != _segment) return;
                    _origin = origin;
                    _state = RecordingState.Running;
                }
                if (_writer.Frames == 0) _started = DateTime.Now;
                long index = 0;
                Notify();
                try
                {
                    for (;;)
                    {
                        long target = index * Mp4Writer.Second / _format.FrameRate;
                        long elapsed;
                        lock (_gate)
                        {
                            if (_segment != segment) break;
                            elapsed = RecordingTime.Now - origin;
                        }
                        if (audio != null)
                        {
                            audio.Drain();
                            _operation = "failed";
                            audio.WriteThrough(_mp4, elapsed + offset, false);
                        }
                        if (elapsed >= target)
                        {
                            _operation = "captureError";
                            if (index != 0) frame = source.Capture();
                            lock (_gate) { if (_segment != segment) break; }
                            // Preserve wall-clock duration when a slow encoder misses
                            // a deadline. Replaying queued frames would make audio drift.
                            if (index != 0) index = Math.Max(index, (RecordingTime.Now - origin) * _format.FrameRate / Mp4Writer.Second);
                            long time = index * Mp4Writer.Second / _format.FrameRate;
                            long next = (++index) * Mp4Writer.Second / _format.FrameRate;
                            _operation = "failed";
                            _writer.VideoFrame(frame, offset + time, next - time);
                            target = next;
                        }
                        if (elapsed + offset >= _nextSpaceCheck)
                        {
                            if (!_files.HasSpace()) { Stop("noSpace"); break; }
                            _nextSpaceCheck = elapsed + offset + Mp4Writer.Second;
                        }
                        long delay = target - (RecordingTime.Now - origin);
                        if (delay > 0)
                        {
                            int ms = Math.Max(1, (int)(delay / TimeSpan.TicksPerMillisecond));
                            lock (_gate)
                            {
                                if (_segment == segment) Monitor.Wait(_gate, audio == null ? ms : Math.Min(ms, 10));
                            }
                        }
                    }
                }
                finally
                {
                    if (audio != null)
                    {
                        long end = Elapsed;
                        try { audio.Drain(); } catch (AudioDeviceException) { }
                        audio.WriteThrough(_mp4, end, true);
                    }
                }
            }
        }

        private void Finish(RecordingResult result)
        {
            if (_writer == null)
            {
                if (_files != null) _files.DiscardEmptyRecording();
                return;
            }
            result.Frames = _writer.Frames;
            try { if (result.Frames > 0) _writer.Finish(result.Duration); }
            finally { _writer.Dispose(); }
            if (result.Frames == 0) { _files.DiscardEmptyRecording(); return; }
            _files.Publish(_started);
            result.Path = _files.Published;
        }
    }
}
