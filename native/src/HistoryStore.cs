// HistoryStore.cs - local, bounded translation history shown in the card sidebar.
// The file sits beside helper.log in %LOCALAPPDATA%\dsh-global-selection (or the
// --log directory used by developer runs). It stores only selected text,
// translations and small metadata; it is never sent anywhere by this store.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace DshGlobalSelection
{
    internal sealed class HistoryEntry
    {
        public string Id = "";
        public string Title = "";
        public string Source = "";
        public string Translation = "";
        public string TargetChoice = "auto";
        public string TargetCode = "";
        public string TargetLabel = "";
        public string Route = "";
        public string ResolvedTarget { get { return string.IsNullOrEmpty(TargetCode) ? TargetChoice : TargetCode; } }
        public long UpdatedAt;

        public HistoryEntry Clone()
        {
            HistoryEntry e = new HistoryEntry();
            e.Id = Id; e.Title = Title; e.Source = Source; e.Translation = Translation;
            e.TargetChoice = TargetChoice; e.TargetCode = TargetCode; e.TargetLabel = TargetLabel; e.Route = Route;
            e.UpdatedAt = UpdatedAt;
            return e;
        }
    }

    internal static class HistoryStore
    {
        public const int MaxEntries = 100;
        public const int TitleChars = 40;
        private static readonly object Sync = new object();
        private static List<HistoryEntry> _entries;
        private static bool _loaded;
        private static bool _persist = true;
        private static string _path;

        public static string StoragePath { get { return ResolvePath(); } }

        private static string ResolvePath()
        {
            if (_path != null) return _path;
            string dir = null;
            try
            {
                string logPath = Log.PathName;
                if (!string.IsNullOrEmpty(logPath)) dir = Path.GetDirectoryName(logPath);
            }
            catch { }
            if (string.IsNullOrEmpty(dir))
            {
                string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(baseDir)) baseDir = Path.GetTempPath();
                dir = Path.Combine(baseDir, "dsh-global-selection");
            }
            _path = Path.Combine(dir, "history.json");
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
                if (!File.Exists(path)) return;
                string text = File.ReadAllText(path, Encoding.UTF8);
                if (text == null || text.Trim().Length == 0) return;
                Dictionary<string, object> root = Json.ParseObject(text);
                if (root == null) return;
                object raw;
                if (!root.TryGetValue("entries", out raw)) return;
                object[] arr = raw as object[];
                if (arr == null) return;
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
                Log.Warn("history load failed: " + ex.GetType().Name);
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

        /// <summary>Used by the offscreen preview renderer: sample data, never persisted.</summary>
        public static void UsePreviewHistory()
        {
            lock (Sync)
            {
                _loaded = true;
                _persist = false;
                _entries = new List<HistoryEntry>();
                long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                _entries.Add(MakePreviewEntry("preview-1", "The morning light slips through the curtains and lands softly on the desk, as if the whole room is slowly waking up.",
                    "清晨的光线穿过窗帘，轻轻落在书桌上，仿佛整个房间都在慢慢苏醒。", "auto", "简体中文", "deepseek-flash", now - 4 * 60 * 1000));
                _entries.Add(MakePreviewEntry("preview-2", "好的译文既要忠实于原文的意思，也要符合目标语言的节奏与语感。",
                    "A good translation stays faithful to the meaning of the source while matching the rhythm and feel of the target language.", "en", "English", "deepseek-flash", now - 52 * 60 * 1000));
                _entries.Add(MakePreviewEntry("preview-3", "Wherever you go, there you are.",
                    "无论你去哪里，你都在那里。", "auto", "简体中文", "deepseek-flash", now - 26 * 60 * 60 * 1000));
            }
        }

        private static HistoryEntry MakePreviewEntry(string id, string source, string translation, string targetChoice, string targetLabel, string route, long updatedAt)
        {
            HistoryEntry e = new HistoryEntry();
            e.Id = id; e.Source = source; e.Translation = translation; e.Title = MakeTitle(source);
            e.TargetChoice = targetChoice; e.TargetLabel = targetLabel; e.Route = route; e.UpdatedAt = updatedAt;
            return e;
        }

        private static void SaveLocked()
        {
            if (!_persist) return;
            try
            {
                List<object> items = new List<object>();
                for (int i = 0; i < _entries.Count; i++)
                {
                    HistoryEntry e = _entries[i];
                    Dictionary<string, object> d = new Dictionary<string, object>();
                    d["id"] = e.Id; d["title"] = e.Title; d["source"] = e.Source; d["translation"] = e.Translation;
                    d["targetChoice"] = e.TargetChoice; d["targetCode"] = e.TargetCode; d["targetLabel"] = e.TargetLabel; d["route"] = e.Route; d["updatedAt"] = e.UpdatedAt;
                    items.Add(d);
                }
                Dictionary<string, object> root = new Dictionary<string, object>();
                root["version"] = 1;
                root["entries"] = items.ToArray();
                string json = Json.Serialize(root);
                if (json == null) return;
                string path = ResolvePath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    try { File.Replace(tmp, path, null); }
                    catch
                    {
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else
                {
                    File.Move(tmp, path);
                }
            }
            catch (Exception ex)
            {
                Log.Warn("history save failed: " + ex.GetType().Name);
            }
        }

        public static string MakeTitle(string source)
        {
            string s = (source ?? "").Trim();
            if (s.Length == 0) return "";
            try { s = Regex.Replace(s, @"\s+", " "); } catch { }
            if (s.Length <= TitleChars) return s;
            string cut = s.Substring(0, TitleChars);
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
