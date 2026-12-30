using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Centik.Models;
using Windows.Foundation;
using Windows.Storage.Streams;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Centik.Services;

public class WindowsNotificationService : IDisposable
{
    private const uint EVENT_OBJECT_CREATE = 0x8000;
    private const uint EVENT_OBJECT_SHOW = 0x8002;
    private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const uint LWA_ALPHA = 0x00000002;

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    [StructLayout(LayoutKind.Sequential)]
    private struct WNF_STATE_NAME
    {
        public uint Data0;
        public uint Data1;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtUpdateWnfStateData(
        ref WNF_STATE_NAME StateName,
        byte[] Buffer,
        uint Length,
        IntPtr TypeId,
        IntPtr ExplicitScope,
        uint MatchingChangeStamp,
        uint CheckStamp);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr hWndChildAfter, string? className, string? windowTitle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint crKey, out byte bAlpha, out uint dwFlags);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

    private static WNF_STATE_NAME WnfQuietHoursProfile = new()
    {
        Data0 = 0xA3BF1C75,
        Data1 = 0x0D83063E
    };

    private static readonly HashSet<IntPtr> CloakedToastHwnds = new();
    private static readonly object CloakLock = new();

    private readonly WinEventDelegate _winEventCallback;
    private IntPtr _hookCreateShow;
    private IntPtr _hookLocation;

    private UserNotificationListener? _listener;
    private bool _accessAllowed;
    private bool _seededInitial;
    private readonly HashSet<uint> _seenIds = new();
    private readonly List<NotchNotificationDto> _capturedHistory = new();
    private readonly ConcurrentDictionary<string, string?> _appLogoCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _pollLock = new(1, 1);

    public event Action<NotchNotificationDto>? NotificationCaptured;

    private bool _suppressBottomRightPopups = true;
    public bool SuppressBottomRightPopups
    {
        get => _suppressBottomRightPopups;
        set
        {
            _suppressBottomRightPopups = value;
            UpdateHookAndCloakState();
        }
    }

    private bool _enabled = true;
    public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            UpdateHookAndCloakState();
        }
    }

    public WindowsNotificationService()
    {
        _winEventCallback = OnWinEventProc;
        // Make sure any previous WNF DND test value is cleared back to normal (0) so taskbar icon stays normal
        ResetWnfQuietHoursToNormal();
        UpdateHookAndCloakState();
    }

    private static void ResetWnfQuietHoursToNormal()
    {
        try
        {
            var st = WnfQuietHoursProfile;
            NtUpdateWnfStateData(ref st, BitConverter.GetBytes(0), 4, IntPtr.Zero, IntPtr.Zero, 0, 0);
        }
        catch
        {
        }
    }

    private void UpdateHookAndCloakState()
    {
        bool shouldCloak = _enabled && _suppressBottomRightPopups;
        ApplyOsBannerSuppression(shouldCloak);

        if (shouldCloak)
        {
            if (_hookCreateShow == IntPtr.Zero)
            {
                _hookCreateShow = SetWinEventHook(
                    EVENT_OBJECT_CREATE,
                    EVENT_OBJECT_SHOW,
                    IntPtr.Zero,
                    _winEventCallback,
                    0,
                    0,
                    WINEVENT_OUTOFCONTEXT);
            }
            if (_hookLocation == IntPtr.Zero)
            {
                _hookLocation = SetWinEventHook(
                    EVENT_OBJECT_LOCATIONCHANGE,
                    EVENT_OBJECT_LOCATIONCHANGE,
                    IntPtr.Zero,
                    _winEventCallback,
                    0,
                    0,
                    WINEVENT_OUTOFCONTEXT);
            }
            CloakAllShellToastWindows();
        }
        else
        {
            UnhookAll();
            UncloakAllShellToastWindows();
        }
    }

    private void UnhookAll()
    {
        if (_hookCreateShow != IntPtr.Zero)
        {
            UnhookWinEvent(_hookCreateShow);
            _hookCreateShow = IntPtr.Zero;
        }
        if (_hookLocation != IntPtr.Zero)
        {
            UnhookWinEvent(_hookLocation);
            _hookLocation = IntPtr.Zero;
        }
    }

    private void OnWinEventProc(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (idObject != 0 || hwnd == IntPtr.Zero || !_enabled || !_suppressBottomRightPopups)
            return;

        if (IsShellToastBannerWindow(hwnd))
        {
            CloakToastHwnd(hwnd);
            // Trigger immediate notification capture into Notch right as Windows tries to show the toast!
            _ = PollNotificationsAsync(isInitialSeed: false);
        }
    }

    private static bool IsShellToastBannerWindow(IntPtr hwnd)
    {
        var clsSb = new StringBuilder(64);
        if (GetClassName(hwnd, clsSb, 64) <= 0) return false;
        string cls = clsSb.ToString();
        if (!string.Equals(cls, "Windows.UI.Core.CoreWindow", StringComparison.Ordinal))
            return false;

        var titleSb = new StringBuilder(96);
        if (GetWindowText(hwnd, titleSb, 96) <= 0) return false;
        string title = titleSb.ToString();

        // Localized Windows 10/11 ShellExperienceHost toast host CoreWindow titles
        return string.Equals(title, "Yeni bildirim", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(title, "New notification", StringComparison.OrdinalIgnoreCase) ||
               title.Contains("Yeni bildirim", StringComparison.OrdinalIgnoreCase) ||
               title.Contains("New notification", StringComparison.OrdinalIgnoreCase);
    }

    private static void CloakToastHwnd(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            bool alreadyLayered = (ex & (WS_EX_LAYERED | WS_EX_TRANSPARENT)) == (WS_EX_LAYERED | WS_EX_TRANSPARENT);
            if (alreadyLayered &&
                GetLayeredWindowAttributes(hwnd, out _, out byte curAlpha, out uint curFlags) &&
                (curFlags & LWA_ALPHA) != 0 &&
                curAlpha == 0)
            {
                return;
            }

            if (!alreadyLayered)
            {
                SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_LAYERED | WS_EX_TRANSPARENT);
            }

            // Alpha = 0 + 0x0 Empty Region -> DWM composites zero pixels (0.000ms corner flash!) and passes mouse clicks through
            SetLayeredWindowAttributes(hwnd, 0, 0, LWA_ALPHA);
            IntPtr emptyRgn = CreateRectRgn(0, 0, 0, 0);
            if (emptyRgn != IntPtr.Zero && SetWindowRgn(hwnd, emptyRgn, true) == 0)
            {
                DeleteObject(emptyRgn);
            }

            lock (CloakLock)
            {
                CloakedToastHwnds.Add(hwnd);
            }
        }
        catch
        {
        }
    }

    public static void CloakAllShellToastWindows()
    {
        try
        {
            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero)
            {
                if (IsShellToastBannerWindow(h))
                {
                    CloakToastHwnd(h);
                }
            }
        }
        catch
        {
        }
    }

    public static void UncloakAllShellToastWindows()
    {
        try
        {
            List<IntPtr> targets;
            lock (CloakLock)
            {
                targets = CloakedToastHwnds.ToList();
                CloakedToastHwnds.Clear();
            }

            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero)
            {
                if (IsShellToastBannerWindow(h) && !targets.Contains(h))
                    targets.Add(h);
            }

            foreach (var hwnd in targets)
            {
                if (hwnd == IntPtr.Zero) continue;
                try
                {
                    SetWindowRgn(hwnd, IntPtr.Zero, true);
                    SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);
                    int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                    SetWindowLong(hwnd, GWL_EXSTYLE, ex & ~(WS_EX_LAYERED | WS_EX_TRANSPARENT));
                }
                catch { }
            }
        }
        catch
        {
        }
    }

    public static void ApplyOsBannerSuppression(bool suppressBanners)
    {
        ResetWnfQuietHoursToNormal();

        if (suppressBanners)
            CloakAllShellToastWindows();
        else
            UncloakAllShellToastWindows();

        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings", true);
            if (key != null)
            {
                // Keep toast pipeline enabled (=1) so UserNotificationListener always receives toasts immediately,
                // while our zero-alpha CoreWindow cloak hides the bottom-right popup with 0ms flash!
                key.SetValue("NOC_GLOBAL_SETTING_TOASTS_ENABLED", 1, Microsoft.Win32.RegistryValueKind.DWord);
                key.SetValue("NOC_GLOBAL_SETTING_SOUND_ENABLED", suppressBanners ? 0 : 1, Microsoft.Win32.RegistryValueKind.DWord);
            }
        }
        catch
        {
        }
    }

    public async Task InitializeAsync()
    {
        try
        {
            _listener = UserNotificationListener.Current;
            var status = _listener.GetAccessStatus();
            if (status != UserNotificationListenerAccessStatus.Allowed)
            {
                status = await _listener.RequestAccessAsync();
            }
            _accessAllowed = status == UserNotificationListenerAccessStatus.Allowed;
            if (!_accessAllowed) return;

            await PollNotificationsAsync(isInitialSeed: true);

            try
            {
                _listener.NotificationChanged += async (_, args) =>
                {
                    if (args.ChangeKind == UserNotificationChangedKind.Added)
                    {
                        await PollNotificationsAsync(isInitialSeed: false);
                    }
                };
            }
            catch
            {
            }
        }
        catch
        {
            _accessAllowed = false;
        }
    }

    public async Task PollNotificationsAsync(bool isInitialSeed = false)
    {
        if (Enabled && SuppressBottomRightPopups && !isInitialSeed)
        {
            CloakAllShellToastWindows();
        }

        if (!_accessAllowed || _listener == null || (!Enabled && !isInitialSeed))
            return;

        if (!await _pollLock.WaitAsync(80))
            return;

        try
        {
            var toasts = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
            if (toasts == null) return;

            foreach (var n in toasts)
            {
                uint id = n.Id;
                bool isNew;
                lock (_seenIds)
                {
                    isNew = _seenIds.Add(id);
                }

                if (!isNew) continue;

                var dto = await ExtractDtoAsync(n);
                if (dto == null) continue;

                lock (_capturedHistory)
                {
                    _capturedHistory.Insert(0, dto);
                    if (_capturedHistory.Count > 35)
                        _capturedHistory.RemoveRange(35, _capturedHistory.Count - 35);
                }

                if (!isInitialSeed && _seededInitial && Enabled)
                {
                    if (SuppressBottomRightPopups)
                    {
                        try { _listener.RemoveNotification(id); } catch { }
                    }
                    NotificationCaptured?.Invoke(dto);
                }
            }

            if (isInitialSeed)
                _seededInitial = true;
        }
        catch
        {
        }
        finally
        {
            _pollLock.Release();
        }
    }

    public List<NotchNotificationDto> GetHistory()
    {
        lock (_capturedHistory)
        {
            return _capturedHistory.ToList();
        }
    }

    public void ClearHistory()
    {
        lock (_capturedHistory)
        {
            _capturedHistory.Clear();
        }
        try
        {
            if (_accessAllowed && _listener != null && SuppressBottomRightPopups)
                _listener.ClearNotifications();
        }
        catch
        {
        }
    }

    private async Task<NotchNotificationDto?> ExtractDtoAsync(UserNotification n)
    {
        try
        {
            string appName = "Windows";
            string aumid = "";
            string? iconB64 = null;

            try
            {
                aumid = n.AppInfo?.AppUserModelId ?? "";
                appName = n.AppInfo?.DisplayInfo?.DisplayName ?? "Bildirim";
                if (!string.IsNullOrWhiteSpace(appName))
                {
                    if (!_appLogoCache.TryGetValue(appName, out iconB64))
                    {
                        var logoStreamRef = n.AppInfo?.DisplayInfo?.GetLogo(new Windows.Foundation.Size(64, 64));
                        if (logoStreamRef != null)
                        {
                            using IRandomAccessStreamWithContentType stream = await logoStreamRef.OpenReadAsync();
                            using var netStream = stream.AsStreamForRead();
                            using var ms = new MemoryStream();
                            await netStream.CopyToAsync(ms);
                            if (ms.Length > 0)
                            {
                                iconB64 = "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                                _appLogoCache[appName] = iconB64;
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            var binding = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
            if (binding == null) return null;

            var texts = binding.GetTextElements()
                .Select(t => (t.Text ?? "").Trim())
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .ToList();

            if (texts.Count == 0) return null;

            string title = texts[0];
            string body = texts.Count > 1 ? string.Join(" — ", texts.Skip(1)) : "";

            return new NotchNotificationDto
            {
                Id = n.Id,
                AppName = appName,
                AppUserModelId = aumid,
                Title = title,
                Body = body,
                TimeText = n.CreationTime.ToLocalTime().ToString("HH:mm"),
                IconBase64 = iconB64
            };
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        UnhookAll();
        ApplyOsBannerSuppression(false);
    }
}
