using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    internal sealed class PinHistoryTicket
    {
        // The serial file queue resolves this path before processing a close
        // or recall queued while the PNG was still being encoded.
        public volatile string Path;
    }

    internal sealed class PinHistoryEntry
    {
        public readonly string HistoryPath;
        public BitmapSource Image;
        public double Opacity;
        public string Source;
        public long Length, LastWrite;

        public PinHistoryEntry(string path) { HistoryPath = path; }

        public bool Matches(FileInfo info)
        {
            return info.Exists && info.Length == Length && info.LastWriteTimeUtc.Ticks == LastWrite;
        }
    }

    // All mutations occur on ImageFileQueue. Cache the newest paths and a
    // smaller set of closed-window images. File existence is always rechecked.
    internal sealed class PinHistoryCache
    {
        internal const int MaxPaths = 256;
        private const int MaxClosed = 32;
        private const long MaxPixelsBytes = 96L * 1024 * 1024;
        private readonly SortedSet<string> _paths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<PinHistoryEntry> _closed = new List<PinHistoryEntry>();
        private long _bytes;
        private DateTime _lastScan, _lastMaintenance;
        private bool _overflow;

        public readonly string DirectoryPath;
        public volatile int Days;
        private int _lastMaintenanceDays;
        public int ScanCount { get; private set; }
        public int Count { get { return _paths.Count; } }
        public bool PageExhausted { get { return _overflow && _paths.Count == 0; } }
        public int ClosedCount { get { return _closed.Count; } }
        public bool NeedsCleanup { get { return Days > 0 && (Days != _lastMaintenanceDays || DateTime.UtcNow - _lastMaintenance >= TimeSpan.FromHours(6)); } }

        public PinHistoryCache(string directory, int days)
        {
            DirectoryPath = directory;
            Days = days;
        }

        public bool ContainsPath(string path)
        {
            return !string.IsNullOrEmpty(path) && PinHistoryCleanup.IsHistory(path) &&
                string.Equals(Path.GetDirectoryName(path), DirectoryPath, StringComparison.OrdinalIgnoreCase);
        }

        public void Add(string path)
        {
            if (!ContainsPath(path)) return;
            _paths.Add(path);
            if (_paths.Count > MaxPaths)
            {
                _paths.Remove(_paths.Min);
                _overflow = true;
            }
        }

        public void Close(string path, BitmapSource image, double opacity, string source)
        {
            if (!ContainsPath(path)) return;
            Forget(path);
            var info = new FileInfo(path);
            if (!info.Exists) return;
            var item = new PinHistoryEntry(path) { Source = source, Opacity = opacity,
                Length = info.Length, LastWrite = info.LastWriteTimeUtc.Ticks };
            long size = image == null ? 0 : PinImageService.Size(image);
            if (image != null && size <= MaxPixelsBytes) { item.Image = image; _bytes += size; }
            _closed.Add(item);
            while (_closed.Count > MaxClosed || _bytes > MaxPixelsBytes) DropClosed(0);
            Add(path);
        }

        private void DropClosed(int index)
        {
            var item = _closed[index];
            if (item.Image != null) _bytes -= PinImageService.Size(item.Image);
            _closed.RemoveAt(index);
        }

        public bool HasClosedState(string path)
        {
            return _closed.Exists(e => string.Equals(e.HistoryPath, path, StringComparison.OrdinalIgnoreCase));
        }

        public void Forget(string path)
        {
            _paths.Remove(path);
            int index = _closed.FindIndex(e => string.Equals(e.HistoryPath, path, StringComparison.OrdinalIgnoreCase));
            if (index >= 0) DropClosed(index);
        }

        public void Scan(HashSet<string> open, Func<bool> current, bool maintenance)
        {
            var now = DateTime.UtcNow;
            if (!maintenance && !PageExhausted && now - _lastScan < TimeSpan.FromSeconds(20)) return;
            _paths.Clear();
            _overflow = false;
            ScanCount++;
            int retention = Days;
            DateTime cutoff = now.AddDays(-retention);
            if (Directory.Exists(DirectoryPath))
            {
                foreach (string path in Directory.EnumerateFiles(DirectoryPath, PinHistoryCleanup.Prefix + "*.png"))
                {
                    if (!current()) return;
                    if (open.Contains(path)) continue;
                    if (maintenance && retention > 0 && Days == retention &&
                        PinHistoryCleanup.TryRemove(DirectoryPath, path, cutoff)) continue;
                    Add(path);
                }
            }
            for (int i = _closed.Count - 1; i >= 0; i--)
                if (!File.Exists(_closed[i].HistoryPath)) DropClosed(i);
            if (maintenance)
            {
                _lastMaintenance = now;
                _lastMaintenanceDays = retention;
            }
            _lastScan = now;
        }

        public IEnumerable<PinHistoryEntry> Candidates(HashSet<string> open, Func<bool> current)
        {
            Scan(open, current, NeedsCleanup);
            // Copy only the bounded page. A missing image is evicted even if
            // its frozen pixels and opacity are still cached.
            var files = new List<string>(_paths);
            for (int i = files.Count - 1; i >= 0 && current(); i--)
            {
                string path = files[i];
                var info = new FileInfo(path);
                if (open.Contains(path) || !info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    Forget(path);
                    continue;
                }
                var cached = _closed.Find(e => string.Equals(e.HistoryPath, path, StringComparison.OrdinalIgnoreCase));
                if (cached != null && !cached.Matches(info)) { Forget(path); Add(path); cached = null; }
                yield return cached ?? new PinHistoryEntry(path);
            }
        }
    }
}
