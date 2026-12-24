using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace DshScreenKit
{
    internal sealed class PinHistoryStore
    {
        private readonly ImageFileQueue _files;
        private readonly HashSet<string> _open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private volatile PinHistoryCache _cache;

        internal PinHistoryStore(ImageFileQueue files) { _files = files; }
        internal PinHistoryCache Current { get { return _cache; } }

        public void Configure(string directory, int days)
        {
            var previous = _cache;
            if (previous == null || !string.Equals(directory, previous.DirectoryPath, StringComparison.OrdinalIgnoreCase))
                _cache = new PinHistoryCache(directory, days);
            else
                previous.Days = days;
        }

        public Task<bool> Maintain()
        {
            var cache = _cache;
            return _files.Run(delegate
            {
                if (cache != _cache || !cache.NeedsCleanup) return false;
                Directory.CreateDirectory(cache.DirectoryPath);
                cache.Scan(_open, () => cache == _cache, true);
                return true;
            });
        }

        public Task<string> Save(BitmapSource source, PinHistoryTicket ticket, byte[] encoded = null)
        {
            var image = PinImageService.Freeze(source);
            var cache = _cache;
            string stem = PinHistoryCleanup.Prefix + DateTime.Now.ToString(PinHistoryCleanup.DateFormat, CultureInfo.InvariantCulture);
            return _files.Run(delegate
            {
                // Complete queued writes in the folder chosen at capture time.
                string path = PinImageService.SaveHistory(image, cache.DirectoryPath, stem, encoded);
                if (ticket != null)
                {
                    ticket.Path = path;
                    _open.Add(path);
                }
                else cache.Add(path);
                return path;
            }, PinImageService.Size(image) + (encoded == null ? 0 : encoded.Length));
        }

        public Task<bool> Close(PinHistoryTicket ticket, BitmapSource source, double opacity, string origin)
        {
            var image = PinImageService.Freeze(source);
            var cache = _cache;
            // A saturated queue may drop the optional pixel cache. Keep the
            // file and window state available for the next hotkey either way.
            return _files.Run(CloseJob(cache, ticket, image, opacity, origin), PinImageService.Size(image),
                CloseJob(cache, ticket, null, opacity, origin));
        }

        private Func<bool> CloseJob(PinHistoryCache cache, PinHistoryTicket ticket, BitmapSource image,
            double opacity, string origin)
        {
            return delegate
            {
                if (string.IsNullOrEmpty(ticket.Path)) return false;
                _open.Remove(ticket.Path);
                if (cache == _cache) cache.Close(ticket.Path, image, opacity, origin);
                return true;
            };
        }

        public Task<bool> Reserve(string path)
        {
            return _files.Run(delegate
            {
                if (string.IsNullOrEmpty(path)) return false;
                _cache.Forget(path);
                return _open.Add(path);
            });
        }

        public Task<bool> Release(string path)
        {
            return _files.UpdateState(delegate
            {
                _cache.Add(path);
                return _open.Remove(path);
            });
        }

        internal Task<List<PinHistoryEntry>> Candidates()
        {
            var cache = _cache;
            return _files.Run(() => new List<PinHistoryEntry>(cache.Candidates(_open, () => cache == _cache)));
        }

        public Task<PinHistoryEntry> Take()
        {
            var cache = _cache;
            return _files.Run<PinHistoryEntry>(delegate
            {
                // Refill if every remaining file in a page was removed externally.
                // A corrupt page must never send the worker into a rescan loop.
                for (int page = 0; page < 2 && cache == _cache; page++)
                {
                    foreach (var entry in cache.Candidates(_open, () => cache == _cache))
                    {
                        string path = entry.HistoryPath;
                        try
                        {
                            var image = entry.Image ?? PinImageService.Load(path);
                            if (!File.Exists(path)) { cache.Forget(path); continue; }
                            if (cache != _cache) return null;
                            // Reserve on the worker before the UI dispatcher opens
                            // the pin. Two rapid hotkeys cannot take the same PNG.
                            cache.Forget(path);
                            _open.Add(path);
                            entry.Image = image;
                            return entry;
                        }
                        catch (Exception ex)
                        {
                            cache.Forget(path);
                            Log.Warn("pin decode skipped: " + ex.GetType().Name);
                        }
                    }
                    if (!cache.PageExhausted) break;
                }
                return null;
            });
        }

        public Task<bool> Reset()
        {
            var previous = _cache;
            if (previous != null) _cache = new PinHistoryCache(previous.DirectoryPath, previous.Days);
            return _files.UpdateState(delegate { _open.Clear(); return true; });
        }
    }
}
