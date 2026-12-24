using System;
using System.Collections.Generic;

namespace DshScreenKit
{
    internal static partial class HistoryStore
    {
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
    }
}
