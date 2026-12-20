// Embedded UI strings. This class is used on the UI thread. Never translate user text.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;

namespace DshGlobalSelection
{
    internal static class UiText
    {
        private static readonly Dictionary<string, object> English = Read("en-US");
        private static Dictionary<string, object> _strings = English;
        public static string Language { get; private set; }
        public static CultureInfo Culture { get; private set; }
        public static FlowDirection Direction
        {
            get { return Language == "ar" || Language == "fa" || Language == "ur"
                ? FlowDirection.RightToLeft : FlowDirection.LeftToRight; }
        }

        static UiText() { SetLanguage("auto"); }

        private static Dictionary<string, object> Read(string code)
        {
            return ReadResource("i18n." + code + ".json");
        }

        private static Dictionary<string, object> ReadResource(string name)
        {
            using (Stream stream = typeof(UiText).Assembly.GetManifestResourceStream(name))
            {
                if (stream == null) return null;
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    return Json.ParseObject(reader.ReadToEnd());
            }
        }

        public static void SetLanguage(string code)
        {
            // The Host resolves auto once. Standalone previews and older hosts
            // use the Windows UI culture until a resolved locale is received.
            if (string.IsNullOrEmpty(code) || code == "auto")
            {
                var sys = CultureInfo.CurrentUICulture;
                code = sys.Name;
                if (Read(code) == null) code = sys.TwoLetterISOLanguageName;
            }
            if (Language == code) return;
            var strings = code == "en-US" ? English : Read(code);
            if (strings == null) { code = "en-US"; strings = English; }
            _strings = strings;
            Language = code;
            try { Culture = CultureInfo.GetCultureInfo(code); }
            catch (CultureNotFoundException) { Culture = CultureInfo.InvariantCulture; }
        }

        public static string T(string key)
        {
            return Json.Str(_strings, key) ?? Json.Str(English, key) ?? key;
        }

        public static string Status(string state)
        {
            return T("appTitle") + " · " + T(state);
        }

        public static string Shortcut(string key, string keys)
        {
            return T(key) + "  (" + keys + ")";
        }

        private static readonly Dictionary<string, object> Catalog = ReadResource("target-languages.json");
        private static readonly Dictionary<string, object> NativeNames = Json.Obj(Catalog, "names");
        private static readonly Dictionary<string, object> Aliases = Json.Obj(Catalog, "aliases");

        public static IEnumerable<string> Languages { get { return NativeNames.Keys; } }
        public static string NativeName(string code) { return Json.Str(NativeNames, code); }
        public static string SearchAliases(string code) { return Json.Str(Json.Obj(Catalog, "search"), code) ?? ""; }
        public static string EnglishName(string code) { return Json.Str(English, "target." + code); }

        public static string TargetCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            if (code == "auto" || NativeNames.ContainsKey(code)) return code;
            return Json.Str(Aliases, code);
        }

        // Older entries have only a choice (possibly auto) and a Chinese display label.
        private static readonly Dictionary<string, string> OldLabels = new Dictionary<string, string> {
            { "中文", "zh" }, { "简体中文", "zh" }, { "英文", "en" }, { "English", "en" },
            { "日文", "ja" }, { "韩文", "ko" }, { "法文", "fr" }, { "德文", "de" },
            { "西班牙文", "es" }, { "俄文", "ru" }, { "葡萄牙文", "pt" }
        };

        public static string ResolvedCode(string code, string label)
        {
            string known = TargetCode(code);
            if (known != null && known != "auto") return known;
            if (string.IsNullOrEmpty(label)) return null;
            string legacy;
            if (OldLabels.TryGetValue(label, out legacy)) return TargetCode(legacy);
            foreach (var pair in NativeNames) if (label == (string)pair.Value) return pair.Key;
            return TargetCode(label);
        }

        public static string Target(string code, string label)
        {
            string resolved = ResolvedCode(code, label);
            if (resolved != null && resolved != "auto") return T("target." + resolved);
            if (string.IsNullOrEmpty(label) || label == "自动判断" || label == "auto") return T("targetAuto");
            return label;
        }
    }
}
