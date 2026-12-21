using System;
using System.Diagnostics;

namespace DshGlobalSelection
{
    internal static class RecordingTime
    {
        // The same 100-ns QPC units as IAudioCaptureClient.GetBuffer. Split
        // the quotient so machines with a long uptime cannot overflow.
        public static long Now
        {
            get
            {
                long stamp = Stopwatch.GetTimestamp(), hz = Stopwatch.Frequency;
                return stamp / hz * Mp4Writer.Second + stamp % hz * Mp4Writer.Second / hz;
            }
        }

        public static long Samples(long ticks)
        {
            return ticks * Mp4Writer.AudioRate / Mp4Writer.Second;
        }
    }

    internal interface IRecordingAudio : IDisposable
    {
        string EndpointId { get; }
        void Start();
        void Drain(AudioTrack track);
    }

    internal sealed class AudioDeviceException : Exception
    {
        public readonly bool Microphone;
        public AudioDeviceException(bool microphone, Exception cause)
            : base(microphone ? "Microphone unavailable" : "Playback endpoint unavailable", cause)
        {
            Microphone = microphone;
        }
    }

    // A bounded stereo timeline per device. Samples use the capture timestamp,
    // never the time the encoder happened to finish its last video frame.
    internal sealed class AudioTrack
    {
        private const int Capacity = 2 * Mp4Writer.AudioRate;
        private readonly float[] _samples = new float[Capacity * 2];
        private readonly long _origin, _first;
        private double _next;
        private bool _continuous;
        private long _read;

        public AudioTrack(long origin, long first)
        {
            _origin = origin;
            _first = _read = first;
        }

        public void Append(long timestamp, float[] source, int frames, int rate, int channels)
        {
            if (frames <= 0) return;
            double start = _first + (timestamp - _origin) * (double)Mp4Writer.AudioRate / Mp4Writer.Second;
            // Preserve fractional resampler phase across packets. Only a real
            // gap or sustained device clock drift should reposition a packet.
            if (_continuous && Math.Abs(start - _next) < Mp4Writer.AudioRate * .002) start = _next;
            double step = (double)rate / Mp4Writer.AudioRate;
            _next = start + frames / step;
            _continuous = true;
            long end = Math.Min(_read + Capacity, (long)Math.Round(_next));
            for (long i = Math.Max(_read, (long)Math.Round(start)); i < end; i++)
            {
                int dst = (int)(i % Capacity) * 2;
                if (source == null) { _samples[dst] = _samples[dst + 1] = 0; continue; }
                double position = Math.Max(0, (i - start) * step);
                int frame = Math.Min(frames - 1, (int)position);
                int a = frame * channels, b = Math.Min(frame + 1, frames - 1) * channels;
                float fraction = (float)(position - frame);
                float l = source[a] + (source[b] - source[a]) * fraction;
                float r = channels == 1 ? l : source[a + 1] + (source[b + 1] - source[a + 1]) * fraction;
                // Include the center/dialogue and surround channels of multichannel endpoints.
                for (int c = 2; c < channels; c++)
                {
                    if (c == 3 && channels >= 6) continue; // LFE
                    float v = (source[a + c] + (source[b + c] - source[a + c]) * fraction) * .7071f;
                    if (c == 2 || c % 2 == 0) l += v;
                    if (c == 2 || c % 2 != 0) r += v;
                }
                _samples[dst] = l;
                _samples[dst + 1] = r;
            }
        }

        public void AddTo(float[] mix, int frames)
        {
            for (int i = 0; i < frames; i++, _read++)
            {
                int j = (int)(_read % Capacity) * 2;
                mix[i * 2] += _samples[j];
                mix[i * 2 + 1] += _samples[j + 1];
                _samples[j] = _samples[j + 1] = 0;
            }
        }
    }

    internal sealed class AudioMixer : IDisposable
    {
        private const int Chunk = 960; // 20ms at 48kHz
        private readonly float[] _mix = new float[Chunk * 2];
        private readonly short[] _pcm = new short[Chunk * 2];
        private IRecordingAudio _system, _microphone;
        private AudioTrack _speakers, _voice;
        private long _written;

        public AudioMixer(RecordingOptions options, Func<bool, string, IRecordingAudio> open)
        {
            try
            {
                // Pin both resolved endpoint IDs for the rest of this recording.
                if (options.Speakers)
                {
                    _system = open(false, options.SpeakersId);
                    options.SpeakersId = _system.EndpointId;
                }
                if (options.Microphone)
                {
                    _microphone = open(true, options.MicrophoneId);
                    options.MicrophoneId = _microphone.EndpointId;
                }
            }
            catch { Dispose(); throw; }
        }

        public void Start(long origin, long first)
        {
            _written = first;
            if (_system != null) { _speakers = new AudioTrack(origin, first); _system.Start(); }
            if (_microphone != null) { _voice = new AudioTrack(origin, first); _microphone.Start(); }
        }

        public void Drain()
        {
            if (_system != null) _system.Drain(_speakers);
            if (_microphone != null) _microphone.Drain(_voice);
        }

        public void WriteThrough(RecordingEncoder writer, long elapsed, bool flush)
        {
            // Leave 80ms for capture packets to arrive. At a segment boundary
            // write exactly through the pause/stop timestamp and discard the rest.
            long target = RecordingTime.Samples(elapsed) - (flush ? 0 : 4 * Chunk);
            while (target - _written >= (flush ? 1 : Chunk))
            {
                int n = (int)Math.Min(Chunk, target - _written);
                Array.Clear(_mix, 0, n * 2);
                if (_speakers != null) _speakers.AddTo(_mix, n);
                if (_voice != null) _voice.AddTo(_mix, n);
                float gain = _speakers != null && _voice != null ? .5f : 1f;
                for (int i = 0; i < n * 2; i++)
                    _pcm[i] = (short)(Math.Max(-1f, Math.Min(1f, _mix[i] * gain)) * 32767);
                writer.AudioFrames(_pcm, n, _written);
                _written += n;
            }
        }

        public void Dispose()
        {
            if (_system != null) { _system.Dispose(); _system = null; }
            if (_microphone != null) { _microphone.Dispose(); _microphone = null; }
        }
    }
}
