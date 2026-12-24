using System;
using System.Collections.Generic;

namespace DshScreenKit
{
    // Fields, defaults and per-field dispatch come from Generated/Settings.g.cs.
    // Validate partial updates here even when the host already normalized them.
    internal sealed partial class HelperConfig
    {
        // All settings are scalars or immutable strings.
        public HelperConfig Clone() { return (HelperConfig)MemberwiseClone(); }

        private static string Text(Dictionary<string, object> cfg, string key)
        {
            object value;
            return cfg.TryGetValue(key, out value) ? value as string : null;
        }

        private static void ReadFlag(Dictionary<string, object> cfg, string key, ref bool field)
        {
            bool? value = Json.Bool(cfg, key);
            if (value.HasValue) field = value.Value;
        }

        private static void ReadNumber(Dictionary<string, object> cfg, string key, ref int field, int min, int max)
        {
            object value;
            if (cfg.TryGetValue(key, out value) && value is int && (int)value >= min && (int)value <= max)
                field = (int)value;
        }

        private static void ReadText(Dictionary<string, object> cfg, string key, ref string field, int limit, bool nonempty)
        {
            string value = Text(cfg, key);
            if (value == null) return;
            value = value.Trim();
            if (value.Length <= limit && (!nonempty || value.Length > 0)) field = value;
        }

        private static void ReadChoice(Dictionary<string, object> cfg, string key, ref string field, params string[] choices)
        {
            string value = Text(cfg, key);
            if (value == null) return;
            value = value.Trim().ToLowerInvariant();
            if (Array.IndexOf(choices, value) >= 0) field = value;
        }

        private static void ReadUiLanguage(Dictionary<string, object> cfg, string key, ref string field)
        {
            string value = Text(cfg, key);
            if (value != null) field = value;
        }

        private static void ReadTargetLanguage(Dictionary<string, object> cfg, string key, ref string field)
        {
            string value = Text(cfg, key);
            if (!string.IsNullOrWhiteSpace(value)) field = UiText.TargetCode(value.Trim()) ?? SettingDefaults.DefaultTargetLanguage;
            else if (cfg.ContainsKey(key) && cfg[key] == null) field = SettingDefaults.DefaultTargetLanguage;
        }

        public string Describe()
        {
            return "enabled=" + Enabled + " autoCapture=" + AutoCapture + " toolbarTimeoutSeconds=" + ToolbarTimeoutSeconds + " hotkey='" + Hotkey + "' appearance=" + Appearance
                + " uiLanguage=" + UiLanguage + " showSource=" + ShowSource + " skipDSH=" + SkipDSH + " targetLanguage=" + TargetLanguage
                + " screenshotEnabled=" + ScreenshotEnabled + " screenshotHotkey='" + ScreenshotHotkey + "' screenshotAutoCopy=" + ScreenshotAutoCopy + " screenshotStrokeWidth=" + ScreenshotStrokeWidth + " screenshotTextFontSize=" + ScreenshotTextFontSize + " screenshotTextFontFamily='" + ScreenshotTextFontFamily + "'"
                + " pinSaveDir='" + PinSaveDir + "'"
                + " recordingHotkey='" + RecordingHotkey + "'"
                + " pinHotkey='" + PinHotkey + "' pinClickThroughHotkey='" + PinClickThroughHotkey + "'"
                + " pinHistoryRetention='" + PinHistoryRetention + "'";
        }
    }

}
