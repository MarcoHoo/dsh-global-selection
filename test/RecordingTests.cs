// Compile with native/build.ps1 -TestRecording. Synthetic pixels and tones only.
using System;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;

namespace DshScreenKit
{
    internal static partial class RecordingTests
    {
        private static string output;

        public static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == RecordingEncoder.Argument) return RecordingEncoder.Run();
            try
            {
                string probe = Environment.GetEnvironmentVariable("DSH_AUDIO_CONNECTION_TEST");
                if (probe == "count-only-3s" || probe == "loopback-only-3s" || probe == "microphone-only-3s")
                {
                    TestConnections(probe != "microphone-only-3s", probe != "loopback-only-3s");
                    return 0;
                }
                output = Environment.GetEnvironmentVariable("DSH_TEST_VIDEO_DIR") ??
                    Path.Combine(Path.GetTempPath(), "dsh-recording-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(output);
                if (Environment.GetEnvironmentVariable("DSH_TEST_RECORDING_UI") == "1") return RunUI();
                if (Environment.GetEnvironmentVariable("DSH_TEST_PATTERN_WINDOW") == "1") { TestPatternWindows(); return 0; }
                Console.WriteLine("Test output: " + output);
                if (Environment.GetEnvironmentVariable("DSH_TEST_RECORDING_STRESS") == "1")
                {
                    TestEncodingLoad(320, 240, 70, 3);
                    TestEncodingLoad(1920, 1080, 0, 8);
                    TestEncodingLoad(3840, 2160, 0, 4);
                    TestEncodingLoad(3840, 2160, 0, 4, 2);
                    TestEncodingLoad(3840, 2160, 0, 4, 3);
                    TestEncodingLoad(800, 450, 0, 4, 1, true);
                    TestEncodingLoad(1280, 720, 0, 4, 1, true);
                    TestRestarts(false);
                    TestRestarts(true);
                    return 0;
                }
                TestSizes();
                TestQualityPreference();
                TestGif();
                if (Environment.GetEnvironmentVariable("DSH_LIST_AUDIO_DEVICES") == "1")
                {
                    foreach (bool mic in new[] { false, true })
                    {
                        var devices = WasapiInput.Devices(mic);
                        Console.WriteLine("Audio devices (mic=" + mic + ") " + devices.Count);
                        foreach (RecordingDevice device in devices)
                            Require(device.Id.Length > 0 && device.Name.Length > 0, "missing endpoint metadata");
                    }
                }
                TestWriter(false);
                TestWriter(true);
                TestPadding();
                TestDownsample();
                TestCancel();
                TestSaveDirectory();
                TestOutputFailures();
                TestAudioLoss();
                TestTrayAtStartup();
                for (int mode = 0; mode < 4; mode++) TestSession(mode, 3);
                if (Environment.GetEnvironmentVariable("DSH_TEN_MINUTE_MIX") == "1")
                    TestSession(3, 600);
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        // Explicit opt-in only. Keep the default output active with digital
        // silence so loopback produces packets even on an otherwise idle PC.
        private static void TestConnections(bool outputDevice, bool inputDevice)
        {
            using (var silence = new MemoryStream())
            using (var wave = new BinaryWriter(silence))
            {
                int bytes = 48000 * 4 * 4;
                wave.Write(0x46464952); wave.Write(36 + bytes); wave.Write(0x45564157);
                wave.Write(0x20746d66); wave.Write(16); wave.Write((short)1); wave.Write((short)2);
                wave.Write(48000); wave.Write(192000); wave.Write((short)4); wave.Write((short)16);
                wave.Write(0x61746164); wave.Write(bytes); wave.Write(new byte[bytes]);
                wave.Flush(); silence.Position = 0;
                int playback = 0, voice = 0;
                using (var player = new System.Media.SoundPlayer(silence))
                using (var speakers = outputDevice ? (WasapiInput)WasapiInput.Open(false, "") : null)
                using (var mic = inputDevice ? (WasapiInput)WasapiInput.Open(true, "") : null)
                {
                    if (outputDevice) { player.Load(); player.Play(); }
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    if (speakers != null) speakers.Start();
                    if (mic != null) mic.Start();
                    while (clock.ElapsedMilliseconds < 2970)
                    {
                        if (speakers != null) playback += speakers.ReadPackets(null);
                        if (mic != null) voice += mic.ReadPackets(null);
                        System.Threading.Thread.Sleep(8);
                    }
                    if (outputDevice) player.Stop();
                }
                Console.WriteLine("Default device packets, loopback=" + playback + " microphone=" + voice);
                Require((!outputDevice || playback > 0) && (!inputDevice || voice > 0), "No packets");
            }
        }

        private static void TestSizes()
        {
            var screens = new[] { new Rectangle(-3840, -700, 3840, 2160), new Rectangle(0, 0, 1920, 1080) };
            Require(RecordingArea.Cover(new Rectangle(-400, 30, 801, 501), screens).Length == 2 &&
                RecordingArea.Cover(new Rectangle(-400, -30, 801, 501), screens) == null &&
                RecordingArea.Cover(new Rectangle(-400, 0, 801, 501), new[] { screens[0], screens[0], screens[1] }) == null,
                "physical monitor tiling and desktop gaps");
            var odd = new VideoFormat(1131, 815, RecordingQuality.Original);
            Require(odd.Width == 1132 && odd.Height == 816 && odd.ContentWidth == 1131 && odd.ContentHeight == 815, "odd");
            var sd = new VideoFormat(2160, 3840, RecordingQuality.Standard);
            Require(sd.Width == 720 && sd.Height == 1280, "portrait");
            var hd = new VideoFormat(3840, 2160, RecordingQuality.High);
            Require(hd.Width == 1920 && hd.Height == 1080, "landscape");
            var mon = new Rectangle(-3840, 0, 3840, 2160);
            Size size = new Size(300, 50);
            Require(RecordingArea.Controls(mon, mon, size, 6).IsEmpty, "full screen tray");
            foreach (Rectangle r in new[] { new Rectangle(-3840, 100, 3000, 2060),
                new Rectangle(-2300, 0, 2300, 2160), new Rectangle(-900, 100, 900, 600) })
            {
                var control = RecordingArea.Controls(r, mon, size, 8);
                Require(mon.Contains(control) && !r.IntersectsWith(control), "control in recording");
            }
            Console.WriteLine("PASS encoding dimensions and control placement");
        }

        private static void TestQualityPreference()
        {
            var cfg = new HelperConfig();
            Require(cfg.DefaultRecordingQuality == RecordingQuality.High, "existing installations start in HD");
            foreach (string level in new[] { "standard", "original", "high" })
            {
                HelperConfig.ApplyFrom(cfg, new System.Collections.Generic.Dictionary<string, object> {
                    { "recordingQuality", level }
                });
                var options = new RecordingOptions(cfg.Clone().DefaultRecordingQuality);
                var mp4 = new VideoFormat(3840, 2160, options.CurrentQuality);
                Require(mp4.Width == (level == "standard" ? 1280 : level == "original" ? 3840 : 1920), "MP4 " + level);
                options.Gif = true;
                var gif = new VideoFormat(3840, 2160, options.CurrentQuality, true);
                Require(gif.Width == (level == "standard" ? 800 : 1280) &&
                    gif.FrameRate == (level == "standard" ? 10 : 15), "GIF " + level);
            }
            Console.WriteLine("PASS recording preferences, original maps to HD for GIF");
        }

        private static void TestGif()
        {
            var sd = new VideoFormat(1920, 1080, RecordingQuality.Standard, true);
            var hd = new VideoFormat(1080, 1920, RecordingQuality.High, true);
            Require(sd.Width == 800 && sd.Height == 450 && sd.FrameRate == 10 &&
                hd.Width == 720 && hd.Height == 1280 && hd.FrameRate == 15, "GIF presets");
            string dir = Path.Combine(output, "gif-" + Guid.NewGuid().ToString("N"));
            var files = new RecordingFiles(dir, true);
            var format = new VideoFormat(319, 239, RecordingQuality.High, true);
            using (var buffer = new VideoDib(319, 239))
            using (var writer = new GifWriter(files.Temporary, format))
            {
                Require(RecordingRecovery.Find(dir).Count == 0, "skip live file");
                var pixels = new int[319 * 239];
                var random = new Random(29);
                for (int i = 0; i < pixels.Length; i++) pixels[i] = random.Next(0x1000000);
                Marshal.Copy(pixels, 0, buffer.Pixels, pixels.Length);
                writer.VideoFrame(buffer.Pixels, 0, 666666);
                Array.Clear(pixels, 0, pixels.Length);
                Marshal.Copy(pixels, 0, buffer.Pixels, pixels.Length);
                writer.VideoFrame(buffer.Pixels, 666666, 666667);
                writer.VideoFrame(buffer.Pixels, 1333333, 666667);
                Marshal.WriteInt32(buffer.Pixels, 4 * (pixels.Length - 1), 0x12ab34);
                writer.VideoFrame(buffer.Pixels, 2000000, 666666);
                writer.Finish(4000000);
                Require(writer.Frames == 3, "static frame merged");
            }
            Require(GifFile.IsComplete(files.Temporary), "GIF blocks");
            File.WriteAllText(Path.Combine(dir, ".dsh-other.part.gif"), "untouched");
            string path = RecordingRecovery.Find(dir)[0].Recover();
            using (var image = Image.FromFile(path))
            {
                var time = System.Drawing.Imaging.FrameDimension.Time;
                Require(image.Width == 319 && image.Height == 239 && image.GetFrameCount(time) == 3, "GIF decode");
                var delays = image.GetPropertyItem(0x5100).Value;
                Require(BitConverter.ToInt32(delays, 0) == 7 && BitConverter.ToInt32(delays, 4) == 13 &&
                    BitConverter.ToInt32(delays, 8) == 20 && BitConverter.ToUInt16(image.GetPropertyItem(0x5101).Value, 0) == 0,
                    "GIF timing and loop");
                image.SelectActiveFrame(time, 2);
                Require((((Bitmap)image).GetPixel(318, 238).ToArgb() & 0xffffff) == 0x12ab34, "GIF last pixel");
            }
            File.Copy(path, files.Temporary);
            using (var file = File.OpenWrite(files.Temporary)) file.SetLength(file.Length - 5);
            Require(!GifFile.IsComplete(files.Temporary), "incomplete GIF");
            var broken = RecordingRecovery.Find(dir)[0];
            string repaired = broken.Recover();
            using (var image = Image.FromFile(repaired))
                Require(image.GetFrameCount(System.Drawing.Imaging.FrameDimension.Time) == 2 &&
                    GifFile.IsComplete(repaired) && File.Exists(broken.Path), "keep all complete frames, preserve original");
            broken.Delete();
            var empty = new RecordingFiles(dir);
            var invalid = RecordingRecovery.Find(dir);
            Require(invalid.Count == 1 && invalid[0].Recover() == null && File.Exists(empty.Temporary), "invalid MP4 retained");
            invalid[0].Delete();
            Require(RecordingRecovery.Find(dir).Count == 0, "skip unrelated file");
            var options = new RecordingOptions { Gif = true, Folder = dir, Speakers = true, Microphone = true,
                SpeakersId = "out", MicrophoneId = "in", GifQuality = RecordingQuality.High };
            int devices = 0;
            var session = new RecordingSession(options, new Rectangle(0, 0, 320, 240), delegate { return new Signals(); },
                delegate { devices++; throw new InvalidOperationException(); });
            RecordingResult result = null;
            session.Completed += delegate(RecordingSession s, RecordingResult r) { result = r; };
            session.Changed += delegate { if (session.State == RecordingState.Ready) session.Begin(); };
            session.Prepare();
            Require(SpinWait.SpinUntil(delegate { return session.Elapsed > 4500000; }, 5000) && session.Pause(), "GIF pause");
            long paused = session.Elapsed;
            Thread.Sleep(250);
            Require(session.Elapsed == paused, "GIF clock paused");
            session.Resume(false);
            Require(SpinWait.SpinUntil(delegate { return session.Elapsed > 11000000; }, 5000), "GIF resume");
            session.Stop("displayLost");
            Require(session.Wait(5000) && result != null && result.Path != null && result.Path.EndsWith(".gif") &&
                Path.GetFileName(result.Path).StartsWith("Recording_") && result.Error == "displayLost" &&
                result.Frames > 4 && GifFile.IsComplete(result.Path) && devices == 0 && options.Speakers &&
                options.Microphone && RecordingRecovery.Find(dir).Count == 0, "silent GIF session");
            Console.WriteLine("PASS looping GIF, odd size, delta, recovery, zero audio opens, pause and interruption. " + result.Path);
        }

        private static void TestWriter(bool audio)
        {
            var format = new VideoFormat(320, 240, RecordingQuality.Original);
            string path = Path.Combine(output, (audio ? "audio" : "silent") + ".mp4");
            var pixels = new int[320 * 240];
            var pcm = new short[3200];
            GCHandle buffer = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                using (var writer = new Mp4Writer(path, format, audio, true))
                {
                    for (int i = 0; i < 60; i++)
                    {
                        for (int j = 0; j < pixels.Length; j++)
                            pixels[j] = j % 320 < 5 * i ? 0xff00 : j < pixels.Length / 2 ? 0xff0000 : 0x0000ff;
                        long t = i * Mp4Writer.Second / 30;
                        writer.VideoFrame(buffer.AddrOfPinnedObject(), t, (i + 1) * Mp4Writer.Second / 30 - t);
                        if (!audio) continue;
                        for (int j = 0; j < 1600; j++)
                            pcm[j * 2] = pcm[j * 2 + 1] = (short)(9000 * Math.Sin((i * 1600 + j) * Math.PI * 880 / 48000));
                        writer.AudioFrames(pcm, 1600, 1600 * i);
                    }
                    writer.Finish();
                }
                Require(new FileInfo(path).Length > 1000, "empty MP4");
                Console.WriteLine("PASS writer " + (audio ? "AAC" : "silent"));
            }
            finally { buffer.Free(); }
        }

        private static void TestPadding()
        {
            using (var src = new VideoDib(1131, 815))
            using (var dst = new VideoDib(1132, 816))
            {
                Marshal.WriteInt32(src.Pixels, (1131 * 815 - 1) * 4, 0x123456);
                dst.CopyFrom(src, 1131, 815);
                dst.Pad(1131, 815);
                for (int x = 1130; x < 1132; x++)
                for (int y = 814; y < 816; y++)
                    Require((Marshal.ReadInt32(dst.Pixels, (y * 1132 + x) * 4) & 0xffffff) == 0x123456, "edge padding");
            }
            Console.WriteLine("PASS 1131 x 815 edge padding");
        }

        private static void TestDownsample()
        {
            const int w = 113, h = 81;
            var random = new Random(137);
            using (var dst = new VideoDib(w, h))
            foreach (int n in new[] { 2, 3, 2 })
            using (var src = new VideoDib(w * n, h * n))
            {
                byte[] input = new byte[w * h * n * n * 4], result = new byte[w * h * 4];
                random.NextBytes(input);
                Marshal.Copy(input, 0, src.Pixels, input.Length);
                dst.CopyFrom(src, w, h);
                Marshal.Copy(dst.Pixels, result, 0, result.Length);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                for (int channel = 0; channel < 3; channel++)
                {
                    int sum = 0;
                    for (int dy = 0; dy < n; dy++)
                    for (int dx = 0; dx < n; dx++)
                        sum += input[((y * n + dy) * w * n + x * n + dx) * 4 + channel];
                    int expected = (sum + n * n / 2) / (n * n);
                    Require(result[(y * w + x) * 4 + channel] == expected, "averaged color or edge");
                }
            }
            Console.WriteLine("PASS half and third scale match per-channel averages including the final row and column");
        }

        private static void TestCancel()
        {
            int files = Directory.GetFiles(output).Length;
            var session = new RecordingSession(new RecordingOptions { Folder = output, Speakers = false },
                new Rectangle(0, 0, 320, 240), delegate { throw new Exception("captured before countdown"); }, null);
            session.Changed += delegate(RecordingSession s) { if (s.State == RecordingState.Ready) s.Stop(null); };
            session.Prepare();
            Require(session.Wait(15000) && Directory.GetFiles(output).Length == files, "canceled recording left files");
        }

        private sealed class Signals : IVideoFrames
        {
            private readonly int[] _image = new int[320 * 240];
            private GCHandle _handle;
            public long Origin;
            public Signals()
            {
                _handle = GCHandle.Alloc(_image, GCHandleType.Pinned);
                for (int i = 0; i < _image.Length; i++) _image[i] = i < 320 * 120 ? 0x5060d0 : 0x10a070;
            }
            public static bool Pulse(double seconds)
            {
                double phase = seconds % 2;
                return phase >= .45 && phase < .75;
            }
            public IntPtr Capture()
            {
                if (Origin == 0) Origin = RecordingTime.Now;
                double t = (RecordingTime.Now - Origin) / 10000000.0;
                int color = Pulse(t) ? 0xffffff : 0;
                for (int row = 0; row < 60; row++)
                for (int x = 0; x < 320; x++)
                    _image[row * 320 + x] = x < 80 ? color : (x < 80 + (int)(t * 96) % 240 ? 0xf09050 : 0x204080);
                return _handle.AddrOfPinnedObject();
            }
            public void Dispose() { _handle.Free(); }
        }

        private static void TestSaveDirectory()
        {
            string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "dsh-screenkit");
            Require(HistoryStore.StoragePath == Path.Combine(local, "history.json"), "default translation history");
            Require(RecordingOptions.DefaultFolder() == Path.Combine(local, "Recordings") &&
                PinManager.DefaultPinHistoryDir() == Path.Combine(local, "pin-history"), "default data folders");
            Log.Init(Path.Combine(output, "helper.log"));
            var defaults = new RecordingFiles(" ");
            Require(Path.GetDirectoryName(defaults.Temporary) == Path.Combine(Path.GetFullPath(output), "Recordings"),
                "empty configuration should use the data root");
            defaults.DiscardEmptyRecording();
            string custom = Path.Combine(output, "自定义 录屏", "MP4");
            var config = new HelperConfig { PinSaveDir = "unchanged" };
            HelperConfig.ApplyFrom(config, new System.Collections.Generic.Dictionary<string, object> {
                { "recordingSaveDir", "  " + custom + " " }
            });
            Require(config.Clone().RecordingSaveDir == custom && config.PinSaveDir == "unchanged", "folder config");
            var files = new RecordingFiles(config.RecordingSaveDir);
            Require(Path.GetDirectoryName(files.Temporary) == Path.GetFullPath(custom), "custom recording folder");
            files.DiscardEmptyRecording();
            foreach (string invalid in new[] { "relative", @"\root-relative", "C:relative" })
            {
                try { RecordingFiles.EnsureFolder(invalid); }
                catch (IOException) { continue; }
                throw new InvalidOperationException("accepted relative path");
            }
            Console.WriteLine("PASS default sibling folders, independent custom recording folder, relative paths rejected");
        }

        private static void TestOutputFailures()
        {
            string notDirectory = Path.Combine(output, "silent.mp4");
            RecordingResult result = null;
            var region = new Rectangle(0, 0, 320, 240);
            var session = new RecordingSession(new RecordingOptions { Folder = notDirectory, Speakers = false },
                region, delegate { return new Signals(); }, null);
            session.Completed += delegate(RecordingSession s, RecordingResult r) { result = r; };
            session.Prepare();
            Require(session.Wait(5000) && result != null && result.Error == "storage" &&
                RecordingFiles.IsFinalized(notDirectory), "write failure reported before countdown");
            var stamp = new DateTime(2026, 1, 23, 4, 5, 6);
            string last = null;
            for (int i = 0; i < 2; i++)
            {
                var names = new RecordingFiles(output);
                Require(!RecordingFiles.IsFinalized(names.Temporary), "empty file considered finalized");
                File.Copy(notDirectory, names.Temporary, true);
                names.Publish(stamp);
                string expected = "Recording_20260123_040506" + (i == 0 ? "" : "_1") + ".mp4";
                Require(Path.GetFileName(names.Published) == expected, "English recording filename and collision suffix");
                Require(names.Published != last && (last == null || File.Exists(last)), "file overwritten");
                if (last != null) File.Delete(last);
                last = names.Published;
            }
            File.Delete(last);
            Console.WriteLine("PASS storage failures and filename collision");
        }

        private static void TestTrayAtStartup()
        {
            var options = new RecordingOptions { Folder = output, Speakers = false };
            int sources = 0;
            using (var opened = new ManualResetEventSlim(false))
            using (var allowFrame = new ManualResetEventSlim(false))
            {
                var s = new RecordingSession(options, new Rectangle(0, 0, 320, 240), delegate
                {
                    sources++;
                    opened.Set();
                    Require(allowFrame.Wait(8000), "blocked frame source");
                    return new Signals();
                }, null);
                RecordingResult result = null;
                s.Changed += delegate { if (s.State == RecordingState.Ready) s.Begin(); };
                s.Completed += delegate(RecordingSession session, RecordingResult r) { result = r; };
                s.Prepare();
                Require(opened.Wait(6000) && !s.Pause(true), "hold before initial frame");
                allowFrame.Set();
                Thread.Sleep(100);
                Require(s.State == RecordingState.Starting && s.Elapsed == 0 && sources == 1, "captured menu");
                s.MenuClosed();
                Require(SpinWait.SpinUntil(delegate { return s.Elapsed > 2200000; }, 8000), "no fresh frame");
                s.Stop("displayLost");
                Require(s.Wait(8000) && sources == 2 && result != null && result.Error == "displayLost" &&
                    result.Path != null && RecordingFiles.IsFinalized(result.Path), "interruption should save existing frames");
                File.Delete(result.Path);
            }
            Console.WriteLine("PASS tray during startup, fresh source and saving on display interruption");
        }

        private sealed class DroppedDevice : IRecordingAudio
        {
            public string EndpointId { get { return "disconnected-mic"; } }
            private long _start;
            public bool Released;
            public void Start() { _start = RecordingTime.Now; }
            public void Drain(AudioTrack track)
            {
                if (RecordingTime.Now > _start + 4000000) throw new AudioDeviceException(true, new IOException());
            }
            public void Dispose() { Released = true; }
        }

        private static void TestAudioLoss()
        {
            var options = new RecordingOptions { Folder = output, Speakers = true, Microphone = true };
            var region = new Rectangle(0, 0, 320, 240);
            var fault = new DroppedDevice();
            int micRequests = 0, speakers = 0;
            Signals frames = null;
            var s = new RecordingSession(options, region, delegate { return frames = new Signals(); },
                delegate(bool mic, string id)
                {
                    if (!mic) { speakers++; return new Tone(false, id, delegate { return frames.Origin; }); }
                    if (++micRequests == 1) return fault;
                    Require(id == fault.EndpointId, "microphone changed silently");
                    throw new AudioDeviceException(true, new IOException());
                });
            RecordingResult result = null;
            s.Completed += delegate(RecordingSession session, RecordingResult r) { result = r; };
            s.Changed += delegate { if (s.State == RecordingState.Ready) s.Begin(); };
            s.Prepare();
            Require(SpinWait.SpinUntil(delegate { return s.State == RecordingState.Paused; }, 8000) &&
                s.LostDevice != null && s.LostDevice.Microphone, "disconnect should pause");
            long elapsed = s.Elapsed;
            Thread.Sleep(100);
            Require(s.Elapsed == elapsed && fault.Released, "device not released on pause");
            s.Resume(false);
            Require(SpinWait.SpinUntil(delegate { return s.State == RecordingState.Paused; }, 5000) &&
                micRequests == 2 && s.LostDevice != null, "retry the same device");
            s.Resume(true);
            Require(SpinWait.SpinUntil(delegate { return s.Elapsed >= elapsed + 9000000; }, 5000), "mute and continue");
            s.Stop(null);
            Require(s.Wait(8000) && result != null && result.Path != null && result.Error == null &&
                micRequests == 2 && speakers == 3 && RecordingFiles.IsFinalized(result.Path), "mute after device loss");
            File.Move(result.Path, Path.Combine(output, "lost-device-" + Guid.NewGuid().ToString("N") + ".mp4"));
            Console.WriteLine("PASS device loss, pause, retry original endpoint and resume without microphone");
        }

        private sealed class BusyFrames : IVideoFrames
        {
            private readonly VideoDib _buffer;
            private readonly VideoDib _scaled;
            private readonly Graphics _graphics;
            private readonly int _delay;
            public long Origin;
            public BusyFrames(int w, int h, int delay, int factor)
            {
                _delay = delay;
                _buffer = new VideoDib(w, h);
                if (factor != 1) _scaled = new VideoDib(w / factor, h / factor);
                _graphics = Graphics.FromHdc(_buffer.DC);
            }
            public IntPtr Capture()
            {
                if (_delay != 0) Thread.Sleep(_delay);
                if (Origin == 0) Origin = RecordingTime.Now;
                double t = (RecordingTime.Now - Origin) / 10000000.0;
                _graphics.Clear(Color.MidnightBlue);
                for (int y = ((int)(t * 260) % 38) - 38; y < _buffer.Height; y += 38)
                    _graphics.FillRectangle(Brushes.LightSteelBlue, 82, y, (int)(_buffer.Width * .63), 9);
                _graphics.FillRectangle(Signals.Pulse(t) ? Brushes.White : Brushes.Black, 0, 0, 80, 60);
                _graphics.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
                if (_scaled != null)
                {
                    _scaled.CopyFrom(_buffer, _scaled.Width, _scaled.Height);
                    return _scaled.Pixels;
                }
                return _buffer.Pixels;
            }
            public void Dispose() { _graphics.Dispose(); _buffer.Dispose(); if (_scaled != null) _scaled.Dispose(); }
        }

        private static void TestEncodingLoad(int width, int height, int delay, int seconds, int factor = 1, bool gif = false)
        {
            var opt = new RecordingOptions { Folder = output, Quality = RecordingQuality.Original, Microphone = true };
            opt.Gif = gif;
            opt.GifQuality = width > 800 ? RecordingQuality.High : RecordingQuality.Standard;
            BusyFrames frames = null;
            var area = new Rectangle(0, 0, width / factor, height / factor);
            var s = new RecordingSession(opt, area, delegate { return frames = new BusyFrames(width, height, delay, factor); },
                delegate(bool mic, string id) { return new Tone(mic, id, delegate { return frames.Origin; }); });
            RecordingResult result = null;
            s.Completed += delegate(RecordingSession session, RecordingResult r) { result = r; };
            s.Changed += delegate { if (s.State == RecordingState.Ready) s.Begin(); };
            var process = Process.GetCurrentProcess();
            TimeSpan cpu = process.TotalProcessorTime;
            s.Prepare();
            Require(SpinWait.SpinUntil(delegate { return s.Elapsed >= seconds * Mp4Writer.Second ||
                s.State == RecordingState.Finished; }, 20000), "capture timeout");
            s.Stop(null);
            Require(s.Wait(12000) && result != null && result.Path != null && result.Error == null, "load test " + width);
            process.Refresh();
            Console.WriteLine("PASS {0}x{1} delay={2} frames={3} seconds={4:F3} CPU-time={5:F2}s peakResident={6}MiB {7}",
                area.Width, area.Height, delay, result.Frames, result.Duration / 10000000.0,
                (process.TotalProcessorTime - cpu).TotalSeconds, process.PeakWorkingSet64 >> 20, result.Path);
        }

        private static void TestRestarts(bool gif)
        {
            var area = new Rectangle(0, 0, 320, 240);
            var options = new RecordingOptions { Folder = output, Speakers = false, Gif = gif };
            var process = Process.GetCurrentProcess();
            for (int i = 1; i <= 20; i++)
            {
                var s = new RecordingSession(options, area, delegate { return new Signals(); }, null);
                RecordingResult result = null;
                s.Completed += delegate(RecordingSession recording, RecordingResult r) { result = r; };
                s.Changed += delegate { if (s.State == RecordingState.Ready) s.Begin(); };
                s.Prepare();
                Require(SpinWait.SpinUntil(delegate { return s.Elapsed > 1400000; }, 8000), "restart timeout");
                for (int j = 0; j < 3; j++)
                {
                    Require(s.Pause(), "rapid pause");
                    s.Resume(false);
                    Require(SpinWait.SpinUntil(delegate { return s.State == RecordingState.Running; }, 7000), "rapid resume");
                }
                Thread.Sleep(80);
                s.Pause();
                s.Stop(null);
                Require(s.Wait(8000) && result != null && result.Path != null && result.Error == null &&
                    RecordingFiles.IsFinalized(result.Path), "restart failed");
                File.Delete(result.Path);
                if (i % 5 == 0)
                {
                    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                    process.Refresh();
                    Console.WriteLine("PASS {0} restarts, handles={1} privateMiB={2}", i, process.HandleCount, process.PrivateMemorySize64 >> 20);
                }
            }
        }

        private sealed class Tone : IRecordingAudio
        {
            public string EndpointId { get; private set; }
            private readonly bool _mic;
            private readonly Func<long> _first;
            private readonly float[] _signal = new float[960];
            private long _samples;
            public Tone(bool mic, string id, Func<long> first)
            {
                _first = first;
                _mic = mic;
                EndpointId = mic ? "test-mic" : "test-speakers";
                Require(id == "" || id == EndpointId, "changed device during pause");
            }
            public void Start() { }
            public void Drain(AudioTrack track)
            {
                int rate = _mic ? 44100 : 48000;
                int channels = _mic ? 1 : 2;
                long origin = _first();
                long count = (RecordingTime.Now - origin) * rate / Mp4Writer.Second;
                for (; _samples + rate / 100 <= count; _samples += rate / 100)
                {
                    for (int i = 0; i < rate / 100; i++)
                    {
                        double t = (double)(_samples + i) / rate;
                        float v = Signals.Pulse(t) ? (float)(.6 * Math.Sin(2 * Math.PI * (_mic ? 880 : 440) * t)) : 0;
                        _signal[i * channels] = v;
                        if (channels == 2) _signal[i * 2 + 1] = v;
                    }
                    track.Append(origin + _samples * Mp4Writer.Second / rate, _signal, rate / 100, rate, channels);
                }
            }
            public void Dispose() { }
        }

        private static void TestSession(int mode, int seconds)
        {
            Signals signals = null;
            var options = new RecordingOptions { Folder = output, Speakers = (mode & 1) != 0, Microphone = (mode & 2) != 0 };
            var area = new Rectangle(-320, 0, 320, 240);
            var session = new RecordingSession(options, area, delegate { return signals = new Signals(); },
                delegate(bool mic, string id) { return new Tone(mic, id, delegate { return signals.Origin; }); });
            RecordingResult result = null;
            session.Changed += delegate(RecordingSession s) { if (s.State == RecordingState.Ready) s.Begin(); };
            session.Completed += delegate(RecordingSession s, RecordingResult r) { result = r; };
            var wall = Stopwatch.StartNew();
            session.Prepare();
            int pauses = 0;
            long pauseAt = seconds > 60 ? 120 : 1;
            while (session.Elapsed < seconds * Mp4Writer.Second && session.State != RecordingState.Finished)
            {
                Require(wall.Elapsed.TotalSeconds < seconds + 40, "session timeout");
                if (session.Elapsed >= pauseAt * Mp4Writer.Second && session.Pause())
                {
                    long frozen = session.Elapsed;
                    Thread.Sleep(seconds > 60 ? 1000 : 180);
                    Require(session.State == RecordingState.Paused && session.Elapsed == frozen, "pause clock");
                    session.Resume(false);
                    pauses++;
                    pauseAt += seconds > 60 ? 120 : 1;
                }
                Thread.Sleep(10);
            }
            session.Stop(null); session.Stop(null);
            Require(session.Wait(15000) && result != null, "finalization timeout");
            Require(result.Path != null && result.Error == null && result.DeviceError == null, "encoding failed: " + result.Error);
            Require(Math.Abs(result.Duration - seconds * Mp4Writer.Second) < 1000000 && pauses > 0, "paused time leaked");
            Console.WriteLine("PASS mode={0} duration={1:F3}s wall={2:F3}s frames={3} pauses={4} path={5}",
                mode, result.Duration / 10000000.0, wall.Elapsed.TotalSeconds, result.Frames, pauses, result.Path);
        }
    }
}
