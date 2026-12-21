using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace DshGlobalSelection
{
    internal sealed partial class DesktopDuplication
    {
        // Recording has its own D3D context, output and staging surface. Only the crop
        // crosses the GPU/CPU boundary. No frame is held while paused or encoding.
        internal sealed class VideoOutput : IDisposable
        {
            private IntPtr _device, _context, _staging;
            private readonly Output _output = new Output();
            private readonly Rectangle _crop;
            private SourceBox _box;
            private bool _havePixels;

            public VideoOutput(Rectangle crop)
            {
                _crop = crop;
                try
                {
                    Check(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0,
                        7, out _device, IntPtr.Zero, out _context));
                    OpenMonitor();
                    TextureDesc desc = new TextureDesc {
                        Width = crop.Width, Height = crop.Height, MipLevels = 1, ArraySize = 1,
                        Format = Bgra8, SampleCount = 1, Usage = 3, CpuAccess = 0x20000
                    };
                    Check(Function<CreateTexture2DFn>(_device, 5)(_device, ref desc, IntPtr.Zero, out _staging));
                }
                catch { Dispose(); throw; }
            }

            private void OpenMonitor()
            {
                IntPtr dxgi = IntPtr.Zero, adapter = IntPtr.Zero;
                try
                {
                    dxgi = Query(_device, DxgiDevice);
                    Check(Function<GetAdapterFn>(dxgi, 7)(dxgi, out adapter));
                    EnumOutputsFn enumerate = Function<EnumOutputsFn>(adapter, 7);
                    for (int index = 0; ; index++)
                    {
                        IntPtr output = IntPtr.Zero, output1 = IntPtr.Zero;
                        try
                        {
                            int hr = enumerate(adapter, index, out output);
                            if (hr == unchecked((int)0x887A0002)) throw new NotSupportedException("No matching output");
                            Check(hr);
                            OutputDesc desc;
                            Check(Function<GetOutputDescFn>(output, 7)(output, out desc));
                            if (desc.Attached == 0 || !RecordingArea.RectangleOf(desc.Bounds).Contains(_crop)) continue;
                            if (desc.Rotation != 1) throw new NotSupportedException("Rotated output");
                            output1 = Query(output, DxgiOutput1);
                            _output.Bounds = desc.Bounds;
                            _box = new SourceBox {
                                Left = _crop.Left - desc.Bounds.Left, Top = _crop.Top - desc.Bounds.Top,
                                Right = _crop.Right - desc.Bounds.Left, Bottom = _crop.Bottom - desc.Bounds.Top, Back = 1
                            };
                            Check(Function<DuplicateOutputFn>(output1, 22)(output1, _device, out _output.Duplication));
                            return;
                        }
                        finally { Release(ref output1); Release(ref output); }
                    }
                }
                finally { Release(ref adapter); Release(ref dxgi); }
            }

            public bool Update(IntPtr destination)
            {
                IntPtr duplication = _output.Duplication;
                var acquire = Function<AcquireNextFrameFn>(duplication, 8);
                long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 5;
                do
                {
                    IntPtr resource = IntPtr.Zero, texture = IntPtr.Zero;
                    try
                    {
                        FrameInfo info;
                        int hr = acquire(duplication, _havePixels ? 0 : 35, out info, out resource);
                        if (hr == unchecked((int)0x887A0027)) // DXGI_ERROR_WAIT_TIMEOUT
                        {
                            if (_havePixels) return false; // static frame
                            continue;
                        }
                        Check(hr);
                        _output.HasFrame = true;
                        if (info.LastPresentTime == 0)
                        {
                            if (_havePixels) return false;
                            continue;
                        }
                        texture = Query(resource, D3D11Texture2D);
                        TextureDesc desc;
                        Function<GetTextureDescFn>(texture, 10)(texture, out desc);
                        if (desc.Width != _output.Bounds.Width || desc.Height != _output.Bounds.Height ||
                            desc.SampleCount != 1 || desc.Format != Bgra8)
                            throw new InvalidOperationException("Display changed");
                        Function<CopyCropFn>(_context, 46)(_context, _staging, 0, 0, 0, 0, texture, 0, ref _box);
                    }
                    finally { Release(ref texture); Release(ref resource); _output.ReleaseFrame(); }

                    MappedResource mapped;
                    Check(Function<MapFn>(_context, 14)(_context, _staging, 0, 1, 0, out mapped));
                    try
                    {
                        int row = checked(_crop.Width * 4);
                        if (mapped.Data == IntPtr.Zero || mapped.Pitch < row) throw new InvalidOperationException("Invalid stride");
                        Check(MFCopyImage(destination, row, mapped.Data, mapped.Pitch, row, _crop.Height));
                        _havePixels = true;
                        return true;
                    }
                    finally { Function<UnmapFn>(_context, 15)(_context, _staging, 0); }
                } while (Stopwatch.GetTimestamp() < deadline);
                throw new TimeoutException("Desktop did not present a new frame");
            }

            public void Dispose()
            {
                _output.Dispose();
                Release(ref _staging);
                Release(ref _context);
                Release(ref _device);
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct SourceBox { public int Left, Top, Front, Right, Bottom, Back; }

            private delegate void CopyCropFn(IntPtr context, IntPtr dst, int dstIndex, int x, int y, int z,
                IntPtr src, int srcIndex, ref SourceBox box);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [DllImport("mfplat.dll", ExactSpelling = true)]
            private static extern int MFCopyImage(IntPtr dest, int destStride, IntPtr source, int srcStride, int widthBytes, int lines);
        }
    }
}
