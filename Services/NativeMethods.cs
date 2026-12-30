using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace Centik.Services;

public static class NativeMethods
{
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const int WM_HOTKEY = 0x0312;
    public const int WM_DEVICECHANGE = 0x0219;
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_NOREPEAT = 0x4000;
    public const uint VK_SPACE = 0x20;
    public const uint VK_O = 0x4F;
    public const uint VK_T = 0x54;
    public const uint VK_OEM_3 = 0xC0;

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;

    public const uint ES_CONTINUOUS = 0x80000000;
    public const uint ES_SYSTEM_REQUIRED = 0x00000001;
    public const uint ES_DISPLAY_REQUIRED = 0x00000002;

    public const uint SHERB_NOCONFIRMATION = 0x00000001;
    public const uint SHERB_NOPROGRESSUI = 0x00000002;
    public const uint SHERB_NOSOUND = 0x00000004;

    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;

    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
        public ulong ToUInt64() => ((ulong)dwHighDateTime << 32) | dwLowDateTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    public class MEMORYSTATUSEX
    {
        public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("user32.dll")]
    public static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    public static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern short GetKeyState(int nVirtKey);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("gdi32.dll")]
    public static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int cx, int cy);

    [DllImport("user32.dll")]
    public static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

    [DllImport("user32.dll")]
    public static extern bool LockWorkStation();

    [DllImport("kernel32.dll")]
    public static extern uint SetThreadExecutionState(uint esFlags);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PrivateExtractIconsW(
        string szFileName,
        int nIconIndex,
        int cxIcon,
        int cyIcon,
        IntPtr[] phicon,
        uint[] piconid,
        uint nIcons,
        uint flags);

    private static readonly ConcurrentDictionary<string, string?> IconCache = new(StringComparer.OrdinalIgnoreCase);

    public static void SetClickThrough(IntPtr hwnd, bool clickThrough)
    {
        if (hwnd == IntPtr.Zero) return;
        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        int desired = exStyle | WS_EX_TOOLWINDOW | WS_EX_LAYERED;
        if (clickThrough)
            desired |= WS_EX_TRANSPARENT;
        else
            desired &= ~WS_EX_TRANSPARENT;

        if (desired != exStyle)
            SetWindowLong(hwnd, GWL_EXSTYLE, desired);
    }

    public static void EnsureOverlayBackingClickThrough(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        int desired = ex | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
        if (desired != ex)
            SetWindowLong(hwnd, GWL_EXSTYLE, desired);
    }

    /// <summary>
    /// WebView2CompositionControl spawns a top-level msedgewebview2 Chrome_WidgetWin_1 backing window
    /// at HWND_BOTTOM (directly above Windows Explorer's Progman desktop) with WS_EX_NOREDIRECTIONBITMAP
    /// &amp; WS_EX_LAYERED, but WITHOUT WS_EX_TRANSPARENT — which otherwise swallows all clicks on Desktop icons!
    /// Adding WS_EX_TRANSPARENT lets 100% of desktop clicks pass straight through to Progman/WorkerW.
    /// </summary>
    public static IntPtr MakeWebViewCompositionBackingClickThrough(uint browserPid, string hostTitle)
    {
        IntPtr matched = IntPtr.Zero;
        try
        {
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h)) return true;
                int ex = GetWindowLong(h, GWL_EXSTYLE);
                if ((ex & WS_EX_NOREDIRECTIONBITMAP) == 0 || (ex & WS_EX_NOACTIVATE) == 0)
                    return true;

                if (!string.Equals(GetWindowClass(h), "Chrome_WidgetWin_1", StringComparison.Ordinal))
                    return true;

                GetWindowThreadProcessId(h, out uint pid);
                bool pidMatch = browserPid != 0 && pid == browserPid;
                bool titleMatch = !string.IsNullOrEmpty(hostTitle) &&
                                  string.Equals(GetWindowTitle(h), hostTitle, StringComparison.Ordinal);

                if (pidMatch || titleMatch)
                {
                    EnsureOverlayBackingClickThrough(h);
                    matched = h;
                }
                return true;
            }, IntPtr.Zero);
        }
        catch
        {
        }
        return matched;
    }

    public static bool IsCapsLockOn() => (GetKeyState(0x14) & 0x0001) != 0;

    public static string GetWindowTitle(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "";
        var sb = new System.Text.StringBuilder(256);
        int len = GetWindowText(hwnd, sb, sb.Capacity);
        return len > 0 ? sb.ToString().Trim() : "";
    }

    public static string GetWindowClass(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "";
        var sb = new System.Text.StringBuilder(128);
        int len = GetClassName(hwnd, sb, sb.Capacity);
        return len > 0 ? sb.ToString() : "";
    }

    public static bool IsExternalAppWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if ((int)pid == Environment.ProcessId) return false;

        string cls = GetWindowClass(hwnd);
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
            return false;

        return true;
    }

    public static bool IsForegroundFullscreenOnMonitor(System.Windows.Forms.Screen scr)
    {
        IntPtr fg = GetForegroundWindow();
        if (!IsExternalAppWindow(fg)) return false;

        string cls = GetWindowClass(fg);
        if (cls.Contains("CoreWindow", StringComparison.OrdinalIgnoreCase))
            return false;

        if (!GetWindowRect(fg, out var r)) return false;

        var b = scr.Bounds;
        return r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom;
    }

    public static List<(IntPtr Hwnd, string ProcessName, string Title)> EnumerateVisibleAppWindows()
    {
        var results = new List<(IntPtr, string, string)>();
        try
        {
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h)) return true;
                string title = GetWindowTitle(h);
                if (string.IsNullOrWhiteSpace(title)) return true;
                if (!IsExternalAppWindow(h)) return true;

                GetWindowThreadProcessId(h, out uint pid);
                if (pid <= 4) return true;

                string procName = "";
                try
                {
                    using var p = Process.GetProcessById((int)pid);
                    procName = p.ProcessName;
                }
                catch
                {
                    return true;
                }

                results.Add((h, procName, title));
                return true;
            }, IntPtr.Zero);
        }
        catch
        {
        }
        return results;
    }

    public static void BringWindowToFront(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            const int SW_RESTORE = 9;
            const byte VK_MENU = 0x12;
            const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
            const uint KEYEVENTF_KEYUP = 0x0002;

            if (IsIconic(hwnd))
            {
                ShowWindow(hwnd, SW_RESTORE);
            }

            // Simulate benign Alt key tap so Windows foreground lock permits immediate window activation without taskbar blinking
            keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
            keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
            SetForegroundWindow(hwnd);
        }
        catch
        {
        }
    }

    public static (bool Success, bool IsTopmost, string Title) ToggleWindowTopmost(IntPtr targetHwnd)
    {
        if (!IsExternalAppWindow(targetHwnd))
            return (false, false, "");

        int ex = GetWindowLong(targetHwnd, GWL_EXSTYLE);
        bool currentlyTop = (ex & 0x00000008) != 0; // WS_EX_TOPMOST = 0x0008
        bool nextTop = !currentlyTop;

        IntPtr insertAfter = nextTop ? new IntPtr(-1) : new IntPtr(-2); // HWND_TOPMOST = -1, HWND_NOTOPMOST = -2
        bool ok = SetWindowPos(targetHwnd, insertAfter, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        string title = GetWindowTitle(targetHwnd);
        if (string.IsNullOrWhiteSpace(title)) title = "Pencere";
        return (ok, nextTop, title);
    }

    public static string? GetIconBase64(string path, bool isDirectory = false)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;

        string ext = Path.GetExtension(path).ToLowerInvariant();
        string cacheKey = isDirectory
            ? "__DIR__"
            : (ext is ".exe" or ".lnk" or ".ico" or ".url" or ".appref-ms" or "" ? path : $"__EXT__{ext}");

        if (IconCache.TryGetValue(cacheKey, out var cached))
            return cached;

        // If it's a .url shortcut (e.g. Steam / Epic / Web shortcut), check IconFile= inside it first
        if (!isDirectory && ext == ".url" && File.Exists(path))
        {
            string? urlIconPath = TryReadIniValue(path, "IconFile");
            if (!string.IsNullOrWhiteSpace(urlIconPath) && File.Exists(urlIconPath))
            {
                string? fromIconFile = ExtractIconFromPathInternal(urlIconPath, false);
                if (!string.IsNullOrEmpty(fromIconFile))
                {
                    IconCache[cacheKey] = fromIconFile;
                    return fromIconFile;
                }
            }
        }

        string? result = ExtractIconFromPathInternal(path, isDirectory);
        IconCache[cacheKey] = result;
        return result;
    }

    public static string? TryReadIniValue(string filePath, string key)
    {
        try
        {
            foreach (var rawLine in File.ReadLines(filePath))
            {
                string line = rawLine.Trim();
                if (line.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                {
                    return line[(key.Length + 1)..].Trim().Trim('"');
                }
            }
        }
        catch
        {
        }
        return null;
    }

    private static string? ExtractIconFromPathInternal(string path, bool isDirectory)
    {
        string ext = isDirectory ? "" : Path.GetExtension(path).ToLowerInvariant();

        // 1) For .lnk shortcuts: resolve custom IconLocation or TargetPath for crisp 128x128 icon without shortcut arrow box
        if (!isDirectory && ext == ".lnk" && File.Exists(path))
        {
            var (lnkIconFile, lnkIconIdx, lnkTarget) = ResolveShortcutTargets(path);
            if (!string.IsNullOrWhiteSpace(lnkIconFile) && File.Exists(lnkIconFile))
            {
                string? hi = TryExtractHighResIcon(lnkIconFile, lnkIconIdx);
                if (!string.IsNullOrEmpty(hi)) return hi;
            }
            if (!string.IsNullOrWhiteSpace(lnkTarget) && File.Exists(lnkTarget))
            {
                string? hi = TryExtractHighResIcon(lnkTarget, 0);
                if (!string.IsNullOrEmpty(hi)) return hi;
            }
        }

        // 2) For .exe / .ico / .dll: extract crisp 128x128 high-DPI icon directly
        if (!isDirectory && ext is ".exe" or ".ico" or ".dll" && File.Exists(path))
        {
            string? hi = TryExtractHighResIcon(path, 0);
            if (!string.IsNullOrEmpty(hi)) return hi;
        }

        // 3) Fallback to Windows Shell icon (folders, documents, special UWP shortcuts)
        try
        {
            var shfi = new SHFILEINFO();
            uint flags = SHGFI_ICON | SHGFI_LARGEICON;
            uint attrs = isDirectory ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL;

            bool exists = isDirectory ? Directory.Exists(path) : File.Exists(path);
            if (!exists)
                flags |= SHGFI_USEFILEATTRIBUTES;

            IntPtr res = SHGetFileInfo(path, attrs, ref shfi, (uint)Marshal.SizeOf(shfi), flags);
            if (res != IntPtr.Zero && shfi.hIcon != IntPtr.Zero)
            {
                try
                {
                    using var icon = Icon.FromHandle(shfi.hIcon);
                    using var bmp = icon.ToBitmap();
                    using var ms = new MemoryStream();
                    bmp.Save(ms, ImageFormat.Png);
                    return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                }
                finally
                {
                    DestroyIcon(shfi.hIcon);
                }
            }
        }
        catch
        {
        }

        try
        {
            if (File.Exists(path))
            {
                using var icon = Icon.ExtractAssociatedIcon(path);
                if (icon != null)
                {
                    using var bmp = icon.ToBitmap();
                    using var ms = new MemoryStream();
                    bmp.Save(ms, ImageFormat.Png);
                    return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                }
            }
        }
        catch
        {
        }

        return null;
    }

    private static string? TryExtractHighResIcon(string filePath, int iconIndex)
    {
        try
        {
            IntPtr[] hIcons = new IntPtr[1];
            uint[] ids = new uint[1];
            uint count = PrivateExtractIconsW(filePath, iconIndex, 128, 128, hIcons, ids, 1, 0);
            if (count > 0 && hIcons[0] != IntPtr.Zero)
            {
                try
                {
                    using var ico = Icon.FromHandle(hIcons[0]);
                    using var bmp = ico.ToBitmap();
                    using var ms = new MemoryStream();
                    bmp.Save(ms, ImageFormat.Png);
                    return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                }
                finally
                {
                    DestroyIcon(hIcons[0]);
                }
            }
        }
        catch
        {
        }
        return null;
    }

    private static (string? IconFile, int IconIndex, string? TargetPath) ResolveShortcutTargets(string lnkPath)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return (null, 0, null);
            object? shell = Activator.CreateInstance(shellType);
            if (shell == null) return (null, 0, null);

            object? shortcut = shellType.InvokeMember(
                "CreateShortcut",
                System.Reflection.BindingFlags.InvokeMethod,
                null,
                shell,
                new object[] { lnkPath });

            if (shortcut == null) return (null, 0, null);
            var scType = shortcut.GetType();

            string? targetPath = scType.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;
            string? iconLoc = scType.InvokeMember("IconLocation", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;

            string? iconFile = null;
            int iconIdx = 0;
            if (!string.IsNullOrWhiteSpace(iconLoc))
            {
                int comma = iconLoc.LastIndexOf(',');
                if (comma >= 0)
                {
                    iconFile = Environment.ExpandEnvironmentVariables(iconLoc[..comma].Trim().Trim('"'));
                    _ = int.TryParse(iconLoc[(comma + 1)..].Trim(), out iconIdx);
                }
                else
                {
                    iconFile = Environment.ExpandEnvironmentVariables(iconLoc.Trim().Trim('"'));
                }
            }

            if (!string.IsNullOrWhiteSpace(targetPath))
                targetPath = Environment.ExpandEnvironmentVariables(targetPath.Trim().Trim('"'));

            return (iconFile, iconIdx, targetPath);
        }
        catch
        {
            return (null, 0, null);
        }
    }
}
