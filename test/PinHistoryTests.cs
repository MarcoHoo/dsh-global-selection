using System;
using System.IO;
using System.Threading;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DshScreenKit
{
    internal static class PinHistoryTests
    {
        private static void Check(bool ok, string operation)
        {
            if (!ok) throw new InvalidOperationException(operation);
        }

        public static void Run()
        {
            string dir = Path.Combine(Path.GetTempPath(), "dsh-pin-store-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var image = PinManager.MakeDevPattern(41, 33);
                VerifyCleanup(dir, image);
                VerifyStore(dir, image);
                VerifyFullQueue(dir, image);
                VerifyUiRecovery(dir, image);
                Console.WriteLine("PASS safe retention of manual, renamed, edited, replaced and legacy PNGs");
            }
            finally
            {
                if (Path.GetDirectoryName(dir) == Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar))
                    Directory.Delete(dir, true);
            }
        }

        private static void VerifyStore(string root, BitmapSource image)
        {
            string dir = Path.Combine(root, "many");
            string other = Path.Combine(root, "other");
            Directory.CreateDirectory(dir);
            byte[] sample = ScreenCaptureService.EncodePng(image);
            for (int i = 0; i < 1200; i++)
            {
                string time = new DateTime(2001, 1, 1).AddSeconds(i).ToString(PinHistoryCleanup.DateFormat,
                    System.Globalization.CultureInfo.InvariantCulture);
                File.WriteAllBytes(Path.Combine(dir, PinHistoryCleanup.Prefix + time + ".png"), sample);
            }
            var queue = new ImageFileQueue();
            var store = new PinHistoryStore(queue);
            store.Configure(dir, 7);
            Check(store.Maintain().Result && !store.Maintain().Result, "coalesce maintenance");
            Check(store.Current.Count == PinHistoryCache.MaxPaths, "bounded cache");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 12; i++) Check(File.Exists(store.Save(image, null).Result), "write history");
            for (int i = 0; i < 10; i++)
            {
                var first = store.Take();
                var next = store.Take();
                Check(first.Result != null && next.Result != null &&
                    first.Result.HistoryPath != next.Result.HistoryPath, "rapid consecutive recall");
            }
            Check(store.Current.ScanCount == 1, "no full rescan per save or recall");
            Console.WriteLine("PASS 1200 files, 12 saves and 20 recalls, scans=" + store.Current.ScanCount +
                " cached=" + store.Current.Count + " elapsedMs=" + clock.ElapsedMilliseconds);

            foreach (var entry in store.Candidates().Result) File.Delete(entry.HistoryPath);
            var older = store.Take().Result;
            Check(older != null && File.Exists(older.HistoryPath) && store.Current.ScanCount == 2, "refill after cached page deleted");
            store.Configure(other, 0);
            Check(store.Candidates().Result.Count == 0, "folder invalidated");
            var ticket = new PinHistoryTicket();
            using (var gate = new ManualResetEventSlim())
            {
                var blocked = queue.Run(() => gate.Wait(5000));
                var saving = store.Save(image, ticket);
                var closing = store.Close(ticket, image, .65, "test");
                var recall = store.Take();
                Check(!recall.IsCompleted && !saving.IsCompleted && !queue.Flush(10), "UI never waits for blocked storage");
                gate.Set();
                Check(blocked.Result && closing.Result && recall.Result != null && recall.Result.HistoryPath == saving.Result
                    && recall.Result.Opacity == .65 && ReferenceEquals(recall.Result.Image, image), "save close recall ordered");
                Check(store.Take().Result == null, "open image reserved");
            }
            Check(store.Close(ticket, image, .6, "test").Result, "closed again");
            store.Configure(other, 14);
            Check(store.Maintain().Result && !store.Maintain().Result, "change retention with no folder change");
            var preserved = store.Take().Result;
            Check(preserved != null && preserved.Opacity == .6 && ReferenceEquals(preserved.Image, image),
                "retention preserves the closed pin");
            Check(store.Close(ticket, image, .6, "test").Result, "close after retention change");
            File.Delete(ticket.Path);
            Check(store.Take().Result == null && store.Current.ClosedCount == 0, "deleted cached PNG");
            string third = store.Save(image, null).Result;
            using (var gate = new ManualResetEventSlim())
            {
                var blocked = queue.Run(() => gate.Wait(5000));
                var old = store.Take();
                store.Configure(dir, 0);
                gate.Set();
                Check(blocked.Result && old.Result == null && File.Exists(third), "no cross-folder recall");
            }
            string invalid = Path.Combine(root, "not-a-directory");
            File.WriteAllText(invalid, "sentinel");
            store.Configure(invalid, 0);
            bool failed = false;
            try { store.Save(image, null).GetAwaiter().GetResult(); }
            catch (IOException) { failed = true; }
            Check(failed && File.ReadAllText(invalid) == "sentinel", "directory failure does not overwrite a file");
            store.Configure(other, 0);
            Check(File.Exists(store.Save(image, null).Result) && queue.Flush(3000), "queue recovers after failure");

            var exporter = new ScreenshotExporter();
            string path = Path.Combine(root, "manual.png");
            byte[] encoded = exporter.Encode(image, path).Result;
            string cached = store.Save(image, null, encoded).Result;
            Check(Convert.ToBase64String(encoded) == Convert.ToBase64String(File.ReadAllBytes(cached))
                && Convert.ToBase64String(encoded) == Convert.ToBase64String(File.ReadAllBytes(path)), "one PNG for explicit save and history");
            Check(!ClipboardWriter.SetImage(image, encoded, 0), "invalid sequence never writes the clipboard");
            Check(queue.Flush(3000) && exporter.Flush(3000), "queues finished");
            Console.WriteLine("PASS async close, recall reservation, stale directory, save errors, shared PNG and clipboard guard");
        }

        private static void VerifyFullQueue(string root, BitmapSource image)
        {
            var queue = new ImageFileQueue();
            var store = new PinHistoryStore(queue);
            store.Configure(Path.Combine(root, "full"), 0);
            var ticket = new PinHistoryTicket();
            string path = store.Save(image, ticket).Result;
            using (var started = new ManualResetEventSlim())
            using (var gate = new ManualResetEventSlim())
            {
                var active = queue.Run(delegate { started.Set(); return gate.Wait(5000); });
                Check(started.Wait(3000), "worker started");
                for (int i = 0; i < 96; i++) Check(!queue.Run(() => true).IsCompleted, "fill queue");
                var failed = store.Save(image, null);
                Check(failed.IsFaulted && failed.Exception.GetBaseException() is InvalidOperationException, "bound normal work");
                var close = store.Close(ticket, image, .75, "overload");
                gate.Set();
                Check(active.Result && close.Result && queue.Flush(3000), "close survives load");
                var next = store.Take().Result;
                Check(next != null && next.HistoryPath == path && next.Opacity == .75 &&
                    next.Image.PixelWidth == image.PixelWidth && !ReferenceEquals(image, next.Image),
                    "recall reopens PNG and preserves opacity at capacity");
            }
            Console.WriteLine("PASS full queue still releases the pin and restores opacity from disk");
        }

        private static void VerifyUiRecovery(string root, BitmapSource image)
        {
            string dir = Path.Combine(root, "ui-recovery");
            string invalid = Path.Combine(root, "blocked-target");
            File.WriteAllText(invalid, "sentinel");
            var dispatcher = Dispatcher.CurrentDispatcher;
            int messages = 0;
            bool onUiThread = false;
            var cfg = new HelperConfig { PinSaveDir = invalid, PinHistoryRetention = "forever" };
            using (var manager = new PinManager(null, cfg, (title, message) => {
                messages++;
                onUiThread = dispatcher.CheckAccess() && !string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(message);
            }, null, null))
            {
                var failed = manager.SaveScreenshotHistory(image, "error");
                PumpUntil(() => messages != 0);
                Check(onUiThread && failed.IsFaulted && File.ReadAllText(invalid) == "sentinel" &&
                    (string)manager.DevState()["lastError"] == "pin-history-save-failed", "UI error notification");
                cfg.PinSaveDir = dir;
                var retry = manager.SaveScreenshotHistory(image, "retry");
                PumpUntil(() => !string.IsNullOrEmpty((string)manager.DevState()["lastHistorySavedPath"]));
                Check(retry.IsCompleted && File.Exists(retry.Result) && messages == 1 &&
                    (string)manager.DevState()["lastHistorySavedPath"] == retry.Result &&
                    (string)manager.DevState()["lastError"] == "", "UI retry success");
                System.Collections.Generic.Dictionary<string, object> snapshot = null;
                manager.CollectDevState(state => snapshot = state);
                PumpUntil(() => snapshot != null);
                Check((int)snapshot["historyFileCount"] == 1 && (int)snapshot["historyUnconsumed"] == 1,
                    "explicit diagnostic state includes disk totals");
            }
            Console.WriteLine("PASS failed save reported on dispatcher, retry clears the error and updates the saved file");
        }

        private static void PumpUntil(Func<bool> done)
        {
            var frame = new DispatcherFrame();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
            timer.Tick += delegate { if (done() || clock.ElapsedMilliseconds >= 5000) frame.Continue = false; };
            timer.Start();
            try { Dispatcher.PushFrame(frame); }
            finally { timer.Stop(); }
            Check(done(), "dispatcher timed out");
        }

        private static void VerifyCleanup(string dir, BitmapSource image)
        {
            const string stem = "DSH_PinHistory_2026-12-19_12-34-56-981";
            var future = DateTime.UtcNow.AddDays(10);
            string legacy = Path.Combine(dir, stem + ".png");
            string manual = Path.Combine(dir, stem + "_" + new string('a', 32) + ".png");
            File.WriteAllBytes(legacy, ScreenCaptureService.EncodePng(image));
            File.Copy(legacy, manual);
            Check(!PinHistoryCleanup.TryRemove(dir, legacy, future) && File.Exists(legacy), "legacy protected");
            Check(!PinHistoryCleanup.TryRemove(dir, manual, future) && File.Exists(manual), "manual protected");
            string first = PinImageService.SaveHistory(image, dir, stem);
            string other = PinImageService.SaveHistory(image, dir, stem);
            Check(first != other && PinHistoryCleanup.IsHistory(first) && File.Exists(other), "independent same-tick writes");
            Check(!PinHistoryCleanup.TryRemove(dir, first, DateTime.UtcNow.AddDays(-1)), "unexpired");
            Check(!PinHistoryCleanup.TryRemove(Path.GetTempPath(), first, future), "other directory");
            Check(PinHistoryCleanup.TryRemove(dir, first, future) && !File.Exists(first), "remove expired owned file");
            string copy = Path.Combine(dir, Path.GetFileName(other).Replace("981_", "982_"));
            File.Copy(other, copy);
            Check(!PinHistoryCleanup.TryRemove(dir, copy, future), "renamed file");
            var stamp = File.GetLastWriteTimeUtc(other);
            byte[] bytes = File.ReadAllBytes(other);
            bytes[bytes.Length / 2] ^= 1;
            File.WriteAllBytes(other, bytes);
            File.SetLastWriteTimeUtc(other, stamp);
            Check(!PinHistoryCleanup.TryRemove(dir, other, future) && File.Exists(other), "same size edited pixels");
            string replaced = PinImageService.SaveHistory(image, dir, stem);
            string error;
            using (File.Open(replaced, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Check(!ScreenCaptureService.SavePng(image, replaced, out error) && File.Exists(replaced), "failed replace keeps original");
            }
            Check(ScreenCaptureService.SavePng(image, replaced, out error), "explicit save");
            Check(!PinHistoryCleanup.TryRemove(dir, replaced, future) && File.Exists(replaced), "user replacement");
            Check(Directory.GetFiles(dir, "*.tmp").Length == 0, "clean temp files");
        }
    }
}
