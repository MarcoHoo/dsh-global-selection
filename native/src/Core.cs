// Core.cs - logging, JSON helpers, configuration and theme palettes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;
using Microsoft.Win32;

namespace DshScreenKit
{
    internal static class PluginIdentity
    {
        public const string Id = "dsh-screenkit";
    }

    // ---------------------------------------------------------------------
    // Logging: bounded file log. Never pass selected/translated text here.
    // ---------------------------------------------------------------------
    internal static class Log
    {
        private static readonly object Sync = new object();
        private static string _path;
        private static bool _ready;
        private const long MaxBytes = 256 * 1024;

        public static string PathName { get { return _path; } }

        // The helper log, screenshot history and recordings share one data root.
        public static string DataDirectory
        {
            get
            {
                if (_ready && !string.IsNullOrEmpty(_path))
                {
                    string parent = Path.GetDirectoryName(_path);
                    if (!string.IsNullOrEmpty(parent)) return parent;
                }
                string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(root)) root = Path.GetTempPath();
                return Path.Combine(root, PluginIdentity.Id);
            }
        }

        public static void Init(string explicitPath)
        {
            lock (Sync)
            {
                try
                {
                    if (!string.IsNullOrEmpty(explicitPath))
                    {
                        _path = explicitPath;
                    }
                    else
                    {
                        _path = Path.Combine(DataDirectory, "helper.log");
                    }
                    string parent = System.IO.Path.GetDirectoryName(_path);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    _ready = true;
                }
                catch { _ready = false; }
            }
            Info("helper process starting (pid=" + Process.GetCurrentProcess().Id + ")");
        }

        public static void Info(string message) { Write("INFO", message); }
        public static void Warn(string message) { Write("WARN", message); }
        public static void Error(string message) { Write("ERROR", message); }

        public static void Exception(string context, Exception ex)
        {
            if (ex == null) { Write("ERROR", context); return; }
            string msg = ex.GetType().Name + ": " + Trim(ex.Message, 240);
            string where = "";
            try
            {
                if (ex.StackTrace != null)
                {
                    string[] lines = ex.StackTrace.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length > 0) where = " @ " + Trim(lines[0].Trim(), 180);
                }
            }
            catch { }
            if (ex.InnerException != null) msg += " <- " + ex.InnerException.GetType().Name;
            Write("ERROR", context + " :: " + msg + where);
        }

        private static string Trim(string s, int max)
        {
            if (s == null) return "";
            s = s.Replace('\r', ' ').Replace('\n', ' ');
            return s.Length <= max ? s : s.Substring(0, max) + "...";
        }

        private static void Write(string level, string message)
        {
            lock (Sync)
            {
                if (!_ready || string.IsNullOrEmpty(_path)) return;
                try
                {
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)
                        + " [" + level + "] " + (message ?? "") + "\r\n";
                    FileInfo fi = new FileInfo(_path);
                    if (fi.Exists && fi.Length + line.Length > MaxBytes)
                    {
                        string old = _path + ".1";
                        try { if (File.Exists(old)) File.Delete(old); File.Move(_path, old); } catch { }
                    }
                    byte[] bytes = new UTF8Encoding(false).GetBytes(line);
                    using (FileStream fs = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                    {
                        fs.Write(bytes, 0, bytes.Length);
                    }
                }
                catch { }
            }
        }
    }

    // ---------------------------------------------------------------------
    // JSON (JavaScriptSerializer from System.Web.Extensions).
    // ---------------------------------------------------------------------
    internal static class Json
    {
        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = 64 * 1024 * 1024;
            s.RecursionLimit = 64;
            return s;
        }

        public static Dictionary<string, object> ParseObject(string line)
        {
            try
            {
                object o = CreateSerializer().DeserializeObject(line);
                return o as Dictionary<string, object>;
            }
            catch { return null; }
        }

        public static string Serialize(object o)
        {
            try { return CreateSerializer().Serialize(o); }
            catch { return null; }
        }

        public static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return null;
            string s = v as string;
            if (s != null) return s;
            if (v is bool) return ((bool)v) ? "true" : "false";
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static bool? Bool(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return null;
            if (v is bool) return (bool)v;
            string s = v as string;
            if (s != null)
            {
                bool b;
                if (bool.TryParse(s.Trim(), out b)) return b;
            }
            return null;
        }

        public static int? Int(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return null;
            try
            {
                if (v is int) return (int)v;
                if (v is long) return (int)(long)v;
                if (v is decimal) return (int)(decimal)v;
                if (v is double) return (int)(double)v;
                int n;
                if (v is string && int.TryParse((string)v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return n;
            }
            catch { }
            return null;
        }

        public static Dictionary<string, object> Obj(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v)) return null;
            return v as Dictionary<string, object>;
        }
    }

    // ---------------------------------------------------------------------
    // Configuration sent by the DSH host.
    // ---------------------------------------------------------------------
    internal sealed class HelperConfig
    {
        public bool Enabled = true;
        public bool AutoCapture = true;
        public int ToolbarTimeoutSeconds = 10;
        public const string DefaultHotkey = "Alt+A";
        public string Hotkey = DefaultHotkey;
        public string Appearance = "dark";
        public bool ShowSource = true;
        public bool SkipDSH = true;
        public string UiLanguage = "auto";
        public string TargetLanguage = "auto";
        public bool ScreenshotEnabled = true;
        public string ScreenshotHotkey = "Alt+Q";
        public bool ScreenshotAutoCopy = true;
        public int ScreenshotStrokeWidth = 6;
        public int ScreenshotTextFontSize = 30;
        public string ScreenshotTextFontFamily = "Microsoft YaHei UI";
        public string PinSaveDir = "";
        public string RecordingHotkey = "Alt+R";
        public string RecordingSaveDir = "";
        public RecordingQuality DefaultRecordingQuality = RecordingQuality.High;
        public string PinHotkey = "Alt+W";
        public string PinClickThroughHotkey = "";
        public string PinHistoryRetention = "7d";

        public HelperConfig Clone()
        {
            HelperConfig c = new HelperConfig();
            c.Enabled = Enabled;
            c.AutoCapture = AutoCapture;
            c.ToolbarTimeoutSeconds = ToolbarTimeoutSeconds;
            c.Hotkey = Hotkey;
            c.Appearance = Appearance;
            c.ShowSource = ShowSource;
            c.SkipDSH = SkipDSH;
            c.UiLanguage = UiLanguage;
            c.TargetLanguage = TargetLanguage;
            c.ScreenshotEnabled = ScreenshotEnabled;
            c.ScreenshotHotkey = ScreenshotHotkey;
            c.ScreenshotAutoCopy = ScreenshotAutoCopy;
            c.ScreenshotStrokeWidth = ScreenshotStrokeWidth;
            c.ScreenshotTextFontSize = ScreenshotTextFontSize;
            c.ScreenshotTextFontFamily = ScreenshotTextFontFamily;
            c.PinSaveDir = PinSaveDir;
            c.RecordingHotkey = RecordingHotkey;
            c.RecordingSaveDir = RecordingSaveDir;
            c.DefaultRecordingQuality = DefaultRecordingQuality;
            c.PinHotkey = PinHotkey;
            c.PinClickThroughHotkey = PinClickThroughHotkey;
            c.PinHistoryRetention = PinHistoryRetention;
            return c;
        }

        /// <summary>Apply only the known keys present in cfg; bad types are ignored.</summary>
        public static void ApplyFrom(HelperConfig target, Dictionary<string, object> cfg)
        {
            if (target == null || cfg == null) return;
            bool? b;
            b = Json.Bool(cfg, "enabled"); if (b.HasValue) target.Enabled = b.Value;
            b = Json.Bool(cfg, "autoCapture"); if (b.HasValue) target.AutoCapture = b.Value;
            object seconds;
            if (cfg.TryGetValue("toolbarTimeoutSeconds", out seconds) && seconds is int &&
                (int)seconds >= 0 && (int)seconds <= 3600) target.ToolbarTimeoutSeconds = (int)seconds;
            b = Json.Bool(cfg, "showSource"); if (b.HasValue) target.ShowSource = b.Value;
            b = Json.Bool(cfg, "skipDSH"); if (b.HasValue) target.SkipDSH = b.Value;
            b = Json.Bool(cfg, "screenshotEnabled"); if (b.HasValue) target.ScreenshotEnabled = b.Value;
            b = Json.Bool(cfg, "screenshotAutoCopy"); if (b.HasValue) target.ScreenshotAutoCopy = b.Value;
            int? iw = Json.Int(cfg, "screenshotStrokeWidth"); if (iw.HasValue && iw.Value >= 1 && iw.Value <= 24) target.ScreenshotStrokeWidth = iw.Value;
            iw = Json.Int(cfg, "screenshotTextFontSize"); if (iw.HasValue && iw.Value >= 6 && iw.Value <= 300) target.ScreenshotTextFontSize = iw.Value;
            string s = Json.Str(cfg, "uiLanguage");
            if (s != null) target.UiLanguage = s;
            s = Json.Str(cfg, "hotkey");
            if (s != null) target.Hotkey = s.Trim();
            s = Json.Str(cfg, "screenshotHotkey");
            if (s != null) target.ScreenshotHotkey = s.Trim();
            s = Json.Str(cfg, "screenshotTextFontFamily"); if (s != null) target.ScreenshotTextFontFamily = s.Trim();
            s = Json.Str(cfg, "pinSaveDir");
            if (s != null) target.PinSaveDir = s.Trim();
            s = Json.Str(cfg, "recordingHotkey");
            if (s != null) target.RecordingHotkey = s.Trim();
            s = Json.Str(cfg, "recordingSaveDir");
            if (s != null) target.RecordingSaveDir = s.Trim();
            switch (Json.Str(cfg, "recordingQuality"))
            {
                case "standard": target.DefaultRecordingQuality = RecordingQuality.Standard; break;
                case "high": target.DefaultRecordingQuality = RecordingQuality.High; break;
                case "original": target.DefaultRecordingQuality = RecordingQuality.Original; break;
            }
            s = Json.Str(cfg, "pinHotkey");
            if (s != null) target.PinHotkey = s.Trim();
            s = Json.Str(cfg, "pinClickThroughHotkey");
            if (s != null) target.PinClickThroughHotkey = s.Trim();
            s = Json.Str(cfg, "pinHistoryRetention");
            if (s != null)
            {
                s = s.Trim().ToLowerInvariant();
                if (s == "1d" || s == "3d" || s == "7d" || s == "1m" || s == "forever") target.PinHistoryRetention = s;
            }
            s = Json.Str(cfg, "appearance");
            if (s != null)
            {
                s = s.Trim().ToLowerInvariant();
                if (s == "dark" || s == "light" || s == "system") target.Appearance = s;
            }
            s = Json.Str(cfg, "targetLanguage");
            if (s != null && s.Trim().Length > 0) target.TargetLanguage = UiText.TargetCode(s.Trim()) ?? "auto";
            else if (cfg.ContainsKey("targetLanguage") && cfg["targetLanguage"] == null) target.TargetLanguage = "auto";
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

    // ---------------------------------------------------------------------
    // Theme palette.
    // ---------------------------------------------------------------------
    internal sealed class Palette
    {
        public string Name;
        public bool IsDark;
        public Brush CardBg, CardBorder, TextPrimary, TextSecondary, TextMuted;
        public Brush Accent, AccentStrong, AccentHover, AccentPressed, OnAccent, AccentSoft, ChipText;
        public Brush AccentGradStart, AccentGradEnd;
        public Brush SurfaceBg, SurfaceBorder, SourceText, SourceLabel;
        public Brush Skeleton, SkeletonHi;
        public Brush ButtonBg, ButtonHover, ButtonPressed, ButtonBorder, ButtonText;
        public Brush ToolbarBg, ToolbarBorder, ToolbarText, ToolbarHover, ToolbarAccent, ToolbarDivider;
        public Brush SuccessText, SuccessBg, SuccessHover, DangerText, DangerBg, DangerHover, DangerSoft, DangerBorder;
        public Brush ChipErrorBg, ChipErrorText, ChipNeutralBg, ChipNeutralText;
        public Brush CloseHover, ScrollThumb, ScrollThumbHover, SelectionBrush;
        public Brush MenuBg, MenuBorder, MenuHover, MenuText, MenuMuted, MenuAccent, MenuSeparator;
        public double ShadowOpacity, ShadowBlur, ShadowDepth;
    }

    internal static class Theme
    {
        public static readonly Palette Dark = BuildDark();
        public static readonly Palette Light = BuildLight();

        public static Palette Resolve(string appearance)
        {
            string a = (appearance ?? "dark").Trim().ToLowerInvariant();
            if (a == "light") return Light;
            if (a == "system") return SystemPrefersLight() ? Light : Dark;
            return Dark;
        }

        public static bool SystemPrefersLight()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("AppsUseLightTheme");
                        if (v != null) return Convert.ToInt32(v, CultureInfo.InvariantCulture) != 0;
                    }
                }
            }
            catch { }
            return false;
        }

        private static SolidColorBrush B(uint argb)
        {
            SolidColorBrush b = new SolidColorBrush(Color.FromArgb(
                (byte)((argb >> 24) & 0xFF), (byte)((argb >> 16) & 0xFF), (byte)((argb >> 8) & 0xFF), (byte)(argb & 0xFF)));
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush Grad(uint top, uint bottom)
        {
            LinearGradientBrush g = new LinearGradientBrush(
                Color.FromArgb((byte)((top >> 24) & 0xFF), (byte)((top >> 16) & 0xFF), (byte)((top >> 8) & 0xFF), (byte)(top & 0xFF)),
                Color.FromArgb((byte)((bottom >> 24) & 0xFF), (byte)((bottom >> 16) & 0xFF), (byte)((bottom >> 8) & 0xFF), (byte)(bottom & 0xFF)),
                new System.Windows.Point(0, 0), new System.Windows.Point(0.35, 1));
            g.Freeze();
            return g;
        }

        private static Palette BuildDark()
        {
            Palette p = new Palette();
            p.Name = "dark"; p.IsDark = true;
            // Card/toolbar/menu surfaces are deliberately achromatic: the background
            // layers must contain no hue. Colour is reserved for accents, buttons,
            // the badge, status highlights and error/copy feedback.
            p.CardBg = Grad(0xFF202020, 0xFF161616);
            p.CardBorder = B(0x26FFFFFF);
            p.TextPrimary = B(0xFFF4F4F4);
            p.TextSecondary = B(0xFFADADAD);
            p.TextMuted = B(0xFF858585);
            p.Accent = B(0xFF9BAFFF);
            p.AccentStrong = B(0xFF4D6BFE);
            p.AccentHover = B(0xFF607CFF);
            p.AccentPressed = B(0xFF425EEA);
            p.OnAccent = B(0xFFFFFFFF);
            p.AccentSoft = B(0x2A4D6BFE);
            p.ChipText = B(0xFFC3CEFF);
            p.AccentGradStart = B(0xFF6884FF);
            p.AccentGradEnd = B(0xFF4059F3);
            p.SurfaceBg = B(0x12FFFFFF);
            p.SurfaceBorder = B(0x1CFFFFFF);
            p.SourceText = B(0xFFC2C2C2);
            p.SourceLabel = B(0xFF8A8A8A);
            p.Skeleton = B(0x20FFFFFF);
            p.SkeletonHi = B(0x38FFFFFF);
            p.ButtonBg = B(0x14FFFFFF);
            p.ButtonHover = B(0x22FFFFFF);
            p.ButtonPressed = B(0x2DFFFFFF);
            p.ButtonBorder = B(0x24FFFFFF);
            p.ButtonText = B(0xFFEFEFEF);
            p.ToolbarBg = B(0xFF1E1E1E);
            p.ToolbarBorder = B(0xFF3A3A3A);
            p.ToolbarText = B(0xFFF4F4F4);
            p.ToolbarHover = B(0x18FFFFFF);
            p.ToolbarAccent = B(0xFF9BAFFF);
            p.ToolbarDivider = B(0x24FFFFFF);
            p.SuccessText = B(0xFF6EE7B7);
            p.SuccessBg = B(0xFF12946A);
            p.SuccessHover = B(0xFF16A577);
            p.DangerText = B(0xFFFFA0A0);
            p.DangerBg = B(0xFFC94B4B);
            p.DangerHover = B(0xFFD65A5A);
            p.DangerSoft = B(0x22FF6B6B);
            p.DangerBorder = B(0x40FF6B6B);
            p.ChipErrorBg = B(0x2AFF6B6B);
            p.ChipErrorText = B(0xFFFFB4B4);
            p.ChipNeutralBg = B(0x1AFFFFFF);
            p.ChipNeutralText = B(0xFFBDBDBD);
            p.CloseHover = B(0x1CFFFFFF);
            p.ScrollThumb = B(0x38FFFFFF);
            p.ScrollThumbHover = B(0x5CFFFFFF);
            p.SelectionBrush = B(0x704D6BFE);
            p.MenuBg = B(0xFF202020);
            p.MenuBorder = B(0xFF3A3A3A);
            p.MenuHover = B(0x1CFFFFFF);
            p.MenuText = B(0xFFF2F2F2);
            p.MenuMuted = B(0xFF909090);
            p.MenuAccent = B(0xFF9BAFFF);
            p.MenuSeparator = B(0x20FFFFFF);
            // Tighter halo than the original 32/8: enough depth to lift the
            // windows off the desktop without a wide grey cloud around them.
            p.ShadowOpacity = 0.50; p.ShadowBlur = 16; p.ShadowDepth = 4;
            return p;
        }

        private static Palette BuildLight()
        {
            Palette p = new Palette();
            p.Name = "light"; p.IsDark = false;
            p.CardBg = Grad(0xFFFFFFFF, 0xFFF7F7F7);
            p.CardBorder = B(0xFFE2E2E2);
            p.TextPrimary = B(0xFF171717);
            p.TextSecondary = B(0xFF606060);
            p.TextMuted = B(0xFF8A8A8A);
            p.Accent = B(0xFF3557F5);
            p.AccentStrong = B(0xFF3B5BF6);
            p.AccentHover = B(0xFF4B6AFF);
            p.AccentPressed = B(0xFF2E4CE0);
            p.OnAccent = B(0xFFFFFFFF);
            p.AccentSoft = B(0x163B5BF6);
            p.ChipText = B(0xFF2F4FE5);
            p.AccentGradStart = B(0xFF5470FF);
            p.AccentGradEnd = B(0xFF3653F0);
            p.SurfaceBg = B(0xFFF3F3F3);
            p.SurfaceBorder = B(0xFFE6E6E6);
            p.SourceText = B(0xFF4C4C4C);
            p.SourceLabel = B(0xFF888888);
            p.Skeleton = B(0xFFEBEBEB);
            p.SkeletonHi = B(0xFFF7F7F7);
            p.ButtonBg = B(0xFFF1F1F1);
            p.ButtonHover = B(0xFFE8E8E8);
            p.ButtonPressed = B(0xFFDEDEDE);
            p.ButtonBorder = B(0xFFE2E2E2);
            p.ButtonText = B(0xFF202020);
            p.ToolbarBg = B(0xFFFFFFFF);
            p.ToolbarBorder = B(0xFFDCDCDC);
            p.ToolbarText = B(0xFF1C1C1C);
            p.ToolbarHover = B(0xFFF1F1F1);
            p.ToolbarAccent = B(0xFF3557F5);
            p.ToolbarDivider = B(0xFFE6E6E6);
            p.SuccessText = B(0xFF047857);
            p.SuccessBg = B(0xFF0F9D70);
            p.SuccessHover = B(0xFF12AD7D);
            p.DangerText = B(0xFFC0392B);
            p.DangerBg = B(0xFFD14343);
            p.DangerHover = B(0xFFDF5252);
            p.DangerSoft = B(0xFFFFF2F1);
            p.DangerBorder = B(0xFFFFD7D2);
            p.ChipErrorBg = B(0xFFFFF0EF);
            p.ChipErrorText = B(0xFFC43D32);
            p.ChipNeutralBg = B(0xFFF0F0F0);
            p.ChipNeutralText = B(0xFF606060);
            p.CloseHover = B(0xFFEFEFEF);
            p.ScrollThumb = B(0xFFC8C8C8);
            p.ScrollThumbHover = B(0xFFADADAD);
            p.SelectionBrush = B(0x5C3B5BF6);
            p.MenuBg = B(0xFFFFFFFF);
            p.MenuBorder = B(0xFFE2E2E2);
            p.MenuHover = B(0xFFF2F2F2);
            p.MenuText = B(0xFF1C1C1C);
            p.MenuMuted = B(0xFF8A8A8A);
            p.MenuAccent = B(0xFF3557F5);
            p.MenuSeparator = B(0xFFECECEC);
            p.ShadowOpacity = 0.18; p.ShadowBlur = 14; p.ShadowDepth = 3;
            return p;
        }
    }

    // ---------------------------------------------------------------------
    // "Open DeepSeek Harness" helper for the tray.
    // ---------------------------------------------------------------------
    internal static class DshLauncher
    {
        public static bool Open(string dshExe)
        {
            try
            {
                string exeName = null;
                if (!string.IsNullOrEmpty(dshExe))
                {
                    try { exeName = System.IO.Path.GetFileNameWithoutExtension(dshExe); } catch { }
                }
                List<string> names = new List<string>();
                if (!string.IsNullOrEmpty(exeName)) names.Add(exeName);
                if (!names.Contains("DeepSeek Harness")) names.Add("DeepSeek Harness");

                foreach (string name in names)
                {
                    Process[] procs;
                    try { procs = Process.GetProcessesByName(name); } catch { continue; }
                    foreach (Process p in procs)
                    {
                        try
                        {
                            IntPtr h = p.MainWindowHandle;
                            if (h == IntPtr.Zero) continue;
                            if (Native.IsIconic(h)) Native.ShowWindow(h, Native.SW_RESTORE);
                            else Native.ShowWindow(h, Native.SW_SHOW);
                            bool ok = Native.SetForegroundWindow(h);
                            if (!ok)
                            {
                                try { Native.AllowSetForegroundWindow(0xFFFFFFFF); } catch { }
                                ok = Native.SetForegroundWindow(h);
                            }
                            if (!ok)
                            {
                                try { Native.BringWindowToTop(h); Native.SwitchToThisWindow(h, true); } catch { }
                            }
                            Log.Info("open-dsh: focused existing window pid=" + p.Id + " ok=" + ok);
                            return true;
                        }
                        catch (Exception ex) { Log.Exception("open-dsh window", ex); }
                        finally { try { p.Dispose(); } catch { } }
                    }
                }
                if (!string.IsNullOrEmpty(dshExe) && File.Exists(dshExe))
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = dshExe;
                    psi.UseShellExecute = true;
                    try { psi.WorkingDirectory = System.IO.Path.GetDirectoryName(dshExe); } catch { }
                    try { Process.Start(psi); Log.Info("open-dsh: launched --dsh-exe"); return true; } catch (Exception ex) { Log.Exception("open-dsh launch", ex); }
                }
                Log.Warn("open-dsh: no running DeepSeek Harness window and no launchable --dsh-exe");
            }
            catch (Exception ex) { Log.Exception("open-dsh", ex); }
            return false;
        }
    }
}
