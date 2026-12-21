// Streaming GIF89a. One full frame plus opaque, changed rectangles (disposal 1).
// Frame buffers, palette and LZW tables are reused regardless of recording length.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DshGlobalSelection
{
    internal sealed class GifWriter : IRecordingWriter
    {
        private readonly BinaryWriter _file;
        private readonly int _width, _height;
        private int[] _current, _previous;
        private readonly byte[] _indices;
        private readonly GifPalette _palette = new GifPalette();
        private readonly GifLzw _lzw = new GifLzw();
        private long _delayOffset, _lastTime;
        private int _delay;
        public int Frames { get; private set; }

        public GifWriter(string path, VideoFormat format)
        {
            _width = format.Width;
            _height = format.Height;
            if (_width > 1280 || _height > 1280) throw new ArgumentOutOfRangeException("format");
            _current = new int[_width * _height];
            _previous = new int[_current.Length];
            _indices = new byte[_current.Length];
            _file = new BinaryWriter(new FileStream(path, FileMode.Truncate, FileAccess.Write, FileShare.Read, 65536));
            try
            {
                _file.Write(Encoding.ASCII.GetBytes("GIF89a"));
                _file.Write((ushort)_width);
                _file.Write((ushort)_height);
                _file.Write(new byte[] { 0x70, 0, 0, 0x21, 0xff, 11 });
                _file.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                _file.Write(new byte[] { 3, 1, 0, 0, 0 }); // repeat indefinitely
            }
            catch { Dispose(); throw; }
        }

        private static long Centiseconds(long ticks) { return (ticks + 50000) / 100000; }

        // Use differences of rounded absolute timestamps. 15 fps then alternates
        // 6 and 7 centiseconds, and slow captures extend the preceding frame.
        private void EndFrame(long end)
        {
            if (Frames == 0) return;
            int delay = (int)Math.Max(2, Math.Min(65535, end - _lastTime));
            if (delay == _delay) return;
            var stream = _file.BaseStream;
            long position = stream.Position;
            stream.Position = _delayOffset;
            _file.Write((ushort)delay);
            stream.Position = position;
        }

        public void VideoFrame(IntPtr data, long time, long duration)
        {
            Marshal.Copy(data, _current, 0, _current.Length);
            long now = Centiseconds(time);
            int left = 0, top = 0, right = _width, bottom = _height;
            if (Frames != 0)
            {
                left = _width; top = _height; right = bottom = 0;
                for (int y = 0, i = 0; y < _height; y++)
                {
                    for (int x = 0; x < _width; x++, i++)
                    {
                        if (((_current[i] ^ _previous[i]) & 0xffffff) == 0) continue;
                        if (x < left) left = x;
                        if (x >= right) right = x + 1;
                        if (y < top) top = y;
                        bottom = y + 1;
                    }
                }
                if (right == 0)
                {
                    if (now - _lastTime < 65000) return;
                    left = top = 0; right = bottom = 1;
                }
            }
            EndFrame(now);
            _lastTime = now;
            _delay = (int)Math.Max(2, Centiseconds(time + duration) - now);
            int w = right - left, h = bottom - top;
            _palette.Map(_current, top * _width + left, _width, w, h, _indices);
            _file.Write(0x0404f921); // graphic control extension, leave frame in place
            _delayOffset = _file.BaseStream.Position;
            _file.Write((ushort)_delay);
            _file.Write((ushort)0);
            _file.Write((byte)0x2c);
            _file.Write((ushort)left); _file.Write((ushort)top);
            _file.Write((ushort)w); _file.Write((ushort)h);
            _file.Write((byte)0x87); // local 256-entry color table
            _file.Write(_palette.Colors);
            _lzw.Write(_file, _indices, w * h);
            _file.Flush();
            int[] swap = _previous; _previous = _current; _current = swap;
            Frames++;
        }

        public void Finish(long elapsed)
        {
            EndFrame(Centiseconds(elapsed));
            _file.Write((byte)0x3b);
            _file.Flush();
        }

        public void Dispose() { _file.Dispose(); }
    }

    // Adaptive median cut on a 5-bit-per-channel histogram. Keep the full
    // eight-bit sums so flat fills and text retain their actual RGB values.
    internal sealed class GifPalette
    {
        private const int Bins = 32768;
        private readonly int[] _count = new int[Bins], _r = new int[Bins], _g = new int[Bins], _b = new int[Bins];
        private readonly int[] _bins = new int[Bins], _weights = new int[32];
        private readonly byte[] _map = new byte[Bins];
        public readonly byte[] Colors = new byte[768];
        private struct Box
        {
            public int First, End, Shift, Population;
            public long Score;
        }
        private readonly Box[] _boxes = new Box[256];

        private static int Bin(int rgb)
        {
            return ((rgb >> 9) & 31744) | ((rgb >> 6) & 992) | ((rgb >> 3) & 31);
        }

        private Box Measure(int first, int end)
        {
            int r0 = 31, g0 = 31, b0 = 31, r1 = 0, g1 = 0, b1 = 0, population = 0;
            for (int i = first; i < end; i++)
            {
                int bin = _bins[i], r = bin >> 10, g = (bin >> 5) & 31, b = bin & 31;
                r0 = Math.Min(r0, r); r1 = Math.Max(r1, r);
                g0 = Math.Min(g0, g); g1 = Math.Max(g1, g);
                b0 = Math.Min(b0, b); b1 = Math.Max(b1, b);
                population += _count[bin];
            }
            int range = Math.Max(r1 - r0, Math.Max(g1 - g0, b1 - b0));
            return new Box { First = first, End = end, Population = population,
                Shift = g1 - g0 == range ? 5 : r1 - r0 == range ? 10 : 0,
                Score = (long)population * range * range };
        }

        private int Split(Box box)
        {
            Array.Clear(_weights, 0, _weights.Length);
            for (int i = box.First; i < box.End; i++)
            {
                int bin = _bins[i];
                _weights[(bin >> box.Shift) & 31] += _count[bin];
            }
            int cut = 0, sum = 0;
            while (cut < 31 && sum + _weights[cut] < (box.Population + 1) / 2)
                sum += _weights[cut++];
            if (sum + _weights[cut] == box.Population) cut--;
            int mid = box.First;
            for (int i = box.First; i < box.End; i++)
            {
                int bin = _bins[i];
                if (((bin >> box.Shift) & 31) > cut) continue;
                _bins[i] = _bins[mid]; _bins[mid++] = bin;
            }
            return mid;
        }

        public void Map(int[] pixels, int start, int stride, int width, int height, byte[] indices)
        {
            int used = 0;
            for (int y = 0; y < height; y++)
            for (int p = start + y * stride, end = p + width; p < end; p++)
            {
                int rgb = pixels[p], bin = Bin(rgb);
                if (_count[bin]++ == 0) _bins[used++] = bin;
                _r[bin] += (rgb >> 16) & 255; _g[bin] += (rgb >> 8) & 255; _b[bin] += rgb & 255;
            }
            int boxes = 1;
            _boxes[0] = Measure(0, used);
            while (boxes < 256 && boxes < used)
            {
                int best = 0;
                for (int j = 1; j < boxes; j++)
                    if (_boxes[j].Score > _boxes[best].Score) best = j;
                Box box = _boxes[best];
                int middle = Split(box);
                _boxes[best] = Measure(box.First, middle);
                _boxes[boxes++] = Measure(middle, box.End);
            }
            Array.Clear(Colors, 0, Colors.Length);
            for (int j = 0; j < boxes; j++)
            {
                Box box = _boxes[j];
                int r = 0, g = 0, b = 0;
                for (int k = box.First; k < box.End; k++)
                {
                    int bin = _bins[k];
                    _map[bin] = (byte)j;
                    r += _r[bin]; g += _g[bin]; b += _b[bin];
                    _r[bin] = _g[bin] = _b[bin] = _count[bin] = 0;
                }
                Colors[3*j] = (byte)(r / box.Population);
                Colors[3*j+1] = (byte)(g / box.Population);
                Colors[3*j+2] = (byte)(b / box.Population);
            }
            int index = 0;
            for (int y = 0; y < height; y++)
            for (int p = start + y * stride, end = p + width; p < end; p++)
                indices[index++] = _map[Bin(pixels[p])];
        }
    }

    internal sealed class GifLzw
    {
        private const int ClearCode = 256, EndCode = 257, Mask = 8191;
        private readonly int[] _keys = new int[Mask + 1], _codes = new int[Mask + 1];
        private readonly byte[] _block = new byte[255];
        private int _bytes, _buffer, _bits, _width, _next;
        private BinaryWriter _output;

        private void Reset()
        {
            Array.Clear(_codes, 0, _codes.Length);
            _width = 9;
            _next = 258;
        }

        private void FlushBlock()
        {
            if (_bytes == 0) return;
            _output.Write((byte)_bytes);
            _output.Write(_block, 0, _bytes);
            _bytes = 0;
        }

        private void Emit(int code)
        {
            _buffer |= code << _bits;
            _bits += _width;
            while (_bits >= 8)
            {
                _block[_bytes++] = (byte)_buffer;
                if (_bytes == 255) FlushBlock();
                _buffer >>= 8;
                _bits -= 8;
            }
            if (_next == 1 << _width && _width < 12) _width++;
        }

        public void Write(BinaryWriter output, byte[] pixels, int count)
        {
            _output = output;
            _buffer = _bits = _bytes = 0;
            output.Write((byte)8);
            Reset();
            Emit(ClearCode);
            int prefix = pixels[0];
            for (int i = 1; i < count; i++)
            {
                int suffix = pixels[i], key = (prefix << 8) | suffix;
                int slot = ((prefix * 257) ^ (suffix * 31)) & Mask;
                while (_codes[slot] != 0 && _keys[slot] != key) slot = (slot + 1) & Mask;
                if (_codes[slot] != 0) { prefix = _codes[slot]; continue; }
                Emit(prefix);
                if (_next < 4096) { _keys[slot] = key; _codes[slot] = _next++; }
                else { Emit(ClearCode); Reset(); }
                prefix = suffix;
            }
            Emit(prefix); Emit(EndCode);
            if (_bits != 0) _block[_bytes++] = (byte)_buffer;
            FlushBlock();
            output.Write((byte)0);
        }
    }
}
