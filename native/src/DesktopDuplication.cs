// On-demand Desktop Duplication for a rectangular desktop driven by one adapter.
// Only a D3D device is warmed up. Outputs, frames and staging textures live for
// one screenshot. No polling or retained desktop pixels between captures.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshGlobalSelection
{
    internal sealed partial class DesktopDuplication : IDisposable
    {
        private readonly object _gate = new object();
        private IntPtr _device, _context;
        private bool _enabled, _preparing;
        private DateTime _retryAfter;
        private const int FrameWaitMs = 65; // shared by all outputs

        public void SetEnabled(bool enabled)
        {
            lock (_gate)
            {
                _enabled = enabled;
                if (enabled) Prepare();
                else
                {
                    Release(ref _context);
                    Release(ref _device);
                    _retryAfter = DateTime.MinValue;
                }
            }
        }

        public void Dispose() { SetEnabled(false); }

        // Called with _gate held. Driver initialization can take longer than a
        // capture. A shortcut pressed before it finishes uses GDI immediately.
        private void Prepare()
        {
            if (!_enabled || _preparing || _device != IntPtr.Zero || DateTime.UtcNow < _retryAfter) return;
            _preparing = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                IntPtr device = IntPtr.Zero, context = IntPtr.Zero;
                bool ready = false;
                try
                {
                    // D3D_DRIVER_TYPE_HARDWARE, BGRA support, D3D11_SDK_VERSION
                    Check(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0,
                        7, out device, IntPtr.Zero, out context));
                    ready = true;
                }
                catch (Exception ex) { Log.Warn("screenshot: D3D11 unavailable: " + ex.GetType().Name); }
                lock (_gate)
                {
                    _preparing = false;
                    if (ready && _enabled)
                    {
                        _device = device;
                        _context = context;
                    }
                    else
                    {
                        Release(ref context);
                        Release(ref device);
                        if (_enabled) _retryAfter = DateTime.UtcNow.AddMinutes(1);
                    }
                }
            });
        }

        public BitmapSource TryCapture(Native.RECT bounds)
        {
            lock (_gate)
            {
                if (!_enabled || DateTime.UtcNow < _retryAfter) return null;
                if (_device == IntPtr.Zero) { Prepare(); return null; }
                try
                {
                    return Capture(bounds);
                }
                catch (Exception ex)
                {
                    // Session switch, driver reset, timeout, unavailable duplication
                    // slots, or changed display layout. Never mix old and new frames.
                    Log.Warn("screenshot: DXGI fallback to GDI, " + ex.Message);
                    _retryAfter = DateTime.UtcNow.AddSeconds(10);
                    Release(ref _context);
                    Release(ref _device);
                    return null;
                }
            }
        }

        private sealed class Output : IDisposable
        {
            public Native.RECT Bounds;
            public IntPtr Duplication;
            public bool HasFrame;

            public void ReleaseFrame()
            {
                if (!HasFrame) return;
                HasFrame = false;
                Function<ReleaseFrameFn>(Duplication, 14)(Duplication);
            }

            public void Dispose()
            {
                ReleaseFrame();
                Release(ref Duplication);
            }
        }

        // A single staging texture allows a single CPU readback, even with two
        // displays. Require exact coverage: never sample holes or partial desktops.
        private BitmapSource Capture(Native.RECT bounds)
        {
            var outputs = new List<Output>();
            IntPtr staging = IntPtr.Zero;
            try
            {
                OpenOutputs(outputs, bounds);
                TextureDesc desc = new TextureDesc
                {
                    Width = bounds.Width, Height = bounds.Height, MipLevels = 1, ArraySize = 1,
                    Format = Bgra8, SampleCount = 1, Usage = 3, CpuAccess = 0x20000 // STAGING, READ
                };
                Check(Function<CreateTexture2DFn>(_device, 5)(_device, ref desc, IntPtr.Zero, out staging));
                Stopwatch wait = Stopwatch.StartNew();
                foreach (Output output in outputs) CopyOutput(output, bounds, staging, wait);

                MappedResource mapped;
                Check(Function<MapFn>(_context, 14)(_context, staging, 0, 1, 0, out mapped)); // MAP_READ
                try
                {
                    if (mapped.Data == IntPtr.Zero || mapped.Pitch < checked(bounds.Width * 4))
                        throw new InvalidOperationException("invalid staging stride");
                    // BitmapSource.Create copies the data before Unmap. The unused
                    // alpha byte of desktop pixels is ignored, just as in GDI.
                    BitmapSource image = BitmapSource.Create(bounds.Width, bounds.Height, 96, 96,
                        PixelFormats.Bgr32, null, mapped.Data, checked(mapped.Pitch * bounds.Height), mapped.Pitch);
                    image.Freeze();
                    return image;
                }
                finally { Function<UnmapFn>(_context, 15)(_context, staging, 0); }
            }
            finally
            {
                foreach (Output output in outputs) output.Dispose();
                Release(ref staging);
            }
        }

        private void OpenOutputs(List<Output> outputs, Native.RECT bounds)
        {
            IntPtr dxgi = IntPtr.Zero, adapter = IntPtr.Zero;
            long pixels = 0;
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
                        if (hr == unchecked((int)0x887A0002)) break; // DXGI_ERROR_NOT_FOUND
                        Check(hr);
                        OutputDesc desc;
                        Check(Function<GetOutputDescFn>(output, 7)(output, out desc));
                        if (desc.Attached == 0) continue;
                        Native.RECT r = desc.Bounds;
                        if (desc.Rotation != 1 || r.Width < 1 || r.Height < 1 ||
                            r.Left < bounds.Left || r.Top < bounds.Top || r.Right > bounds.Right || r.Bottom > bounds.Bottom)
                            throw new NotSupportedException("rotated or changed display layout");
                        foreach (Output other in outputs)
                        {
                            Native.RECT s = other.Bounds;
                            if (s.Left < r.Right && s.Top < r.Bottom && s.Right > r.Left && s.Bottom > r.Top)
                                throw new NotSupportedException("overlapping displays");
                        }
                        pixels += (long)r.Width * r.Height;
                        output1 = Query(output, DxgiOutput1);
                        var entry = new Output { Bounds = r };
                        outputs.Add(entry);
                        Check(Function<DuplicateOutputFn>(output1, 22)(output1, _device, out entry.Duplication));
                    }
                    finally
                    {
                        Release(ref output1);
                        Release(ref output);
                    }
                }
            }
            finally
            {
                Release(ref adapter);
                Release(ref dxgi);
            }
            if (pixels != (long)bounds.Width * bounds.Height || outputs.Count != Native.GetSystemMetrics(80)) // SM_CMONITORS
                throw new NotSupportedException("desktop spans adapters or has gaps");
        }

        private void CopyOutput(Output output, Native.RECT bounds, IntPtr staging, Stopwatch wait)
        {
            IntPtr duplication = output.Duplication;
            AcquireNextFrameFn acquire = Function<AcquireNextFrameFn>(duplication, 8);
            for (;;)
            {
                IntPtr resource = IntPtr.Zero, texture = IntPtr.Zero;
                try
                {
                    int remaining = FrameWaitMs - (int)wait.ElapsedMilliseconds;
                    if (remaining <= 0) throw new TimeoutException("no desktop frame");
                    FrameInfo info;
                    Check(acquire(duplication, remaining, out info, out resource));
                    output.HasFrame = true;
                    // The first notification is often only a cursor position.
                    // Its texture can be entirely black on NVIDIA hardware.
                    if (info.LastPresentTime == 0)
                    {
                        output.ReleaseFrame();
                        continue;
                    }
                    texture = Query(resource, D3D11Texture2D);
                    TextureDesc desc;
                    Function<GetTextureDescFn>(texture, 10)(texture, out desc);
                    Native.RECT r = output.Bounds;
                    if (desc.Width != r.Width || desc.Height != r.Height || desc.Format != Bgra8 || desc.SampleCount != 1)
                        throw new InvalidOperationException("unexpected desktop texture");
                    Function<CopyRegionFn>(_context, 46)(_context, staging, 0, r.Left - bounds.Left,
                        r.Top - bounds.Top, 0, texture, 0, IntPtr.Zero);
                    return;
                }
                finally
                {
                    Release(ref texture);
                    Release(ref resource);
                }
            }
        }

        // Minimal x64 COM bindings from dxgi.h, dxgi1_2.h and d3d11.h. The slot
        // numbers at the call sites include IUnknown and all inherited methods.
        // Raw pointers have one owner and are released in the same scope as acquired.
        private const int Bgra8 = 87; // DXGI_FORMAT_B8G8R8A8_UNORM
        private static readonly Guid DxgiDevice = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
        private static readonly Guid DxgiOutput1 = new Guid("00cddea8-939b-4b83-a340-a685226666cc");
        private static readonly Guid D3D11Texture2D = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

        private static void Check(int hr)
        {
            if (hr < 0) Marshal.ThrowExceptionForHR(hr, new IntPtr(-1));
        }

        private static IntPtr Query(IntPtr obj, Guid id)
        {
            IntPtr result;
            Check(Marshal.QueryInterface(obj, ref id, out result));
            return result;
        }

        private static void Release(ref IntPtr obj)
        {
            if (obj == IntPtr.Zero) return;
            Marshal.Release(obj);
            obj = IntPtr.Zero;
        }

        private static T Function<T>(IntPtr obj, int slot) where T : class
        {
            IntPtr address = Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        [StructLayout(LayoutKind.Explicit, Size = 96)]
        private struct OutputDesc
        {
            [FieldOffset(64)] public Native.RECT Bounds; // after WCHAR DeviceName[32]
            [FieldOffset(80)] public int Attached;
            [FieldOffset(84)] public int Rotation;
        }

        [StructLayout(LayoutKind.Sequential, Size = 48)]
        private struct FrameInfo { public long LastPresentTime; }

        [StructLayout(LayoutKind.Sequential)]
        private struct TextureDesc
        {
            public int Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality;
            public int Usage, BindFlags, CpuAccess, MiscFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MappedResource { public IntPtr Data; public int Pitch, DepthPitch; }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("d3d11.dll", ExactSpelling = true)]
        private static extern int D3D11CreateDevice(IntPtr adapter, int driver, IntPtr software, int flags,
            IntPtr levels, int count, int sdk, out IntPtr device, IntPtr level, out IntPtr context);

        private delegate int GetAdapterFn(IntPtr device, out IntPtr adapter);
        private delegate int EnumOutputsFn(IntPtr adapter, int index, out IntPtr output);
        private delegate int GetOutputDescFn(IntPtr output, out OutputDesc desc);
        private delegate int DuplicateOutputFn(IntPtr output, IntPtr device, out IntPtr duplication);
        private delegate int AcquireNextFrameFn(IntPtr duplication, int timeout, out FrameInfo info, out IntPtr resource);
        private delegate int ReleaseFrameFn(IntPtr duplication);
        private delegate void GetTextureDescFn(IntPtr texture, out TextureDesc desc);
        private delegate int CreateTexture2DFn(IntPtr device, ref TextureDesc desc, IntPtr data, out IntPtr texture);
        private delegate void CopyRegionFn(IntPtr context, IntPtr dst, int dstIndex, int x, int y, int z,
            IntPtr src, int srcIndex, IntPtr box);
        private delegate int MapFn(IntPtr context, IntPtr resource, int index, int mode, int flags, out MappedResource mapped);
        private delegate void UnmapFn(IntPtr context, IntPtr resource, int index);
    }
}
