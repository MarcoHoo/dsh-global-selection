using System;
using System.Collections.Generic;

namespace DshScreenKit
{
    internal static class AppRules
    {
        public static string DshExeName = "";

        // Ctrl+C fallback is never sent to these processes / window classes: Ctrl+C means
        // SIGINT or another destructive action there. (UIA capture is still allowed.)
        private static readonly HashSet<string> TerminalProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "windowsterminal", "wt", "conhost", "openconsole", "cmd", "powershell", "pwsh",
            "mintty", "bash", "wsl", "wslhost", "wslrelay", "alacritty", "wezterm", "wezterm-gui",
            "tabby", "hyper", "terminus", "kitty", "putty", "mobaxterm", "securecrt", "finalshell",
            "xshell", "conemu", "conemuc", "cmder", "fluentterminal", "rio", "ghostty", "warp",
            "code", "cursor", "windsurf", "kiro", "positron"
        };

        private static readonly HashSet<string> TerminalClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS", "mintty", "VirtualConsoleClass",
            "org.wezfurlong.wezterm", "Alacritty", "PuTTY", "PuTTYConfigBox", "VcXsrv"
        };

        // WPS Spreadsheets can use either the shared wps frame or its own et window.
        // Replacing its clipboard cancels copy mode even if the text is restored.
        private static readonly HashSet<string> WpsProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "wps", "et", "wpp", "wpspdf", "wpsoffice", "kwps", "ket", "kwpp"
        };

        // Clicks on these shell surfaces must never be treated as double/triple-click text
        // selections (tray icon, taskbar, desktop, start menu, lock screen).
        private static readonly HashSet<string> ShellProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "lockapp", "logonui", "startmenuexperiencehost", "searchhost", "searchapp",
            "shellexperiencehost", "textinputhost"
        };

        private static readonly HashSet<string> ShellClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "MultitaskingViewFrame",
            "TaskListThumbnailWnd", "ForegroundStaging",
            "NativeHWNDHost", "Xaml_WindowedPopupClass", "NotifyIconOverflowWindow",
            "TopLevelWindowForOverflowXamlIsland"
        };

        public static bool IsLockOrLogon(string procName)
        {
            return string.Equals(procName, "LockApp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "LogonUI", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "Winlogon", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsWpsProcess(string procName)
        {
            return WpsProcs.Contains(procName);
        }

        internal static string[] WpsMembers()
        {
            var names = new string[WpsProcs.Count];
            WpsProcs.CopyTo(names);
            Array.Sort(names, StringComparer.Ordinal);
            return names;
        }

        public static bool IsWpsWriter(string procName)
        {
            return string.Equals(procName, "wps", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "kwps", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "wpsoffice", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsWpsSpreadsheet(string procName)
        {
            return string.Equals(procName, "et", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "ket", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "wps", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "wpsoffice", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsWpsPresentation(string procName)
        {
            return string.Equals(procName, "wpp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "kwpp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "wps", StringComparison.OrdinalIgnoreCase)
                || string.Equals(procName, "wpsoffice", StringComparison.OrdinalIgnoreCase);
        }

        public static bool CanUseClipboardFallback(CaptureTrigger trigger, string procName, string className)
        {
            return trigger == CaptureTrigger.Hotkey
                && !string.IsNullOrEmpty(procName) && !IsWpsProcess(procName)
                && !IsShellSurfaceForClicks(procName, className)
                && !TerminalProcs.Contains(procName) && !TerminalClasses.Contains(className)
                && !string.Equals(procName, PluginIdentity.Id, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsShellSurfaceForClicks(string procName, string className)
        {
            if (!string.IsNullOrEmpty(className) && ShellClasses.Contains(className)) return true;
            if (!string.IsNullOrEmpty(procName) && ShellProcs.Contains(procName)) return true;
            return IsLockOrLogon(procName);
        }

        public static bool IsDshProcess(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return false;
            if (string.Equals(procName, "DeepSeek Harness", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(procName, "DeepSeekHarness", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(procName, "deepseek-harness", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(procName, "dsh", StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(DshExeName) && string.Equals(procName, DshExeName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Electron apps share Chromium's window hierarchy even when their
        // executable is unknown. This is a provider hint, never an allowlist.
        internal static bool IsChromiumFrame(string windowClass)
        {
            return windowClass != null && windowClass.StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal);
        }

        public static bool IsChromiumLike(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return false;
            string p = procName.ToLowerInvariant();
            if (p == "chrome" || p == "msedge" || p == "brave" || p == "chromium" || p == "vivaldi" || p == "opera"
                || p == "opera_gx" || p == "arc" || p == "360chromex" || p == "360chrome" || p == "360se" || p == "360ee"
                || p == "qqbrowser" || p == "quark") return true;
            return false;
        }
    }
}
