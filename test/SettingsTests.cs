// Part of -TestHotkeys. No window, global keys or user files are needed here.
using System;
using System.Collections.Generic;
using System.Linq;

namespace DshScreenKit
{
    internal static class SettingsTests
    {
        private static void Check(bool result, string name)
        {
            if (!result) throw new InvalidOperationException("setting failed: " + name);
        }

        private static void Apply(HelperConfig target, string json)
        {
            var update = Json.ParseObject(json);
            Check(update != null, "parse test payload");
            HelperConfig.ApplyFrom(target, update);
        }

        internal static void Verify()
        {
            var cfg = new HelperConfig();
            Check(cfg.Hotkey == "Alt+A" && cfg.ScreenshotHotkey == "Alt+Q" && cfg.PinHotkey == "Alt+W"
                && cfg.PinClickThroughHotkey == "" && cfg.RecordingHotkey == "Alt+R", "default shortcuts");
            Check(cfg.ToolbarTimeoutSeconds == 10 && cfg.ScreenshotStrokeWidth == 6
                && cfg.ScreenshotTextFontSize == 30, "default numbers");
            Check(cfg.PinHistoryRetention == "7d" && cfg.DefaultRecordingQuality == RecordingQuality.High,
                "retention and quality");
            Check(SettingDefaults.PinHistoryDays("1d") == 1 && SettingDefaults.PinHistoryDays("3d") == 3
                && SettingDefaults.PinHistoryDays("7d") == 7 && SettingDefaults.PinHistoryDays("1m") == 30
                && SettingDefaults.PinHistoryDays("forever") == 0 && SettingDefaults.PinHistoryDays(null) == 7,
                "retention days and fallback");
            Check(PolicyDefaults.Mode == "compatible" && PolicyDefaults.Protect, "local policy defaults");

            Apply(cfg, @"{""toolbarTimeoutSeconds"":0,""screenshotStrokeWidth"":1,""screenshotTextFontSize"":6}");
            Check(cfg.ToolbarTimeoutSeconds == 0 && cfg.ScreenshotStrokeWidth == 1
                && cfg.ScreenshotTextFontSize == 6, "inclusive minima");
            Apply(cfg, @"{""toolbarTimeoutSeconds"":3600,""screenshotStrokeWidth"":24,""screenshotTextFontSize"":300}");
            Check(cfg.ToolbarTimeoutSeconds == 3600 && cfg.ScreenshotStrokeWidth == 24
                && cfg.ScreenshotTextFontSize == 300, "inclusive maxima");
            foreach (string n in new[] { "-1", "3601", "1.5", "null", "true", @"""10""", "4294967302" })
            {
                Apply(cfg, "{\"toolbarTimeoutSeconds\":" + n + ",\"screenshotStrokeWidth\":" + n
                    + ",\"screenshotTextFontSize\":" + n + "}");
                Check(cfg.ToolbarTimeoutSeconds == 3600 && cfg.ScreenshotStrokeWidth == 24
                    && cfg.ScreenshotTextFontSize == 300, "ignore malformed numeric update " + n);
            }

            Apply(cfg, @"{""enabled"":false,""hotkey"":""  "",""pinHotkey"":""  F14  "",""targetLanguage"":""ko"",
                ""uiLanguage"":""zh-TW"",""pinHistoryRetention"":""1m"",""recordingQuality"":""original"",
                ""appearance"":""system"",""screenshotTextFontFamily"":""  Calibri  ""}");
            Check(cfg.Hotkey == "" && cfg.PinHotkey == "F14" && !cfg.HotkeyEnabled("hotkey"), "partial changes");
            Check(cfg.TargetLanguage == "ko-KR" && cfg.UiLanguage == "zh-TW", "legacy target and UI language");
            Check(cfg.HotkeyEnabled("screenshotHotkey") && !cfg.HotkeyEnabled("unknown"), "shortcut gates");
            var copy = cfg.Clone();
            Apply(copy, @"{""enabled"":true,""screenshotEnabled"":false,""hotkey"":""F24"",""targetLanguage"":null}");
            Check(copy.HotkeyEnabled("hotkey") && copy.TargetLanguage == "auto", "reset target");
            foreach (string key in new[] { "screenshotHotkey", "pinHotkey", "pinClickThroughHotkey", "recordingHotkey" })
                Check(!copy.HotkeyEnabled(key) && cfg.HotkeyEnabled(key), "independent gate " + key);
            Check(cfg.Hotkey == "" && cfg.TargetLanguage == "ko-KR" && copy.PinHotkey == "F14", "clone isolation");

            string longPath = @"D:\" + new string('a', 505);
            HelperConfig.ApplyFrom(cfg, new Dictionary<string, object> {
                { "hotkey", new string('x', 81) }, { "pinHotkey", 123 }, { "screenshotTextFontFamily", "  " },
                { "pinSaveDir", longPath }, { "recordingSaveDir", longPath }, { "recordingQuality", "bad" },
                { "appearance", "bad" }, { "pinHistoryRetention", "bad" }, { "model", "unknown" }
            });
            Check(cfg.Hotkey == "" && cfg.PinHotkey == "F14" && cfg.ScreenshotTextFontFamily == "Calibri",
                "text limits");
            Check(cfg.PinSaveDir == "" && cfg.RecordingSaveDir == longPath, "directory compatibility");
            Check(cfg.PinHistoryRetention == "1m" && cfg.Appearance == "system"
                && cfg.DefaultRecordingQuality == RecordingQuality.Original, "ignore malformed choices");
            Check(UiText.Languages.Count() == 66, "embedded catalog");
            foreach (string locale in UiText.Languages)
            {
                HelperConfig.ApplyFrom(cfg, new Dictionary<string, object> { { "uiLanguage", locale }, { "targetLanguage", locale } });
                UiText.SetLanguage(cfg.UiLanguage);
                Check(cfg.TargetLanguage == locale && UiText.Language == locale, "embedded dictionary " + locale);
            }
            UiText.SetLanguage("auto");

            uint mods, vk;
            string error;
            Check(HotkeyManager.TryParse("control+Option+shift+cmd+pgdn", out mods, out vk, out error)
                && mods == (Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT | Native.MOD_WIN)
                && vk == 0x22, "keyboard aliases");
            Check(HotkeyManager.TryParse("Alt+=", out mods, out vk, out error)
                && mods == Native.MOD_ALT && vk == 0xBB, "punctuation");
            for (int n = 1; n <= 24; n++)
                Check(HotkeyManager.TryParse("F" + n, out mods, out vk, out error)
                    && vk == 0x70 + n - 1 && mods == 0, "function key " + n);
            foreach (string bad in new[] { "A", "F0", "F01", "F25", "Ctrl++F2", "Alt+Shift", "Win+A+B" })
                Check(!HotkeyManager.TryParse(bad, out mods, out vk, out error), "reject " + bad);
            Console.WriteLine("PASS shared settings, 66 native dictionaries and shortcut parsing");
        }
    }
}
