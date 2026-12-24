// Run with native/build.ps1 -TestHotkeys on Windows. Only rare F13–F24
// combinations are registered, and no keystrokes are injected into the desktop.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace DshScreenKit
{
    internal static class HotkeyTests
    {
        private const string Prefix = "Ctrl+Alt+Shift+F";
        private const uint Mods = Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_ALT;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Available(int number, bool expected)
        {
            bool got = Native.RegisterHotKey(IntPtr.Zero, 700, Mods, (uint)(0x70 + number - 1));
            if (got) Native.UnregisterHotKey(IntPtr.Zero, 700);
            Require(got == expected, Prefix + number + " availability expected " + expected);
        }

        private static int Hold()
        {
            // A different process holds two test combinations until released.
            if (!Native.RegisterHotKey(IntPtr.Zero, 701, Mods, 0x86) ||
                !Native.RegisterHotKey(IntPtr.Zero, 702, Mods, 0x87)) return 1;
            Console.WriteLine("ready");
            Console.ReadLine();
            Native.UnregisterHotKey(IntPtr.Zero, 701);
            Native.UnregisterHotKey(IntPtr.Zero, 702);
            return 0;
        }

        private static T Get<T>(HotkeyManager manager, string name)
        {
            return (T)typeof(HotkeyManager).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--hold") return Hold();
            try
            {
                SettingsTests.Verify();
                Verify();
                VerifyRestart();
                Console.WriteLine("PASS Windows global hotkey tests");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        private static void VerifyRestart()
        {
            var cfg = new HelperConfig { Hotkey = Prefix + 18 };
            string file = Path.Combine(Path.GetTempPath(), "dsh-fallback-" + Guid.NewGuid().ToString("N") + ".json");
            Func<HotkeyBinding> create = () => new HotkeyBinding("hotkey", c => c.Hotkey, delegate { });
            Require(Native.RegisterHotKey(IntPtr.Zero, 705, Mods, 0x83), "hold test F20");
            try
            {
                using (var first = new HotkeyManager(create()) { FallbackPath = file })
                {
                    first.Apply(cfg, false);
                    Require(!File.Exists(file), "normal startup needs no fallback file");
                    cfg.Hotkey = Prefix + 20;
                    first.Apply(cfg, false);
                    Require(File.Exists(file), "failed replacement persisted");
                }
                Available(18, true);
                var binding = create();
                using (var restarted = new HotkeyManager(binding) { FallbackPath = file })
                {
                    restarted.Apply(cfg, false);
                    Require(binding.Status == "occupied" && binding.CurrentSpec == Prefix + 18, "old chord restored");
                    Available(18, false);
                    Native.UnregisterHotKey(IntPtr.Zero, 705);
                    restarted.Apply(cfg, false, "*");
                    Require(binding.CurrentSpec == Prefix + 20 && !File.Exists(file), "resolved fallback forgotten");
                    Available(18, true);
                    Available(20, false);
                    cfg.Hotkey = "A";
                    restarted.Apply(cfg, false);
                    Require(File.Exists(file), "second failed replacement persisted");
                }
                using (var changed = new HotkeyManager(create()) { FallbackPath = file })
                {
                    cfg.Hotkey = "B";
                    changed.Apply(cfg, false);
                    Require(!changed.Entries[0].IsRegistered && !File.Exists(file), "ignore stale fallback on config edit");
                }
            }
            finally
            {
                Native.UnregisterHotKey(IntPtr.Zero, 705);
                if (File.Exists(file)) File.Delete(file);
            }
            Console.WriteLine("PASS fallback across restarts, stale config and cleanup");
        }

        private static void Verify()
        {
            var cfg = new HelperConfig {
                Hotkey = Prefix + 13, ScreenshotHotkey = Prefix + 14, RecordingHotkey = Prefix + 15,
                PinHotkey = Prefix + 16, PinClickThroughHotkey = Prefix + 17
            };
            int pressed = 0;
            var selection = new HotkeyBinding("hotkey", c => c.Hotkey, delegate { pressed = 1; });
            var shot = new HotkeyBinding("screenshotHotkey", c => c.ScreenshotHotkey, delegate { pressed = 2; });
            var record = new HotkeyBinding("recordingHotkey", c => c.RecordingHotkey, delegate { pressed = 3; });
            var pin = new HotkeyBinding("pinHotkey", c => c.PinHotkey, delegate { pressed = 4; });
            var through = new HotkeyBinding("pinClickThroughHotkey", c => c.PinClickThroughHotkey, delegate { pressed = 5; });
            using (var manager = new HotkeyManager(selection, shot, record, pin, through))
            {
                Require(manager.Apply(cfg, false), "initial registration");
                Require(manager.Entries.All(k => k.IsRegistered && k.Status == "registered"), "all five registered");
                var ids = Get<Dictionary<uint, int>>(manager, "_registrations");
                var hwnd = Get<HwndSource>(manager, "_source").Handle;
                uint first = selection.Active;
                int id = ids[first];
                cfg.Appearance = "light";
                Require(!manager.Apply(cfg, false) && ids[first] == id, "duplicate init or unrelated edit");
                cfg.Hotkey = "option + SHIFT + control + f13";
                manager.Apply(cfg, false);
                Require(selection.CurrentSpec == cfg.Hotkey && ids[first] == id, "aliases retain registration");
                cfg.RecordingHotkey = "option+Control+Shift+f14";
                manager.Apply(cfg, false);
                Require(record.Status == "duplicate" && record.ConflictWith == shot.Field &&
                    record.CurrentSpec == Prefix + 15 && !shot.HasIssue, "duplicate preserves both bindings");
                cfg.RecordingHotkey = Prefix + 13;
                cfg.Hotkey = Prefix + 14;
                cfg.ScreenshotHotkey = Prefix + 15;
                manager.Apply(cfg, false);
                Require(ids[first] == id && record.Active == first && ids.Count == 5, "three-way swap");
                SendMessage(hwnd, Native.WM_HOTKEY, new IntPtr(id), new IntPtr(first));
                Require(pressed == 3, "dispatch follows new owner");
                manager.Capture = delegate(string spec) { return spec == cfg.RecordingHotkey; };
                pressed = 0;
                SendMessage(hwnd, Native.WM_HOTKEY, new IntPtr(id), new IntPtr(first));
                Require(pressed == 0, "editor consumes plugin-owned chord");
                manager.Capture = null;
                Console.WriteLine("PASS alias normalization, duplicates, atomic swap and WM_HOTKEY dispatch");

                using (var holder = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--hold") {
                    CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
                }))
                {
                    try
                    {
                        Require(holder.StandardOutput.ReadLine() == "ready", "second process could not register test keys");
                        cfg.Hotkey = Prefix + 15;
                        cfg.ScreenshotHotkey = Prefix + 16;
                        cfg.PinHotkey = Prefix + 23;
                        cfg.PinClickThroughHotkey = Prefix + 24;
                        manager.Apply(cfg, false);
                        Require(pin.Status == "occupied" && pin.ErrorCode == 1409 && through.ErrorCode == 1409, "Windows error 1409");
                        Require(pin.CurrentSpec == Prefix + 16 && through.CurrentSpec == Prefix + 17, "fallback on external conflict");
                        Require(shot.ConflictWith == pin.Field && selection.ConflictWith == shot.Field &&
                            shot.Status == "duplicate" && selection.Status == "duplicate", "blocked chain");
                        for (int n = 13; n < 18; n++) Available(n, false);
                        Require(!manager.Apply(cfg, false), "same config must not retry");
                        VerifyTray(manager, cfg);
                    }
                    finally { holder.StandardInput.Close(); holder.WaitForExit(3000); }
                    Require(holder.HasExited && holder.ExitCode == 0, "release external owner");
                }
                manager.Apply(cfg, false, pin.Field);
                Require(pin.CurrentSpec == Prefix + 23 && through.CurrentSpec == Prefix + 17 &&
                    through.Status == "occupied" && shot.Active != 0 && !shot.HasIssue && !selection.HasIssue, "selective retry");
                Available(14, true);
                Available(24, true);
                manager.Apply(cfg, false, "*");
                Require(through.Status == "registered" && ids[first] == id, "retry all preserves healthy IDs");
                Available(17, true);
                Available(24, false);
                Console.WriteLine("PASS cross-process 1409, retained chords, dependency chain, selective and full retry");

                cfg.RecordingHotkey = "Ctrl++A";
                manager.Apply(cfg, false);
                Require(record.Status == "invalid" && record.Active == first, "invalid config keeps active binding");
                cfg.RecordingHotkey = "";
                manager.Apply(cfg, false);
                Require(record.Status == "unset" && !record.IsRegistered, "clear binding");
                Available(13, true);
                manager.Apply(cfg, true);
                Require(selection.Status == "paused" && !selection.IsRegistered, "pause");
                Available(15, true);
                manager.Apply(cfg, false);
                Available(15, false);
                cfg.Enabled = false;
                manager.Apply(cfg, false);
                Require(shot.IsRegistered && selection.Status == "disabled", "independent selection switch");
                Available(15, true);
                cfg.ScreenshotEnabled = false;
                manager.Apply(cfg, false);
                Require(ids.Count == 0 && manager.Entries.All(k => k.Status == "disabled"), "disable releases all");
                cfg.ScreenshotHotkey = cfg.PinHotkey;
                cfg.ScreenshotEnabled = true;
                manager.Apply(cfg, false);
                Require(shot.IsRegistered && pin.Status == "duplicate" && !pin.IsRegistered, "duplicate on re-enable");
                cfg.ScreenshotHotkey = "";
                manager.Apply(cfg, false);
                Require(pin.IsRegistered && pin.Status == "registered", "released internal conflict");
                Console.WriteLine("PASS invalid, clear, pause/resume, independent toggles and re-enable");
            }
            for (int n = 13; n <= 17; n++) Available(n, true);
            Available(23, true);
            Available(24, true);
        }

        private static void VerifyTray(HotkeyManager manager, HelperConfig cfg)
        {
            UiText.SetLanguage("zh-CN");
            using (var tray = new TrayService(() => Theme.Light, () => cfg, () => false, null, null, "",
                null, null, null, null, null, null))
            {
                int notices = 0, retries = 0;
                string title = "", body = "";
                tray.HotkeyNotice = delegate(string caption, string text) { notices++; title = caption; body = text; };
                tray.AttachHotkeys(manager, delegate { retries++; });
                tray.ReportHotkeys(false, false);
                tray.ReportHotkeys(false, false);
                Require(notices == 1 && title.Contains("(4)") && body.Contains("F23") && body.Contains("F24"), "single summary");
                var menu = (Forms.ContextMenuStrip)typeof(TrayService).GetField("_nativeMenu",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tray);
                var opening = new CancelEventArgs(true);
                typeof(Forms.ToolStripDropDown).GetMethod("OnOpening", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(menu, new object[] { opening });
                var items = menu.Items.OfType<Forms.ToolStripMenuItem>().ToArray();
                Require(!opening.Cancel && items.Any(k => k.Text.Contains(UiText.T("hotkeyIssues"))), "conflict in tray");
                Require(items.Single(k => k.Text == UiText.T("groupScreenshot")).ShortcutKeyDisplayString == Prefix + 15,
                    "show effective shortcut in tray");
                Require(items.Any(k => k.Text.Contains(UiText.T("hotkeyOccupied"))), "tray reason");
                items.Single(k => k.Text == UiText.T("hotkeyRetry")).PerformClick();
                Require(retries == 1, "tray retry callback");
                Console.WriteLine("PASS one summary, tray warnings, active key label and retry");
            }
        }
    }
}
