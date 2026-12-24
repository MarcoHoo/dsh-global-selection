using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace DshScreenKit
{
    internal static partial class HistoryStore
    {
        public const int MaxEntries = 100;
        public const int TitleChars = 40;
        private static readonly object Sync = new object();
        private static List<HistoryEntry> _entries;
        private static bool _loaded;
        private static bool _persist = true;
        private static bool _loadFailed;
        private static string _path;

        public static string StoragePath { get { return ResolvePath(); } }

        private static string ResolvePath()
        {
            if (_path != null) return _path;
            _path = Path.Combine(Log.DataDirectory, "history.json");
            return _path;
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            _entries = new List<HistoryEntry>();
            try
            {
                string path = ResolvePath();
                string text;
                try { text = File.ReadAllText(path, Encoding.UTF8); }
                catch (FileNotFoundException) { return; }
                catch (DirectoryNotFoundException) { return; }
                if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException();
                Dictionary<string, object> root = Json.ParseObject(text);
                if (root == null || (root.ContainsKey("version") && Json.Int(root, "version") != 1))
                    throw new InvalidDataException();
                object raw;
                if (!root.TryGetValue("entries", out raw)) throw new InvalidDataException();
                object[] arr = raw as object[];
                if (arr == null) throw new InvalidDataException();
                for (int i = 0; i < arr.Length && _entries.Count < MaxEntries; i++)
                {
                    Dictionary<string, object> d = arr[i] as Dictionary<string, object>;
                    if (d == null) continue;
                    string source = Json.Str(d, "source") ?? "";
                    string translation = Json.Str(d, "translation") ?? "";
                    if (source.Length == 0 || translation.Length == 0) continue;
                    HistoryEntry e = new HistoryEntry();
                    e.Id = Json.Str(d, "id") ?? Guid.NewGuid().ToString("N");
                    if (e.Id.Length == 0) e.Id = Guid.NewGuid().ToString("N");
                    e.Source = source;
                    e.Translation = translation;
                    e.Title = Json.Str(d, "title") ?? "";
                    if (e.Title.Length == 0) e.Title = MakeTitle(source);
                    e.TargetChoice = UiText.TargetCode(Json.Str(d, "targetChoice")) ?? "auto";
                    e.TargetCode = Json.Str(d, "targetCode") ?? "";
                    e.TargetLabel = Json.Str(d, "targetLabel") ?? "";
                    e.Route = Json.Str(d, "route") ?? "";
                    object u;
                    d.TryGetValue("updatedAt", out u);
                    e.UpdatedAt = ToLong(u);
                    _entries.Add(e);
                }
            }
            catch (Exception ex)
            {
                // Do not replace a damaged, locked or future-format file with an
                // empty one. New entries stay in this process until the next start.
                _loadFailed = true;
                Log.Warn("history is read-only for this session: " + ex.GetType().Name);
                _entries = new List<HistoryEntry>();
            }
        }

        private static long ToLong(object v)
        {
            if (v == null) return 0;
            try
            {
                if (v is long) return (long)v;
                if (v is int) return (int)v;
                if (v is decimal) return (long)(decimal)v;
                if (v is double) return (long)(double)v;
                long n;
                if (v is string && long.TryParse((string)v, out n)) return n;
            }
            catch { }
            return 0;
        }

        public static List<HistoryEntry> All()
        {
            lock (Sync)
            {
                EnsureLoaded();
                List<HistoryEntry> copy = new List<HistoryEntry>();
                for (int i = 0; i < _entries.Count; i++) copy.Add(_entries[i].Clone());
                return copy;
            }
        }

        public static HistoryEntry Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (Sync)
            {
                EnsureLoaded();
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (_entries[i].Id == id) return _entries[i].Clone();
                }
                return null;
            }
        }

        /// <summary>
        /// Insert or update an entry. An existing id is updated in place; otherwise
        /// an entry with exactly the same source text is reused (so target changes
        /// and repeated selections of the same passage don't duplicate titles).
        /// New/updated entries move to the top; the list is capped at MaxEntries.
        /// </summary>
        public static HistoryEntry Record(string id, string source, string translation, string targetChoice, string targetLabel, string route, string targetCode = null)
        {
            source = source ?? "";
            translation = translation ?? "";
            if (source.Length == 0 || translation.Length == 0) return null;
            lock (Sync)
            {
                EnsureLoaded();
                HistoryEntry e = null;
                if (!string.IsNullOrEmpty(id))
                {
                    for (int i = 0; i < _entries.Count; i++)
                    {
                        if (_entries[i].Id == id) { e = _entries[i]; _entries.RemoveAt(i); break; }
                    }
                }
                if (e == null)
                {
                    for (int i = 0; i < _entries.Count; i++)
                    {
                        if (string.Equals(_entries[i].Source, source, StringComparison.Ordinal))
                        {
                            e = _entries[i];
                            _entries.RemoveAt(i);
                            break;
                        }
                    }
                }
                if (e == null) e = new HistoryEntry { Id = Guid.NewGuid().ToString("N") };
                e.Source = source;
                e.Translation = translation;
                e.Title = MakeTitle(source);
                e.TargetChoice = UiText.TargetCode(targetChoice) ?? "auto";
                e.TargetCode = UiText.ResolvedCode(targetCode ?? targetChoice, targetLabel) ?? "";
                e.TargetLabel = targetLabel ?? "";
                e.Route = route ?? "";
                e.UpdatedAt = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                _entries.Insert(0, e);
                while (_entries.Count > MaxEntries) _entries.RemoveAt(_entries.Count - 1);
                SaveLocked();
                return e.Clone();
            }
        }

        public static void Clear()
        {
            lock (Sync)
            {
                EnsureLoaded();
                _entries.Clear();
                SaveLocked();
            }
        }

        /// <summary>Delete one history entry. Returns true when an entry was removed.</summary>
        public static bool Delete(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (Sync)
            {
                EnsureLoaded();
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (_entries[i].Id == id)
                    {
                        _entries.RemoveAt(i);
                        SaveLocked();
                        return true;
                    }
                }
                return false;
            }
        }

        private static readonly HistoryWriter Writer =
            new HistoryWriter(entries => HistoryWriter.WriteFile(ResolvePath(), entries));

        private static void SaveLocked()
        {
            if (_persist && !_loadFailed) Writer.Submit(_entries);
        }

        internal static bool Flush(int timeoutMs) { return Writer.Flush(timeoutMs) && !_loadFailed; }

        public static string MakeTitle(string source)
        {
            string s = (source ?? "").Trim();
            if (s.Length == 0) return "";
            try { s = Regex.Replace(s, @"\s+", " "); } catch { }
            if (s.Length <= TitleChars) return s;
            string cut = s.Substring(0, char.IsHighSurrogate(s[TitleChars - 1]) ? TitleChars - 1 : TitleChars);
            int sp = cut.LastIndexOf(' ');
            if (sp >= 8) cut = cut.Substring(0, sp);
            cut = cut.TrimEnd(' ', ',', '.', '，', '。', '、', '；', ';', ':', '：', '!', '！', '?', '？');
            return cut + "…";
        }

        public static string FormatWhen(long ms)
        {
            if (ms <= 0) return "";
            try
            {
                DateTime t = DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;
                DateTime now = DateTime.Now;
                if (t.Date == now.Date) return t.ToString("HH:mm");
                return t.ToString(t.Year == now.Year ? "g" : "d", UiText.Culture);
            }
            catch { return ""; }
        }
    }
}
