// Native.cs - Win32 interop for the dsh-screenkit helper.
// The process is PerMonitorV2 DPI aware (see app.manifest), so every coordinate
// handled here is a physical desktop pixel unless explicitly noted as a DIP.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DshScreenKit
{
    internal static class Native
    {
        // ---- hook / message constants ----
        public const int WH_MOUSE_LL = 14;
        public const int WM_MOUSEMOVE = 0x0200;
        public const int WM_LBUTTONDOWN = 0x0201;
        public const int WM_LBUTTONUP = 0x0202;
        public const int WM_RBUTTONDOWN = 0x0204;
        public const int WM_MBUTTONDOWN = 0x0207;
        public const int WM_XBUTTONDOWN = 0x020B;
        public const int WM_MOUSEWHEEL = 0x020A;
        public const int WM_MOUSEHWHEEL = 0x020E;
        public const int WM_HOTKEY = 0x0312;
        public const int WM_GETMINMAXINFO = 0x0024;
        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;

        // ---- window style constants ----
        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TOOLWINDOW = 0x00000080L;
        public const long WS_EX_TOPMOST = 0x00000008L;
        public const long WS_EX_NOACTIVATE = 0x08000000L;
        public const long WS_EX_APPWINDOW = 0x00040000L;
        public const long WS_EX_TRANSPARENT = 0x00000020L;
        public const long WS_EX_LAYERED = 0x00080000L;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_FRAMECHANGED = 0x0020;
        public const int SW_RESTORE = 9;
        public const int SW_SHOW = 5;
        public const uint MONITOR_DEFAULTTONEAREST = 2;

        // ---- hotkey modifiers ----
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        // ---- virtual keys ----
        public const int VK_SHIFT = 0x10;
        public const int VK_CONTROL = 0x11;
        public const int VK_MENU = 0x12;
        public const int VK_LWIN = 0x5B;
        public const int VK_RWIN = 0x5C;
        public const int VK_C = 0x43;

        public const int SM_CXDRAG = 0x44;
        public const int SM_CYDRAG = 0x45;
        public const int SM_CXDOUBLECLK = 0x24;
        public const int SM_CYDOUBLECLK = 0x25;
        public const int SM_XVIRTUALSCREEN = 76;
        public const int SM_YVIRTUALSCREEN = 77;
        public const int SM_CXVIRTUALSCREEN = 78;
        public const int SM_CYVIRTUALSCREEN = 79;

        // ---- structs ----
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
            public POINT(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
            public bool Contains(int x, int y) { return x >= Left && x < Right && y >= Top && y < Bottom; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit, Size = 40)]
        private struct INPUT
        {
            [FieldOffset(0)] public uint type;
            [FieldOffset(8)] public MOUSEINPUT mi;
            [FieldOffset(8)] public KEYBDINPUT ki;
        }

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_SCANCODE = 0x0008;

        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        // ---- user32 / kernel32 ----
        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        public delegate bool EnumWindowProc(IntPtr hwnd, IntPtr param);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowProc callback, IntPtr param);

        [DllImport("user32.dll")]
        public static extern bool EnumChildWindows(IntPtr parent, EnumWindowProc callback, IntPtr param);

        [DllImport("user32.dll")]
        public static extern bool IsChild(IntPtr parent, IntPtr candidate);

        [StructLayout(LayoutKind.Sequential)]
        private struct GUITHREADINFO
        {
            public int Size, Flags;
            public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            public RECT CaretRect;
        }

        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);

        public static IntPtr FocusedWindow()
        {
            var info = new GUITHREADINFO { Size = Marshal.SizeOf(typeof(GUITHREADINFO)) };
            return GetGUIThreadInfo(0, ref info) ? info.Focus : IntPtr.Zero;
        }

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT pt);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam,
            uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

        public const uint GA_PARENT = 1, GA_ROOT = 2;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT p);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetCursorPos(int x, int y);


        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        public static extern uint GetDoubleClickTime();

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);

        [DllImport("user32.dll")]
        public static extern bool AllowSetForegroundWindow(uint dwProcessId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern uint GetClipboardSequenceNumber();

        [DllImport("user32.dll")]
        public static extern IntPtr GetClipboardOwner();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool OpenClipboard(IntPtr hWndNewOwner);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool CloseClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool EmptyClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetClipboardData(uint uFormat);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool IsClipboardFormatAvailable(uint format);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GlobalUnlock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GlobalFree(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern UIntPtr GlobalSize(IntPtr hMem);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        public static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        // ---- helpers ----

        public static string ClassNameOf(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            try
            {
                StringBuilder sb = new StringBuilder(256);
                int n = GetClassName(hwnd, sb, sb.Capacity);
                return n > 0 ? sb.ToString() : "";
            }
            catch { return ""; }
        }

        public static string WindowTitleOf(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            try
            {
                StringBuilder sb = new StringBuilder(512);
                int n = GetWindowText(hwnd, sb, sb.Capacity);
                return n > 0 ? sb.ToString() : "";
            }
            catch { return ""; }
        }

        public static uint PidOfWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return 0;
            try
            {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                return pid;
            }
            catch { return 0; }
        }

        public static string ProcessNameOfPid(uint pid)
        {
            if (pid == 0) return "";
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return p.ProcessName ?? "";
                }
            }
            catch { return ""; }
        }

        public static string ProcessNameOfWindow(IntPtr hwnd)
        {
            return ProcessNameOfPid(PidOfWindow(hwnd));
        }

        public static IntPtr RootWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return IntPtr.Zero;
            try
            {
                IntPtr root = GetAncestor(hwnd, GA_ROOT);
                return root != IntPtr.Zero ? root : hwnd;
            }
            catch { return hwnd; }
        }

        public static IntPtr RootWindowAt(int x, int y)
        {
            POINT pt = new POINT(x, y);
            IntPtr h = WindowFromPoint(pt);
            return RootWindow(h);
        }

        /// <summary>
        /// Ask the window under the point what part of itself it is (WM_NCHITTEST).
        /// Returns the HT* code, or int.MinValue when it cannot be determined.
        /// A non-client hit (title bar, scrollbar, border, menu, close button…) means a
        /// mouse drag there is a window/scrollbar drag, never a text selection.
        /// </summary>
        public static int HitTestAt(POINT pt)
        {
            try
            {
                IntPtr h = WindowFromPoint(pt);
                if (h == IntPtr.Zero) return int.MinValue;
                IntPtr result;
                IntPtr ok = SendMessageTimeout(h, 0x0084 /* WM_NCHITTEST */, IntPtr.Zero,
                    new IntPtr(((pt.Y & 0xFFFF) << 16) | (pt.X & 0xFFFF)),
                    0x0002 /* SMTO_ABORTIFHUNG */ | 0x0001 /* SMTO_BLOCK */, 60, out result);
                if (ok == IntPtr.Zero && Marshal.GetLastWin32Error() == 1460) throw new TimeoutException();
                if (ok == IntPtr.Zero) return int.MinValue;
                return result.ToInt32();
            }
            catch (TimeoutException) { throw; }
            catch { return int.MinValue; }
        }

        /// <summary>The bounding rectangle of all monitors in physical desktop pixels.</summary>
        public static RECT GetVirtualScreenRect()
        {
            RECT r = new RECT();
            r.Left = GetSystemMetrics(SM_XVIRTUALSCREEN);
            r.Top = GetSystemMetrics(SM_YVIRTUALSCREEN);
            r.Right = r.Left + Math.Max(1, GetSystemMetrics(SM_CXVIRTUALSCREEN));
            r.Bottom = r.Top + Math.Max(1, GetSystemMetrics(SM_CYVIRTUALSCREEN));
            if (r.Width <= 0 || r.Height <= 0)
            {
                r.Left = 0; r.Top = 0;
                r.Right = Math.Max(1, GetSystemMetrics(0));
                r.Bottom = Math.Max(1, GetSystemMetrics(1));
            }
            return r;
        }

        public static RECT GetWindowRectSafe(IntPtr hwnd)
        {
            RECT r;
            if (hwnd != IntPtr.Zero)
            {
                try { if (GetWindowRect(hwnd, out r)) return r; } catch { }
            }
            return new RECT();
        }

        public static bool TryGetWorkArea(POINT pt, out RECT work, out RECT monitor, out uint dpi)
        {
            work = new RECT();
            monitor = new RECT();
            dpi = 96;
            try
            {
                IntPtr mon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
                if (mon == IntPtr.Zero) return false;
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(mon, ref mi)) return false;
                work = mi.rcWork;
                monitor = mi.rcMonitor;
                dpi = DpiForMonitor(mon);
                if (work.Width <= 0 || work.Height <= 0) { work = monitor; }
                return true;
            }
            catch { return false; }
        }

        public static uint DpiForMonitor(IntPtr mon)
        {
            try
            {
                uint dx, dy;
                if (GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx >= 48 && dx <= 960) return dx;
            }
            catch { }
            try
            {
                IntPtr dc = GetDC(IntPtr.Zero);
                if (dc != IntPtr.Zero)
                {
                    int v = GetDeviceCaps(dc, 88); // LOGPIXELSX
                    ReleaseDC(IntPtr.Zero, dc);
                    if (v >= 48 && v <= 960) return (uint)v;
                }
            }
            catch { }
            return 96;
        }

        public static int DpiForWindowSafe(IntPtr hwnd)
        {
            try
            {
                if (hwnd != IntPtr.Zero)
                {
                    uint d = GetDpiForWindow(hwnd);
                    if (d >= 48 && d <= 960) return (int)d;
                }
            }
            catch { }
            return 96;
        }

        public static bool IsKeyDown(int vk)
        {
            try { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
            catch { return false; }
        }

        public static bool AnyModifierDown()
        {
            return IsKeyDown(VK_CONTROL) || IsKeyDown(VK_MENU) || IsKeyDown(VK_SHIFT) || IsKeyDown(VK_LWIN) || IsKeyDown(VK_RWIN);
        }

        private static INPUT KeyInput(ushort vk, bool up)
        {
            INPUT i = new INPUT();
            i.type = INPUT_KEYBOARD;
            i.ki.wVk = vk;
            i.ki.wScan = (ushort)MapVirtualKey(vk, 0);
            i.ki.dwFlags = up ? KEYEVENTF_KEYUP : 0;
            return i;
        }

        /// <summary>Synthesise Ctrl+C via SendInput. Used only by the clipboard fallback path.</summary>
        public static bool SendCtrlC()
        {
            try
            {
                INPUT[] ctrlDown = new INPUT[] { KeyInput((ushort)VK_CONTROL, false) };
                INPUT[] cDown = new INPUT[] { KeyInput((ushort)VK_C, false) };
                INPUT[] cUp = new INPUT[] { KeyInput((ushort)VK_C, true) };
                INPUT[] ctrlUp = new INPUT[] { KeyInput((ushort)VK_CONTROL, true) };
                int size = Marshal.SizeOf(typeof(INPUT));
                uint r1 = SendInput((uint)ctrlDown.Length, ctrlDown, size);
                Thread.Sleep(8);
                uint r2 = SendInput((uint)cDown.Length, cDown, size);
                Thread.Sleep(28);
                uint r3 = SendInput((uint)cUp.Length, cUp, size);
                Thread.Sleep(8);
                uint r4 = SendInput((uint)ctrlUp.Length, ctrlUp, size);
                return r1 == 1 && r2 == 1 && r3 == 1 && r4 == 1;
            }
            catch { return false; }
        }

        public static long HwndValue(IntPtr hwnd) { return hwnd.ToInt64(); }
    }
}
