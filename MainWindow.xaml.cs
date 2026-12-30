using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Centik.Models;
using Centik.Services;
using Microsoft.Web.WebView2.Core;

namespace Centik;

public partial class MainWindow : Window
{
    private const int HOTKEY_ID_SEARCH = 9001;
    private const int HOTKEY_ID_GEMINI = 9002;
    private const int HOTKEY_ID_TOPMOST = 9003;
    private const int HOTKEY_ID_OCR = 9004;
    private const int HOTKEY_ID_SCREENREC = 9005;
    private const int HOTKEY_ID_PIPNOTE = 9006;
    private const int HOTKEY_ID_VAULT = 9007;
    private const uint VK_G = 0x47;
    private const uint VK_R = 0x52;
    private const uint VK_N = 0x4E;
    private const uint VK_K = 0x4B;
    private const int WM_CLIPBOARDUPDATE = 0x031D;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private IntPtr _hwnd;
    private IntPtr _wv2BackingHwnd;
    private uint _wv2BrowserPid;
    private bool _webReady;
    private bool _isExpanded;
    private bool _isPinned;
    private bool _hotkeyOpen;
    private bool _geminiHoldOpen;
    private bool _alarmHoldOpen;
    private bool _popupCardOpen;
    private DateTime _suppressAutoExpandUntilUtc = DateTime.MinValue;
    private bool _isResizing;
    private bool _mousePressedInside;
    private bool _modalOpen;
    private bool _oleDragging;
    private GeminiWebWindow? _geminiWindow;
    private SettingsWindow? _settingsWindow;
    private CoreWebView2Environment? _webViewEnv;
    private string _activeWebTab = "overview";
    private string _lastDragZone = "";
    private DateTime? _outsideSince;
    private DateTime _hotkeyOpenedAt = DateTime.MinValue;
    private DateTime _lastDeviceAlertUtc = DateTime.MinValue;
    private string _lastClipboardText = "";
    private bool? _lastCapsLock;
    private bool? _lastChargingState;
    private bool _hiddenForFullscreen;
    private IntPtr _lastExternalHwnd;

    // Current interactive bounds of the notch in DIPs (matching CSS getBoundingClientRect)
    private Rect _compactRect = new((860 - 300) / 2.0, 0, 300, 42);
    private Rect _expandedRect = new((860 - 700) / 2.0, 0, 700, 410);
    private Rect _currentReportedRect = new((860 - 300) / 2.0, 0, 300, 42);

    private readonly ConfigService _configService;
    private readonly AudioBrightnessService _audioBrightness;
    private readonly SystemMonitorService _sysMonitor;
    private readonly MediaService _mediaService;
    private readonly SearchService _searchService;
    private readonly GeminiApiService _geminiApiService;
    private readonly AppAudioMixerService _appAudioMixer;
    private readonly SystemMaintenanceService _maintenanceService;
    private readonly VoiceNoteService _voiceNoteService;
    private readonly WindowsNotificationService _winNotifService;
    private readonly ProcessHunterService _processHunter;
    private readonly AudioSpectrumService _spectrumService;
    private readonly ScreenTimeService _screenTimeService;
    private readonly LocalShareServer _shareServer;
    private readonly BluetoothService _bluetoothService;
    private readonly WidgetDataService _widgetDataService;
    private readonly List<FloatingPipWindow> _pipWindows = new();
    private string _pendingSettingsSection = "";
    private int _highLoadStreak;
    private DateTime _lastHighLoadAlertUtc = DateTime.MinValue;
    private string _lastAutoNightTriggeredDate = "";
    private DateTime _lastAutoLockUtc = DateTime.MinValue;
    private bool _spectrumWasActive;
    private int _fastNotifPollCounter;
    private int _btPollCounter;

    private readonly DispatcherTimer _hitTimer;
    private readonly DispatcherTimer _telemetryTimer;
    private readonly DispatcherTimer _spectrumTimer;
    private System.Windows.Forms.NotifyIcon? _trayIcon;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public MainWindow()
    {
        InitializeComponent();

        _configService = new ConfigService();
        _audioBrightness = new AudioBrightnessService();
        _sysMonitor = new SystemMonitorService(_audioBrightness);
        _mediaService = new MediaService();
        _searchService = new SearchService();
        _geminiApiService = new GeminiApiService();
        _appAudioMixer = new AppAudioMixerService();
        _maintenanceService = new SystemMaintenanceService();
        _voiceNoteService = new VoiceNoteService();
        _winNotifService = new WindowsNotificationService();
        _processHunter = new ProcessHunterService();
        _spectrumService = new AudioSpectrumService();
        _screenTimeService = new ScreenTimeService();
        _shareServer = new LocalShareServer();
        _bluetoothService = new BluetoothService();
        _widgetDataService = new WidgetDataService();

        EnsureDefaultHotkeys();
        EnsureWidgetDefaults();

        _bluetoothService.DeviceConnectionChanged += (dev, connected) =>
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (!_hiddenForFullscreen && _configService.Config.Settings.EnableBluetoothCapsule)
                {
                    if (!_isExpanded)
                    {
                        _popupCardOpen = true;
                    }
                    SendToWeb("btDeviceConnectionEvent", new
                    {
                        device = dev,
                        connected
                    });
                }
            });
        };

        _shareServer.FileReceivedFromPhone += (fileName, fullPath) =>
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (_configService.AddShelfFile(fullPath) != null)
                {
                    SendToWeb("shelfUpdated", _configService.Config.ShelfFiles);
                }
                SendToWeb("phoneFileReceived", new { fileName, fullPath });
                var sample = new NotchNotificationDto
                {
                    Id = (uint)Random.Shared.Next(100000, 999999),
                    AppName = "Wi-Fi Telefon Aktarımı",
                    TargetPath = fullPath,
                    Title = $"Telefondan Dosya Geldi: {fileName}",
                    Body = "Klasörde göstermek için bildirime tıklayın.",
                    TimeText = DateTime.Now.ToString("HH:mm")
                };
                if (!_isExpanded && _configService.Config.Settings.EnableWinNotifications)
                {
                    _popupCardOpen = true;
                }
                SendToWeb("winNotificationCaptured", new
                {
                    notification = sample,
                    history = _winNotifService.GetHistory()
                });
            });
        };

        SyncNotifServiceSettings();
        _winNotifService.NotificationCaptured += dto =>
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (!_hiddenForFullscreen)
                {
                    if (!_isExpanded && _configService.Config.Settings.EnableWinNotifications)
                    {
                        _popupCardOpen = true;
                    }
                    SendToWeb("winNotificationCaptured", new
                    {
                        notification = dto,
                        history = _winNotifService.GetHistory()
                    });
                }
            });
        };

        _hitTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(22)
        };
        _hitTimer.Tick += OnHitTestTick;

        _telemetryTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1000)
        };
        _telemetryTimer.Tick += OnTelemetryTick;

        _spectrumTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(55)
        };
        _spectrumTimer.Tick += OnSpectrumTick;

        SourceInitialized += OnSourceInitialized;
        Loaded += OnWindowLoaded;
        Closed += OnWindowClosed;

        PreviewDragEnter += OnWindowPreviewDragOver;
        PreviewDragOver += OnWindowPreviewDragOver;
        PreviewDragLeave += OnWindowPreviewDragLeave;
        PreviewDrop += OnWindowPreviewDrop;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        var src = HwndSource.FromHwnd(_hwnd);
        src?.AddHook(WndProc);

        NativeMethods.SetClickThrough(_hwnd, true);
        ApplyRegisteredHotkeys();
        AddClipboardFormatListener(_hwnd);

        PositionOnSelectedMonitor();
    }

    private static List<HotkeyBindingDto> BuildDefaultHotkeys() => new()
    {
        new HotkeyBindingDto { ActionId = "search", Label = "Hızlı Windows Arama", Modifiers = NativeMethods.MOD_ALT, VirtualKey = NativeMethods.VK_SPACE, DisplayText = "Alt + Space" },
        new HotkeyBindingDto { ActionId = "gemini", Label = "Gemini Yapay Zeka", Modifiers = NativeMethods.MOD_ALT, VirtualKey = VK_G, DisplayText = "Alt + G" },
        new HotkeyBindingDto { ActionId = "topmost", Label = "Aktif Pencereyi Üstte Tut", Modifiers = NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, VirtualKey = NativeMethods.VK_T, DisplayText = "Ctrl + Alt + T" },
        new HotkeyBindingDto { ActionId = "ocr", Label = "Ekrandan Yazı Al (OCR)", Modifiers = NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, VirtualKey = NativeMethods.VK_O, DisplayText = "Ctrl + Alt + O" },
        new HotkeyBindingDto { ActionId = "screenrec", Label = "Ekran Video Kaydı Başlat/Durdur", Modifiers = NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, VirtualKey = VK_R, DisplayText = "Ctrl + Alt + R" },
        new HotkeyBindingDto { ActionId = "pipnote", Label = "Masaüstüne Yüzen Not (PiP) Bırak", Modifiers = NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, VirtualKey = VK_N, DisplayText = "Ctrl + Alt + N" },
        new HotkeyBindingDto { ActionId = "vault", Label = "Şifreli Gizli Kasa & Şablonlar", Modifiers = NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, VirtualKey = VK_K, DisplayText = "Ctrl + Alt + K" }
    };

    private void EnsureDefaultHotkeys()
    {
        var defaults = BuildDefaultHotkeys();
        var list = _configService.Config.Settings.Hotkeys ?? new List<HotkeyBindingDto>();
        bool changed = false;

        foreach (var def in defaults)
        {
            var existing = list.FirstOrDefault(x => x.ActionId == def.ActionId);
            if (existing == null)
            {
                list.Add(def);
                changed = true;
            }
            else if (string.IsNullOrWhiteSpace(existing.Label))
            {
                existing.Label = def.Label;
                changed = true;
            }
        }

        _configService.Config.Settings.Hotkeys = list;
        if (changed) _configService.Save();
    }

    private static readonly string[] AllWidgetIds =
    {
        "control", "market", "forecast", "quickai", "agenda", "news", "sports", "wellness"
    };

    private void EnsureWidgetDefaults()
    {
        var s = _configService.Config.Settings;
        s.WidgetOrder ??= new List<string>();
        bool changed = false;

        foreach (string wid in AllWidgetIds)
        {
            if (!s.WidgetOrder.Contains(wid))
            {
                s.WidgetOrder.Add(wid);
                changed = true;
            }
        }
        s.WidgetOrder.RemoveAll(w => !AllWidgetIds.Contains(w));

        if (string.IsNullOrWhiteSpace(s.WidgetNewsCategory)) { s.WidgetNewsCategory = "tech"; changed = true; }
        if (string.IsNullOrWhiteSpace(s.WidgetSportsTeam)) { s.WidgetSportsTeam = "Tümü"; changed = true; }
        if (s.WidgetWaterGoal <= 0) { s.WidgetWaterGoal = 8; changed = true; }

        string todayIso = DateTime.Today.ToString("yyyy-MM-dd");
        if (_configService.Config.WaterDateIso != todayIso)
        {
            _configService.Config.WaterDateIso = todayIso;
            _configService.Config.WaterCountToday = 0;
            changed = true;
        }

        if (changed) _configService.Save();
    }

    private static int GetHotkeyNumericId(string actionId) => actionId switch
    {
        "search" => HOTKEY_ID_SEARCH,
        "gemini" => HOTKEY_ID_GEMINI,
        "topmost" => HOTKEY_ID_TOPMOST,
        "ocr" => HOTKEY_ID_OCR,
        "screenrec" => HOTKEY_ID_SCREENREC,
        "pipnote" => HOTKEY_ID_PIPNOTE,
        "vault" => HOTKEY_ID_VAULT,
        _ => 0
    };

    private bool ApplyRegisteredHotkeys(string? checkActionId = null)
    {
        if (_hwnd == IntPtr.Zero) return true;

        int[] allIds = { HOTKEY_ID_SEARCH, HOTKEY_ID_GEMINI, HOTKEY_ID_TOPMOST, HOTKEY_ID_OCR, HOTKEY_ID_SCREENREC, HOTKEY_ID_PIPNOTE, HOTKEY_ID_VAULT };
        foreach (int id in allIds)
        {
            NativeMethods.UnregisterHotKey(_hwnd, id);
        }

        bool checkSuccess = true;
        foreach (var hk in _configService.Config.Settings.Hotkeys)
        {
            int numId = GetHotkeyNumericId(hk.ActionId);
            if (numId == 0 || hk.VirtualKey == 0) continue;

            bool ok = NativeMethods.RegisterHotKey(_hwnd, numId, hk.Modifiers | NativeMethods.MOD_NOREPEAT, hk.VirtualKey);
            if (hk.ActionId == checkActionId)
                checkSuccess = ok;
        }
        return checkSuccess;
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        SetupTrayIcon();
        _searchService.StartBackgroundIndex();
        await _mediaService.InitializeAsync();
        await _winNotifService.InitializeAsync();
        _ = _bluetoothService.QueryPairedDevicesAsync();
        await InitializeWebViewAsync();

        // Pre-warm Gemini browser in background so opening the Gemini tab is instantaneous
        _ = GetOrCreateGeminiWindow().EnsureInitializedAsync(_configService.Config.Settings.GeminiWebZoom);

        _hitTimer.Start();
        _telemetryTimer.Start();
        _spectrumTimer.Start();

        if (Environment.GetCommandLineArgs().Any(a => string.Equals(a, "--open-settings", StringComparison.OrdinalIgnoreCase)))
        {
            await OpenSettingsWindowAsync();
        }
    }

    private async void OnSpectrumTick(object? sender, EventArgs e)
    {
        if (!_webReady || _hiddenForFullscreen) return;

        // Fast ~440ms poll for Windows notifications so suppressed banners appear instantaneously in Notch
        _fastNotifPollCounter++;
        if (_fastNotifPollCounter >= 8)
        {
            _fastNotifPollCounter = 0;
            if (_configService.Config.Settings.EnableWinNotifications)
            {
                await _winNotifService.PollNotificationsAsync(isInitialSeed: false);
            }
        }

        if (!_configService.Config.Settings.EnableRealSpectrum)
            return;

        var (left, right, peak, bands) = _spectrumService.SampleSpectrum();
        if (peak > 0.005)
        {
            _spectrumWasActive = true;
            SendToWeb("audioSpectrum", new { left, right, peak, bands });
        }
        else if (_spectrumWasActive)
        {
            _spectrumWasActive = false;
            SendToWeb("audioSpectrum", new { left = 0.0, right = 0.0, peak = 0.0, bands = Array.Empty<double>() });
        }
    }

    private async Task InitializeWebViewAsync()
    {
        string userDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Centik", "WebView2Data");

        _webViewEnv = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
        await WebView.EnsureCoreWebView2Async(_webViewEnv);

        var core = WebView.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = true;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.IsPinchZoomEnabled = false;

        core.PermissionRequested += (_, args) =>
        {
            if (args.PermissionKind == CoreWebView2PermissionKind.Camera ||
                args.PermissionKind == CoreWebView2PermissionKind.Microphone ||
                args.PermissionKind == CoreWebView2PermissionKind.ClipboardRead)
            {
                args.State = CoreWebView2PermissionState.Allow;
            }
        };

        core.WebMessageReceived += OnWebMessageReceived;

        string wwwroot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot");
        if (!Directory.Exists(wwwroot))
        {
            // Fallback to project folder during development if needed
            string devRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            if (Directory.Exists(devRoot)) wwwroot = devRoot;
        }

        core.SetVirtualHostNameToFolderMapping(
            "centik.app",
            wwwroot,
            CoreWebView2HostResourceAccessKind.Allow);

        core.Navigate("https://centik.app/index.html");

        try
        {
            _wv2BrowserPid = core.BrowserProcessId;
        }
        catch
        {
            _wv2BrowserPid = 0;
        }
        EnsureWebViewBackingWindowClickThrough();
    }

    private void EnsureWebViewBackingWindowClickThrough()
    {
        if (_wv2BackingHwnd != IntPtr.Zero && NativeMethods.IsWindow(_wv2BackingHwnd))
        {
            NativeMethods.EnsureOverlayBackingClickThrough(_wv2BackingHwnd);
            return;
        }
        _wv2BackingHwnd = NativeMethods.MakeWebViewCompositionBackingClickThrough(_wv2BrowserPid, "Çentik");
    }

    private void PositionOnSelectedMonitor()
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length == 0) return;

        int idx = Math.Clamp(_configService.Config.Settings.MonitorIndex, 0, screens.Length - 1);
        var scr = screens[idx];

        var dpi = VisualTreeHelper.GetDpi(this);
        double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

        double scrLeftDip = scr.Bounds.Left / scaleX;
        double scrTopDip = scr.Bounds.Top / scaleY;
        double scrWidthDip = scr.Bounds.Width / scaleX;
        double scrWorkHeightDip = scr.WorkingArea.Height / scaleY;

        Width = Math.Max(780, scrWidthDip);
        Height = Math.Clamp(scrWorkHeightDip - 6, 520, 1020);

        Left = scrLeftDip;
        Top = scrTopDip;
        Topmost = true;

        if (!_webReady)
        {
            double initW = 412;
            double initH = 42;
            double initX = Math.Max(0, (Width - initW) / 2.0);
            _compactRect = new Rect(initX, 0, initW, initH);
            _expandedRect = new Rect(Math.Max(0, (Width - 768) / 2.0), 0, 768, 336);
            _currentReportedRect = _compactRect;
            HitBacking.Margin = new Thickness(_compactRect.X, 0, 0, 0);
            HitBacking.Width = _compactRect.Width;
            HitBacking.Height = _compactRect.Height;
        }
        EnsureWebViewBackingWindowClickThrough();
    }

    private void OnHitTestTick(object? sender, EventArgs e)
    {
        if (_wv2BackingHwnd != IntPtr.Zero)
        {
            NativeMethods.EnsureOverlayBackingClickThrough(_wv2BackingHwnd);
        }

        if (_hwnd == IntPtr.Zero || !_webReady || _modalOpen)
            return;

        // Caps Lock live Dynamic Island capsule alert
        bool capsNow = NativeMethods.IsCapsLockOn();
        if (_lastCapsLock == null)
        {
            _lastCapsLock = capsNow;
        }
        else if (_lastCapsLock.Value != capsNow)
        {
            _lastCapsLock = capsNow;
            if (_configService.Config.Settings.CapsuleNotifications && !_hiddenForFullscreen)
            {
                SendToWeb("capsuleAlert", new
                {
                    kind = "caps",
                    title = capsNow ? "CAPS LOCK AÇIK" : "Caps Lock Kapalı",
                    subtitle = "Klavye",
                    active = capsNow
                });
            }
        }

        // Do not intercept top-edge mouse in fullscreen games/videos
        if (_hiddenForFullscreen && !_isExpanded && !_isPinned)
        {
            NativeMethods.SetClickThrough(_hwnd, true);
            return;
        }

        if (!NativeMethods.GetCursorPos(out var pt))
            return;

        System.Windows.Point localDip;
        try
        {
            localDip = PointFromScreen(new System.Windows.Point(pt.X, pt.Y));
        }
        catch
        {
            return;
        }

        // Use exact live DOM rect reported by ResizeObserver & 60fps transition tracker
        Rect checkRect = _currentReportedRect;
        checkRect.Inflate(7, 5);
        checkRect.Y = -4; // Fitts's law top screen edge catch

        bool inside = checkRect.Contains(localDip);
        bool mouseDown = (GetAsyncKeyState(0x01) & 0x8000) != 0;

        if (!mouseDown)
            _mousePressedInside = false;
        else if (inside)
            _mousePressedInside = true;

        // Keep window interactive throughout any drag/resize gesture that started inside the notch!
        if (inside || _isResizing || (_mousePressedInside && mouseDown))
        {
            _outsideSince = null;
            if (_oleDragging && !mouseDown)
            {
                _oleDragging = false;
                _lastDragZone = "";
                SendToWeb("dragState", new { active = false, zone = "", splitMode = false });
            }
            NativeMethods.SetClickThrough(_hwnd, false);

            if (!_isExpanded && inside && !_popupCardOpen && DateTime.UtcNow >= _suppressAutoExpandUntilUtc)
            {
                _isExpanded = true;
                string reason = mouseDown ? "drag" : "hover";
                SendToWeb("stateChange", new { expanded = true, reason, pinned = _isPinned });
            }
        }
        else
        {
            if (!inside)
            {
                _suppressAutoExpandUntilUtc = DateTime.MinValue;
            }
            if (_oleDragging)
            {
                _oleDragging = false;
                _lastDragZone = "";
                SendToWeb("dragState", new { active = false, zone = "", splitMode = false });
            }

            // Outside interactive notch zone -> always pass clicks through to underlying apps!
            NativeMethods.SetClickThrough(_hwnd, true);

            if (_isPinned || _alarmHoldOpen)
                return;

            bool geminiFocused = _geminiWindow is { IsVisible: true, IsActive: true };
            if (geminiFocused)
            {
                _geminiHoldOpen = true;
            }

            if (_hotkeyOpen || (_geminiHoldOpen && _activeWebTab == "gemini"))
            {
                // Keep open for keyboard typing / Google Sign-In until user clicks outside (after 350ms grace)
                if (mouseDown && (DateTime.UtcNow - _hotkeyOpenedAt).TotalMilliseconds > 350)
                {
                    _hotkeyOpen = false;
                    _geminiHoldOpen = false;
                    CollapseNotch();
                }
                return;
            }

            if (_isExpanded && !mouseDown)
            {
                _outsideSince ??= DateTime.UtcNow;
                if ((DateTime.UtcNow - _outsideSince.Value).TotalMilliseconds >= 230)
                {
                    _outsideSince = null;
                    CollapseNotch();
                }
            }
        }
    }

    private void CollapseNotch()
    {
        _isExpanded = false;
        _hotkeyOpen = false;
        _geminiHoldOpen = false;
        _alarmHoldOpen = false;
        _popupCardOpen = false;
        _isResizing = false;
        _geminiWindow?.HideOverlay();
        _currentReportedRect = _compactRect;
        HitBacking.Margin = new Thickness(_compactRect.X, _compactRect.Y, 0, 0);
        HitBacking.Width = _compactRect.Width;
        HitBacking.Height = _compactRect.Height;
        NativeMethods.SetClickThrough(_hwnd, true);
        SendToWeb("stateChange", new { expanded = false, reason = "leave", pinned = _isPinned });
    }

    private void ExpandForGeminiHotkey()
    {
        PositionOnSelectedMonitor();
        _isExpanded = true;
        _hotkeyOpen = true;
        _geminiHoldOpen = true;
        _hotkeyOpenedAt = DateTime.UtcNow;
        _outsideSince = null;
        _activeWebTab = "gemini";

        NativeMethods.SetForegroundWindow(_hwnd);
        Activate();

        SendToWeb("openGeminiHotkey", new { expanded = true, pinned = _isPinned });
    }

    private void ExpandForSearchHotkey()
    {
        PositionOnSelectedMonitor();
        _isExpanded = true;
        _hotkeyOpen = true;
        _hotkeyOpenedAt = DateTime.UtcNow;
        _outsideSince = null;

        NativeMethods.SetForegroundWindow(_hwnd);
        Activate();
        WebView.Focus();

        SendToWeb("openSearchHotkey", new { expanded = true, pinned = _isPinned });
    }

    private async void OnTelemetryTick(object? sender, EventArgs e)
    {
        EnsureWebViewBackingWindowClickThrough();
        if (!_webReady) return;

        // Track last active external app window for Always-on-Top quick button
        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (NativeMethods.IsExternalAppWindow(fg) && !string.IsNullOrWhiteSpace(NativeMethods.GetWindowTitle(fg)))
        {
            _lastExternalHwnd = fg;
        }

        // Smart Fullscreen Game / Video Auto-Hide
        UpdateFullscreenAutoHide();

        // Daily PC Screen Time & Smart Time/Idle Automation Rules
        var cfgSettings = _configService.Config.Settings;
        if (cfgSettings.EnableScreenTime)
        {
            _screenTimeService.TickSecond();
        }
        CheckSmartAutomationRules(cfgSettings);

        CheckScheduledReminders();

        // Poll Windows notifications so no unpackaged toast is ever missed
        await _winNotifService.PollNotificationsAsync(isInitialSeed: false);

        // Poll paired Bluetooth connection changes every 3 seconds (lightweight AEP query, no inquiry radio scan)
        _btPollCounter++;
        if (_btPollCounter >= 3 && cfgSettings.EnableBluetoothCapsule)
        {
            _btPollCounter = 0;
            _ = _bluetoothService.QueryPairedDevicesAsync();
        }

        var stats = _sysMonitor.GetStats();

        // Process Hunter: detect sustained heavy CPU/RAM load
        if (_configService.Config.Settings.EnableProcessHunter && (stats.CpuPercent >= 92 || stats.RamPercent >= 93))
        {
            _highLoadStreak++;
            if (_highLoadStreak >= 5 && (DateTime.UtcNow - _lastHighLoadAlertUtc).TotalSeconds > 90)
            {
                _highLoadStreak = 0;
                _lastHighLoadAlertUtc = DateTime.UtcNow;
                var heaviest = _processHunter.GetTopHeavyProcesses(1).FirstOrDefault();
                if (heaviest != null && !_hiddenForFullscreen)
                {
                    SendToWeb("capsuleAlert", new
                    {
                        kind = "warn",
                        title = $"Yüksek Yük: {heaviest.Name} ({heaviest.RamMb} MB)",
                        subtitle = $"CPU %{stats.CpuPercent}"
                    });
                }
            }
        }
        else
        {
            _highLoadStreak = 0;
        }

        // Battery charger plug/unplug capsule notification
        if (stats.HasBattery)
        {
            if (_lastChargingState == null)
            {
                _lastChargingState = stats.IsCharging;
            }
            else if (_lastChargingState.Value != stats.IsCharging)
            {
                _lastChargingState = stats.IsCharging;
                if (_configService.Config.Settings.CapsuleNotifications && !_hiddenForFullscreen)
                {
                    SendToWeb("capsuleAlert", new
                    {
                        kind = "power",
                        title = stats.IsCharging ? $"Şarj Bağlandı • %{stats.BatteryPercent}" : $"Pil Modu • %{stats.BatteryPercent}",
                        subtitle = "Güç",
                        active = stats.IsCharging
                    });
                }
            }
        }

        CheckScheduledReminders();

        var media = await _mediaService.GetCurrentStateAsync();

        SendToWeb("telemetry", new
        {
            stats,
            media,
            indexedCount = _searchService.IndexedCount,
            voiceRecording = _voiceNoteService.IsRecording,
            voiceElapsedSec = _voiceNoteService.ElapsedSeconds
        });
    }

    private void UpdateFullscreenAutoHide()
    {
        if (!_configService.Config.Settings.AutoHideFullscreen || _isExpanded || _isPinned || _modalOpen)
        {
            if (_hiddenForFullscreen)
            {
                _hiddenForFullscreen = false;
                Opacity = 1.0;
            }
            return;
        }

        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length == 0) return;
        int idx = Math.Clamp(_configService.Config.Settings.MonitorIndex, 0, screens.Length - 1);
        bool isFs = NativeMethods.IsForegroundFullscreenOnMonitor(screens[idx]);

        if (isFs != _hiddenForFullscreen)
        {
            _hiddenForFullscreen = isFs;
            Opacity = isFs ? 0.0 : 1.0;
            if (isFs)
                NativeMethods.SetClickThrough(_hwnd, true);
        }
    }

    private void CheckSmartAutomationRules(NotchSettings s)
    {
        var now = DateTime.Now;
        string today = now.ToString("yyyy-MM-dd");
        string hhmm = now.ToString("HH:mm");

        // 1) Scheduled Auto-Night Screen Brightness Dimming
        if (s.AutoNightDimEnabled &&
            !string.IsNullOrWhiteSpace(s.AutoNightTimeHHmm) &&
            hhmm == s.AutoNightTimeHHmm &&
            _lastAutoNightTriggeredDate != today)
        {
            _lastAutoNightTriggeredDate = today;
            int targetBr = Math.Clamp(s.AutoNightBrightness, 10, 100);
            _audioBrightness.SetBrightness(targetBr);
            _sysMonitor.NotifyBrightnessChanged(targetBr);
            SendToWeb("capsuleAlert", new
            {
                kind = "power",
                title = $"Gece Göz Koruması • Parlaklık %{targetBr}",
                subtitle = "Otomasyon",
                active = true
            });
        }

        // 2) Auto-Lock Workstation after X minutes of user inactivity
        if (s.AutoLockIdleMinutes > 0)
        {
            int idleSec = _screenTimeService.GetIdleSeconds();
            if (idleSec >= s.AutoLockIdleMinutes * 60 &&
                (DateTime.UtcNow - _lastAutoLockUtc).TotalSeconds > Math.Max(60, s.AutoLockIdleMinutes * 60))
            {
                _lastAutoLockUtc = DateTime.UtcNow;
                NativeMethods.LockWorkStation();
            }
        }
    }

    private void CheckScheduledReminders()
    {
        var now = DateTime.Now;
        string hhmm = now.ToString("HH:mm");
        string today = now.ToString("yyyy-MM-dd");
        bool changed = false;

        foreach (var rem in _configService.Config.Reminders)
        {
            if (!rem.Enabled) continue;
            if (rem.TimeHHmm == hhmm && rem.LastTriggeredDate != today)
            {
                rem.LastTriggeredDate = today;
                changed = true;
                SendToWeb("reminderTriggered", new { id = rem.Id, text = rem.Text, time = rem.TimeHHmm });
            }
        }

        foreach (var ev in _configService.Config.CalendarEvents)
        {
            if (!ev.HasAlarm || ev.Triggered) continue;
            if (ev.DateIso == today && string.CompareOrdinal(hhmm, ev.TimeHHmm) >= 0)
            {
                ev.Triggered = true;
                changed = true;

                _hiddenForFullscreen = false;
                Opacity = 1.0;
                _isExpanded = true;
                _alarmHoldOpen = true;
                _geminiWindow?.HideOverlay();

                SendToWeb("stateChange", new { expanded = true, reason = "alarm", pinned = _isPinned });
                SendToWeb("calendarAlarmTriggered", ev);
            }
        }

        if (changed)
        {
            _configService.Save();
            SendToWeb("calendarEventsUpdated", _configService.Config.CalendarEvents);
        }
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            string cmd = root.TryGetProperty("cmd", out var cmdProp) ? (cmdProp.GetString() ?? "") : "";

            switch (cmd)
            {
                case "ready":
                    _webReady = true;
                    _wv2BackingHwnd = NativeMethods.MakeWebViewCompositionBackingClickThrough(_wv2BrowserPid, "Çentik");
                    SendInitialState();
                    OnTelemetryTick(this, EventArgs.Empty);
                    if (_configService.Config.Settings.AutoWeatherLocation)
                    {
                        _ = AutoDetectAndSaveWeatherLocationAsync(silent: true);
                    }
                    break;

                case "autoDetectWeatherLocation":
                    await AutoDetectAndSaveWeatherLocationAsync(silent: false);
                    break;

                case "updateBounds":
                {
                    double x = root.GetProperty("x").GetDouble();
                    double y = root.GetProperty("y").GetDouble();
                    double w = root.GetProperty("width").GetDouble();
                    double h = root.GetProperty("height").GetDouble();
                    bool exp = root.GetProperty("expanded").GetBoolean();
                    double maxW = Math.Max(460, Math.Min(Width, 980));
                    double maxH = (!exp && !_isExpanded && !_popupCardOpen && !_alarmHoldOpen) ? 110 : Math.Max(220, Height);
                    var rect = new Rect(
                        Math.Clamp(x, 0, Math.Max(0, Width - 80)),
                        Math.Clamp(y, 0, Math.Max(0, Height - 26)),
                        Math.Clamp(w, 80, maxW),
                        Math.Clamp(h, 26, maxH));
                    _currentReportedRect = rect;
                    if (exp) _expandedRect = rect;
                    else if (!_popupCardOpen) _compactRect = rect;

                    HitBacking.Margin = new Thickness(rect.X, rect.Y, 0, 0);
                    HitBacking.Width = rect.Width;
                    HitBacking.Height = rect.Height;
                    break;
                }

                case "tabChanged":
                    if (root.TryGetProperty("tab", out var tabProp))
                    {
                        _activeWebTab = tabProp.GetString() ?? "overview";
                        if (_activeWebTab != "gemini")
                        {
                            _geminiWindow?.HideOverlay();
                            _geminiHoldOpen = false;
                        }
                    }
                    break;

                // --- GEMINI WEB & API MODES ---
                case "setGeminiResizing":
                {
                    bool resizing = root.GetProperty("resizing").GetBoolean();
                    _isResizing = resizing;
                    _geminiWindow?.SetResizePassthrough(resizing);
                    if (resizing)
                    {
                        _geminiHoldOpen = true;
                        _hotkeyOpenedAt = DateTime.UtcNow;
                    }
                    break;
                }

                case "syncGeminiWeb":
                {
                    bool vis = root.GetProperty("visible").GetBoolean();
                    if (!vis || !_isExpanded || _activeWebTab != "gemini")
                    {
                        _geminiWindow?.HideOverlay();
                        break;
                    }

                    double gx = root.GetProperty("x").GetDouble();
                    double gy = root.GetProperty("y").GetDouble();
                    double gw = root.GetProperty("width").GetDouble();
                    double gh = root.GetProperty("height").GetDouble();

                    if (gw < 100 || gh < 80)
                    {
                        _geminiWindow?.HideOverlay();
                        break;
                    }

                    var tlPx = PointToScreen(new System.Windows.Point(gx, gy));
                    var brPx = PointToScreen(new System.Windows.Point(gx + gw, gy + gh));
                    int px = (int)Math.Round(tlPx.X);
                    int py = (int)Math.Round(tlPx.Y);
                    int pw = Math.Max(100, (int)Math.Round(brPx.X - tlPx.X));
                    int ph = Math.Max(80, (int)Math.Round(brPx.Y - tlPx.Y));

                    var gwWin = GetOrCreateGeminiWindow();
                    gwWin.ShowAtPhysicalBounds(px, py, pw, ph);
                    await gwWin.EnsureInitializedAsync(_configService.Config.Settings.GeminiWebZoom);
                    break;
                }

                case "geminiWebAction":
                {
                    string act = root.GetProperty("action").GetString() ?? "";
                    await HandleGeminiWebActionAsync(act);
                    break;
                }

                case "geminiCaptureScreen":
                {
                    _modalOpen = true;
                    try
                    {
                        _geminiWindow?.HideOverlay();
                        Visibility = Visibility.Hidden;
                        await Task.Delay(95);
                        string? jpegB64 = _geminiApiService.CaptureMonitorJpegBase64(_configService.Config.Settings.MonitorIndex);
                        Visibility = Visibility.Visible;
                        if (!string.IsNullOrEmpty(jpegB64))
                        {
                            SendToWeb("geminiScreenCaptured", new { jpegBase64 = jpegB64 });
                        }
                    }
                    finally
                    {
                        Visibility = Visibility.Visible;
                        _modalOpen = false;
                    }
                    break;
                }

                case "geminiGetClipboard":
                {
                    string clip = "";
                    try
                    {
                        if (System.Windows.Clipboard.ContainsText())
                            clip = System.Windows.Clipboard.GetText().Trim();
                    }
                    catch { }
                    SendToWeb("geminiClipboardText", new { text = clip });
                    break;
                }

                case "geminiApiSend":
                {
                    _geminiHoldOpen = true;
                    _hotkeyOpenedAt = DateTime.UtcNow;
                    string prompt = root.GetProperty("prompt").GetString() ?? "";
                    string? imgB64 = root.TryGetProperty("imageBase64", out var imgEl) ? imgEl.GetString() : null;
                    string apiKey = _configService.Config.Settings.GeminiApiKey;
                    string model = _configService.Config.Settings.GeminiModel;

                    var (ok, reply) = await _geminiApiService.SendChatAsync(apiKey, model, prompt, imgB64);
                    SendToWeb("geminiApiReply", new { ok, reply });
                    break;
                }

                case "geminiApiClear":
                    _geminiApiService.ClearHistory();
                    break;

                case "focusWindow":
                    NativeMethods.SetForegroundWindow(_hwnd);
                    Activate();
                    WebView.Focus();
                    break;

                case "collapse":
                    _isPinned = false;
                    CollapseNotch();
                    break;

                case "togglePin":
                    _isPinned = !_isPinned;
                    if (_isPinned && !_isExpanded)
                        _isExpanded = true;
                    SendToWeb("pinChanged", new { pinned = _isPinned });
                    break;

                // --- MEDIA CONTROLS ---
                case "mediaPlayPause":
                    await _mediaService.PlayPauseAsync();
                    await Task.Delay(120);
                    OnTelemetryTick(this, EventArgs.Empty);
                    break;

                case "mediaNext":
                    await _mediaService.NextAsync();
                    await Task.Delay(220);
                    OnTelemetryTick(this, EventArgs.Empty);
                    break;

                case "mediaPrev":
                    await _mediaService.PreviousAsync();
                    await Task.Delay(220);
                    OnTelemetryTick(this, EventArgs.Empty);
                    break;

                case "mediaSeek":
                    if (root.TryGetProperty("seconds", out var secEl))
                    {
                        await _mediaService.SeekAsync(secEl.GetDouble());
                        await Task.Delay(120);
                        OnTelemetryTick(this, EventArgs.Empty);
                    }
                    break;

                // --- AUDIO & BRIGHTNESS ---
                case "setVolume":
                    if (root.TryGetProperty("value", out var volEl))
                        _audioBrightness.SetVolume(volEl.GetInt32());
                    break;

                case "stepVolume":
                    if (root.TryGetProperty("delta", out var dEl))
                    {
                        int newVol = _audioBrightness.StepVolume(dEl.GetInt32());
                        var (_, muted) = _audioBrightness.GetAudioState();
                        SendToWeb("volumeHud", new { volume = newVol, muted });
                    }
                    break;

                case "toggleMute":
                {
                    bool muted = _audioBrightness.ToggleMute();
                    var (vol, _) = _audioBrightness.GetAudioState();
                    SendToWeb("volumeHud", new { volume = vol, muted });
                    break;
                }

                case "setBrightness":
                    if (root.TryGetProperty("value", out var brEl))
                    {
                        int br = brEl.GetInt32();
                        _audioBrightness.SetBrightness(br);
                        _sysMonitor.NotifyBrightnessChanged(br);
                    }
                    break;

                // --- DOCK APPS ---
                case "launchPath":
                {
                    string path = root.GetProperty("path").GetString() ?? "";
                    string args = root.TryGetProperty("args", out var aEl) ? (aEl.GetString() ?? "") : "";
                    LaunchTarget(path, args);
                    if (!_isPinned) CollapseNotch();
                    break;
                }

                case "revealInExplorer":
                {
                    string path = root.GetProperty("path").GetString() ?? "";
                    RevealInExplorer(path);
                    if (!_isPinned) CollapseNotch();
                    break;
                }

                case "pickDockApp":
                    PickDockAppFromDialog();
                    break;

                case "removeDockApp":
                {
                    string id = root.GetProperty("id").GetString() ?? "";
                    _configService.Config.DockApps.RemoveAll(a => a.Id == id);
                    _configService.Save();
                    SendToWeb("dockUpdated", _configService.Config.DockApps);
                    break;
                }

                case "addSearchToDock":
                {
                    string path = root.GetProperty("path").GetString() ?? "";
                    string name = root.GetProperty("name").GetString() ?? "";
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        _configService.AddDockApp(path, name);
                        SendToWeb("dockUpdated", _configService.Config.DockApps);
                    }
                    break;
                }

                // --- SEARCH ---
                case "search":
                {
                    string q = root.GetProperty("query").GetString() ?? "";
                    var results = _searchService.Search(q, 14);
                    SendToWeb("searchResults", new { query = q, results });
                    break;
                }

                case "reindexSearch":
                    _searchService.StartBackgroundIndex();
                    break;

                case "webSearch":
                {
                    string q = root.GetProperty("query").GetString() ?? "";
                    string engine = root.TryGetProperty("engine", out var eng) ? (eng.GetString() ?? "google") : "google";
                    string url = engine == "youtube"
                        ? $"https://www.youtube.com/results?search_query={Uri.EscapeDataString(q)}"
                        : $"https://www.google.com/search?q={Uri.EscapeDataString(q)}";
                    LaunchTarget(url);
                    if (!_isPinned) CollapseNotch();
                    break;
                }

                // --- FILE SHELF & DRAG-DROP ---
                case "dropFiles":
                {
                    string target = root.TryGetProperty("target", out var tEl) ? (tEl.GetString() ?? "shelf") : "shelf";
                    if (e.AdditionalObjects != null)
                    {
                        bool dockChanged = false;
                        bool shelfChanged = false;
                        foreach (var obj in e.AdditionalObjects)
                        {
                            if (obj is CoreWebView2File wvFile && !string.IsNullOrWhiteSpace(wvFile.Path))
                            {
                                string ext = Path.GetExtension(wvFile.Path).ToLowerInvariant();
                                if (target == "apps" && ext is ".exe" or ".lnk" or ".url" or ".bat")
                                {
                                    _configService.AddDockApp(wvFile.Path);
                                    dockChanged = true;
                                }
                                else
                                {
                                    if (_configService.AddShelfFile(wvFile.Path) != null)
                                        shelfChanged = true;
                                }
                            }
                        }
                        if (dockChanged) SendToWeb("dockUpdated", _configService.Config.DockApps);
                        if (shelfChanged) SendToWeb("shelfUpdated", _configService.Config.ShelfFiles);
                    }
                    break;
                }

                case "pickShelfFiles":
                    PickShelfFilesFromDialog();
                    break;

                case "pasteClipboardFilesToShelf":
                    PasteClipboardFilesToShelf();
                    break;

                case "copyShelfFileToClipboard":
                {
                    string path = root.GetProperty("path").GetString() ?? "";
                    if (File.Exists(path) || Directory.Exists(path))
                    {
                        var col = new System.Collections.Specialized.StringCollection { path };
                        System.Windows.Clipboard.SetFileDropList(col);
                    }
                    break;
                }

                case "removeShelfFile":
                {
                    string id = root.GetProperty("id").GetString() ?? "";
                    _configService.Config.ShelfFiles.RemoveAll(f => f.Id == id);
                    _configService.Save();
                    SendToWeb("shelfUpdated", _configService.Config.ShelfFiles);
                    break;
                }

                case "clearShelf":
                    _configService.Config.ShelfFiles.Clear();
                    _configService.Save();
                    SendToWeb("shelfUpdated", _configService.Config.ShelfFiles);
                    break;

                // --- CLIPBOARD HISTORY ---
                case "copyText":
                {
                    string text = root.GetProperty("text").GetString() ?? "";
                    if (!string.IsNullOrEmpty(text))
                    {
                        _lastClipboardText = text;
                        System.Windows.Clipboard.SetText(text);
                    }
                    break;
                }

                case "togglePinClip":
                {
                    string id = root.GetProperty("id").GetString() ?? "";
                    var item = _configService.Config.ClipboardHistory.FirstOrDefault(c => c.Id == id);
                    if (item != null)
                    {
                        item.Pinned = !item.Pinned;
                        _configService.Save();
                        SendToWeb("clipboardUpdated", _configService.Config.ClipboardHistory);
                    }
                    break;
                }

                case "deleteClip":
                {
                    string id = root.GetProperty("id").GetString() ?? "";
                    _configService.Config.ClipboardHistory.RemoveAll(c => c.Id == id);
                    _configService.Save();
                    SendToWeb("clipboardUpdated", _configService.Config.ClipboardHistory);
                    break;
                }

                case "clearClips":
                    _configService.Config.ClipboardHistory.RemoveAll(c => !c.Pinned);
                    _configService.Save();
                    SendToWeb("clipboardUpdated", _configService.Config.ClipboardHistory);
                    break;

                // --- QUICK NOTES & TODOS & TOOLS ---
                case "saveNotes":
                    _configService.Config.QuickNotes = root.GetProperty("text").GetString() ?? "";
                    _configService.Save();
                    break;

                case "saveTodos":
                {
                    if (root.TryGetProperty("todos", out var todosEl))
                    {
                        var list = JsonSerializer.Deserialize<List<TodoItem>>(todosEl.GetRawText(), JsonOpts);
                        if (list != null)
                        {
                            _configService.Config.Todos = list;
                            _configService.Save();
                        }
                    }
                    break;
                }

                case "pickScreenColor":
                    RunScreenColorPicker();
                    break;

                case "runScreenOcr":
                    RunScreenOcr();
                    break;

                // --- PER-APP AUDIO MIXER ---
                case "getAudioSessions":
                {
                    var sessions = _appAudioMixer.GetActiveSessions();
                    SendToWeb("audioSessions", sessions);
                    break;
                }

                case "setAppVolume":
                {
                    int pid = root.GetProperty("pid").GetInt32();
                    int val = root.GetProperty("value").GetInt32();
                    _appAudioMixer.SetAppVolume(pid, val);
                    break;
                }

                case "toggleAppMute":
                {
                    int pid = root.GetProperty("pid").GetInt32();
                    _appAudioMixer.ToggleAppMute(pid);
                    SendToWeb("audioSessions", _appAudioMixer.GetActiveSessions());
                    break;
                }

                case "openSoundSettings":
                    LaunchTarget("ms-settings:apps-volume");
                    if (!_isPinned) CollapseNotch();
                    break;

                // --- VOICE NOTES RECORDER & SPEECH-TO-TEXT ---
                case "voiceRecordToggle":
                {
                    var mic = _voiceNoteService.GetMicrophoneStatus();
                    if (_voiceNoteService.IsRecording)
                    {
                        string? transcript = root.TryGetProperty("transcript", out var trEl) ? trEl.GetString() : null;
                        string? saved = _voiceNoteService.StopAndSaveRecording(transcript);
                        SendToWeb("voiceState", new
                        {
                            recording = false,
                            notes = _voiceNoteService.GetSavedNotes(),
                            savedPath = saved ?? "",
                            micHasDevice = mic.HasMic,
                            micName = mic.DeviceName
                        });
                    }
                    else
                    {
                        if (!mic.HasMic)
                        {
                            SendToWeb("voiceState", new
                            {
                                recording = false,
                                notes = _voiceNoteService.GetSavedNotes(),
                                error = "Takılı mikrofon algılanamadı",
                                micHasDevice = false,
                                micName = ""
                            });
                            break;
                        }
                        bool started = _voiceNoteService.StartRecording();
                        SendToWeb("voiceState", new
                        {
                            recording = started,
                            notes = _voiceNoteService.GetSavedNotes(),
                            error = started ? "" : "Mikrofon açılamadı",
                            micHasDevice = mic.HasMic,
                            micName = mic.DeviceName
                        });
                    }
                    break;
                }

                case "voiceCheckMic":
                {
                    var mic = _voiceNoteService.GetMicrophoneStatus();
                    SendToWeb("micStatus", new { hasMic = mic.HasMic, deviceName = mic.DeviceName });
                    break;
                }

                case "voiceStartDictationWinH":
                {
                    NativeMethods.SetForegroundWindow(_hwnd);
                    Activate();
                    WebView.Focus();
                    await Task.Delay(90);
                    VoiceNoteService.TriggerWindowsNativeDictationHotkey();
                    break;
                }

                case "voiceGetNotes":
                {
                    var mic = _voiceNoteService.GetMicrophoneStatus();
                    SendToWeb("voiceState", new
                    {
                        recording = _voiceNoteService.IsRecording,
                        notes = _voiceNoteService.GetSavedNotes(),
                        micHasDevice = mic.HasMic,
                        micName = mic.DeviceName
                    });
                    break;
                }

                case "voiceDeleteNote":
                {
                    string path = root.GetProperty("path").GetString() ?? "";
                    _voiceNoteService.DeleteNote(path);
                    SendToWeb("voiceState", new
                    {
                        recording = _voiceNoteService.IsRecording,
                        notes = _voiceNoteService.GetSavedNotes()
                    });
                    break;
                }

                case "voiceOpenFolder":
                    Directory.CreateDirectory(_voiceNoteService.NotesFolder);
                    LaunchTarget(_voiceNoteService.NotesFolder);
                    break;

                // --- REMINDERS & CALENDAR EVENTS ---
                case "saveReminders":
                {
                    if (root.TryGetProperty("reminders", out var remEl))
                    {
                        var list = JsonSerializer.Deserialize<List<ReminderItem>>(remEl.GetRawText(), JsonOpts);
                        if (list != null)
                        {
                            _configService.Config.Reminders = list;
                            _configService.Save();
                        }
                    }
                    break;
                }

                case "saveCalendarEvents":
                {
                    if (root.TryGetProperty("events", out var evEl))
                    {
                        var list = JsonSerializer.Deserialize<List<CalendarEventItem>>(evEl.GetRawText(), JsonOpts);
                        if (list != null)
                        {
                            _configService.Config.CalendarEvents = list;
                            _configService.Save();
                        }
                    }
                    break;
                }

                case "dismissCalendarAlarm":
                {
                    _alarmHoldOpen = false;
                    break;
                }

                case "snoozeCalendarAlarm":
                {
                    _alarmHoldOpen = false;
                    string id = root.GetProperty("id").GetString() ?? "";
                    int mins = root.TryGetProperty("minutes", out var mEl) ? mEl.GetInt32() : 10;
                    var targetEv = _configService.Config.CalendarEvents.FirstOrDefault(x => x.Id == id);
                    if (targetEv != null)
                    {
                        var nextTime = DateTime.Now.AddMinutes(Math.Max(1, mins));
                        targetEv.DateIso = nextTime.ToString("yyyy-MM-dd");
                        targetEv.TimeHHmm = nextTime.ToString("HH:mm");
                        targetEv.HasAlarm = true;
                        targetEv.Triggered = false;
                        _configService.Save();
                        SendToWeb("calendarEventsUpdated", _configService.Config.CalendarEvents);
                        SendToWeb("toast", new { message = $"Alarm {targetEv.TimeHHmm} saatine ertelendi" });
                    }
                    break;
                }

                // --- SYSTEM MAINTENANCE & NETWORK DIAGNOSTICS ---
                case "optimizeRam":
                {
                    int freedMb = await _maintenanceService.OptimizeRamAsync();
                    SendToWeb("ramOptimized", new { freedMb });
                    OnTelemetryTick(this, EventArgs.Empty);
                    break;
                }

                case "runNetDiag":
                {
                    var diag = await _maintenanceService.RunNetworkDiagnosticsAsync();
                    SendToWeb("netDiagResult", diag);
                    break;
                }

                case "flushDns":
                {
                    bool ok = await _maintenanceService.FlushDnsAsync();
                    SendToWeb("toast", new { message = ok ? "DNS önbelleği temizlendi" : "DNS temizlenemedi" });
                    break;
                }

                case "toggleLastWindowTopmost":
                    ToggleTargetWindowTopmost(_lastExternalHwnd);
                    break;

                // --- WINDOWS NOTIFICATIONS IN NOTCH ---
                case "getWinNotifications":
                    SendToWeb("winNotificationsHistory", _winNotifService.GetHistory());
                    break;

                case "clearWinNotifications":
                    _winNotifService.ClearHistory();
                    SendToWeb("winNotificationsHistory", _winNotifService.GetHistory());
                    break;

                case "openWinDndSettings":
                    LaunchTarget("ms-settings:notifications");
                    if (!_isPinned) CollapseNotch();
                    break;

                case "testNotchNotification":
                {
                    var sample = new NotchNotificationDto
                    {
                        Id = (uint)Random.Shared.Next(10000, 99999),
                        AppName = "Çentik Bildirim Servisi",
                        AppUserModelId = "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel",
                        TargetPath = "ms-settings:notifications",
                        Title = "Windows Bildirimleri Çentikte!",
                        Body = "Tıkladığınızda çentik açılmaz, doğrudan ilgili uygulama/pencere açılır.",
                        TimeText = DateTime.Now.ToString("HH:mm")
                    };
                    if (!_isExpanded)
                    {
                        _popupCardOpen = true;
                    }
                    SendToWeb("winNotificationCaptured", new
                    {
                        notification = sample,
                        history = _winNotifService.GetHistory().Prepend(sample).ToList()
                    });
                    break;
                }

                case "setPopupCardState":
                {
                    bool open = root.TryGetProperty("open", out var opEl) && opEl.GetBoolean();
                    bool suppress = root.TryGetProperty("suppressExpand", out var supEl) && supEl.GetBoolean();
                    _popupCardOpen = open;
                    if (suppress)
                    {
                        // Prevent hover-expand while cursor is still resting at top after clicking/dismissing popup card
                        _suppressAutoExpandUntilUtc = DateTime.UtcNow.AddSeconds(12);
                    }
                    break;
                }

                case "activateNotification":
                {
                    string aumid = root.TryGetProperty("appUserModelId", out var auEl) ? (auEl.GetString() ?? "") : "";
                    string appName = root.TryGetProperty("appName", out var anEl) ? (anEl.GetString() ?? "") : "";
                    string title = root.TryGetProperty("title", out var tiEl) ? (tiEl.GetString() ?? "") : "";
                    string body = root.TryGetProperty("body", out var boEl) ? (boEl.GetString() ?? "") : "";
                    string targetPath = root.TryGetProperty("targetPath", out var tpEl) ? (tpEl.GetString() ?? "") : "";

                    _popupCardOpen = false;
                    _suppressAutoExpandUntilUtc = DateTime.UtcNow.AddSeconds(12);
                    if (_isExpanded && !_isPinned)
                    {
                        CollapseNotch();
                    }
                    ActivateNotificationTarget(aumid, appName, title, body, targetPath);
                    break;
                }

                // --- PROCESS HUNTER (HEAVY CPU/RAM APPS) ---
                case "getHeavyProcesses":
                    SendToWeb("heavyProcessesList", _processHunter.GetTopHeavyProcesses(7));
                    break;

                case "killHeavyProcess":
                {
                    int pid = root.GetProperty("pid").GetInt32();
                    bool killed = _processHunter.KillProcess(pid);
                    SendToWeb("toast", new { message = killed ? "Uygulama sonlandırıldı" : "Sonlandırılamadı (Sistem korumalı)" });
                    await Task.Delay(250);
                    SendToWeb("heavyProcessesList", _processHunter.GetTopHeavyProcesses(7));
                    break;
                }

                // --- FAST IMAGE CONVERTER (WEBP / PNG / JPG) ---
                case "pickConvertImage":
                    PickImageForConverter();
                    break;

                case "loadConvertImageByPath":
                {
                    string p = root.GetProperty("path").GetString() ?? "";
                    SendImageSourceToConverter(p);
                    break;
                }

                case "saveConvertedImage":
                {
                    string srcPath = root.GetProperty("sourcePath").GetString() ?? "";
                    string ext = root.GetProperty("targetExt").GetString() ?? "png";
                    string b64 = root.GetProperty("base64Data").GetString() ?? "";
                    SaveConvertedImageToDisk(srcPath, ext, b64);
                    break;
                }

                // --- WI-FI PHONE BIDIRECTIONAL FILE SHARE (QR AIRDROP) ---
                case "wifiShareStart":
                {
                    string? path = root.TryGetProperty("path", out var pEl) ? pEl.GetString() : null;
                    string url = _shareServer.StartOrGetShareUrl(path);
                    SendToWeb("wifiShareState", new
                    {
                        active = true,
                        url,
                        sharedFileName = !string.IsNullOrEmpty(_shareServer.SharedFilePath) ? Path.GetFileName(_shareServer.SharedFilePath) : "",
                        receiveFolder = _shareServer.ReceiveFolder
                    });
                    break;
                }

                case "wifiSharePickFile":
                    PickFileForWifiShare();
                    break;

                case "wifiShareStop":
                    _shareServer.StopServer();
                    SendToWeb("wifiShareState", new { active = false, url = "", sharedFileName = "" });
                    break;

                case "wifiOpenReceiveFolder":
                    Directory.CreateDirectory(_shareServer.ReceiveFolder);
                    LaunchTarget(_shareServer.ReceiveFolder);
                    break;

                // --- QUICK SNIPPETS & PIN-ENCRYPTED SECRET VAULT ---
                case "saveSnippets":
                {
                    if (root.TryGetProperty("snippets", out var snEl))
                    {
                        var list = JsonSerializer.Deserialize<List<SnippetItem>>(snEl.GetRawText(), JsonOpts);
                        if (list != null)
                        {
                            _configService.Config.QuickSnippets = list;
                            _configService.Save();
                        }
                    }
                    break;
                }

                case "vaultUnlockOrSetup":
                {
                    string pin = (root.GetProperty("pin").GetString() ?? "").Trim();
                    if (pin.Length < 4)
                    {
                        SendToWeb("vaultResult", new { ok = false, error = "PIN en az 4 karakter olmalı" });
                        break;
                    }
                    string pinHash = VaultService.HashPin(pin);
                    if (string.IsNullOrEmpty(_configService.Config.VaultPinHash))
                    {
                        _configService.Config.VaultPinHash = pinHash;
                        _configService.Config.VaultEncryptedData = VaultService.EncryptSecret("", pin);
                        _configService.Save();
                        SendToWeb("vaultResult", new { ok = true, isNew = true, secretText = "", hasPin = true });
                    }
                    else if (_configService.Config.VaultPinHash != pinHash)
                    {
                        SendToWeb("vaultResult", new { ok = false, error = "Hatalı PIN kodu" });
                    }
                    else
                    {
                        string? dec = VaultService.DecryptSecret(_configService.Config.VaultEncryptedData, pin);
                        if (dec == null)
                            SendToWeb("vaultResult", new { ok = false, error = "Şifre çözülemedi" });
                        else
                            SendToWeb("vaultResult", new { ok = true, isNew = false, secretText = dec, hasPin = true });
                    }
                    break;
                }

                case "vaultSaveSecret":
                {
                    string pin = (root.GetProperty("pin").GetString() ?? "").Trim();
                    string secretText = root.GetProperty("secretText").GetString() ?? "";
                    if (!string.IsNullOrEmpty(_configService.Config.VaultPinHash) &&
                        VaultService.HashPin(pin) == _configService.Config.VaultPinHash)
                    {
                        _configService.Config.VaultEncryptedData = VaultService.EncryptSecret(secretText, pin);
                        _configService.Save();
                        SendToWeb("vaultSaved", new { ok = true });
                    }
                    break;
                }

                // --- DAILY PC SCREEN TIME ---
                case "getScreenTime":
                {
                    var (totalText, topApps) = _screenTimeService.GetTodaySummary(5);
                    SendToWeb("screenTimeSummary", new { totalText, topApps });
                    break;
                }

                // --- SCREEN VIDEO RECORDER (.WEBM) ---
                case "saveScreenVideo":
                {
                    string b64 = root.GetProperty("base64Data").GetString() ?? "";
                    SaveScreenVideoToDisk(b64);
                    break;
                }

                // --- BLUETOOTH CAPSULE & DEVICE HUB ---
                case "btGetStatus":
                {
                    var (hasAdapter, radioOn, devices) = await _bluetoothService.GetStatusAndPollAsync();
                    SendToWeb("btStatus", new { hasAdapter, radioOn, devices });
                    break;
                }

                case "btToggleRadio":
                {
                    bool turnOn = root.GetProperty("turnOn").GetBoolean();
                    bool ok = await _bluetoothService.SetRadioStateAsync(turnOn);
                    await Task.Delay(350);
                    var (hasAdapter, radioOn, devices) = await _bluetoothService.GetStatusAndPollAsync();
                    SendToWeb("btStatus", new { hasAdapter, radioOn, devices });
                    if (!ok)
                        SendToWeb("toast", new { message = "Bluetooth durumu değiştirilemedi (Windows Ayarlarını açın)" });
                    break;
                }

                case "btConnectDevice":
                {
                    string id = root.GetProperty("id").GetString() ?? "";
                    _ = await _bluetoothService.TryPingConnectDeviceAsync(id);
                    await Task.Delay(650);
                    var (hasAdapter, radioOn, devices) = await _bluetoothService.GetStatusAndPollAsync();
                    SendToWeb("btStatus", new { hasAdapter, radioOn, devices });
                    break;
                }

                case "btOpenSettings":
                    LaunchTarget("ms-settings:bluetooth");
                    if (!_isPinned) CollapseNotch();
                    break;

                case "btTestCapsule":
                {
                    var sampleBt = new BluetoothDeviceDto
                    {
                        Id = "sample",
                        Name = "Kablosuz Kulaklık Pro",
                        IsConnected = true,
                        BatteryPercent = 90,
                        Kind = "headphones"
                    };
                    if (!_isExpanded) _popupCardOpen = true;
                    SendToWeb("btDeviceConnectionEvent", new { device = sampleBt, connected = true });
                    break;
                }

                // --- FLOATING MINI STICKY NOTE & IMAGE PIP ---
                case "spawnPipNote":
                {
                    string title = root.TryGetProperty("title", out var tEl) ? (tEl.GetString() ?? "Yüzen Not") : "Yüzen Not";
                    string text = root.TryGetProperty("text", out var txEl) ? (txEl.GetString() ?? "") : "";
                    bool syncNotes = root.TryGetProperty("syncQuickNotes", out var snEl) && snEl.GetBoolean();
                    SpawnFloatingNoteWindow(title, text, syncNotes);
                    break;
                }

                case "spawnPipImage":
                {
                    string path = root.GetProperty("path").GetString() ?? "";
                    SpawnFloatingImageWindow(path);
                    break;
                }

                case "closeAllPipWindows":
                    CloseAllPipWindows();
                    SendToWeb("toast", new { message = "Tüm yüzen kartlar kapatıldı" });
                    break;

                // --- CUSTOM GLOBAL KEYBOARD HOTKEY MANAGER ---
                case "updateHotkey":
                {
                    string actionId = root.GetProperty("actionId").GetString() ?? "";
                    uint mods = (uint)root.GetProperty("modifiers").GetInt32();
                    uint vk = (uint)root.GetProperty("virtualKey").GetInt32();
                    string disp = root.GetProperty("displayText").GetString() ?? "";

                    EnsureDefaultHotkeys();
                    var target = _configService.Config.Settings.Hotkeys.FirstOrDefault(h => h.ActionId == actionId);
                    if (target != null)
                    {
                        target.Modifiers = mods;
                        target.VirtualKey = vk;
                        target.DisplayText = vk == 0 ? "Devre Dışı" : disp;
                        bool regOk = ApplyRegisteredHotkeys(actionId);
                        _configService.Save();
                        SendToWeb("hotkeysUpdated", new
                        {
                            ok = vk == 0 || regOk,
                            hotkeys = _configService.Config.Settings.Hotkeys,
                            message = vk == 0
                                ? $"'{target.Label}' kısayolu devre dışı bırakıldı"
                                : (regOk ? $"⌨️ Kısayol atandı: {target.DisplayText}" : $"⚠️ '{target.DisplayText}' başka bir program tarafından kullanılıyor")
                        });
                    }
                    break;
                }

                case "resetHotkeys":
                {
                    _configService.Config.Settings.Hotkeys = BuildDefaultHotkeys();
                    ApplyRegisteredHotkeys();
                    _configService.Save();
                    SendToWeb("hotkeysUpdated", new
                    {
                        ok = true,
                        hotkeys = _configService.Config.Settings.Hotkeys,
                        message = "Tüm kısayollar varsayılanlara döndürüldü"
                    });
                    break;
                }

                // --- QUICK SYSTEM ACTIONS ---
                case "quickAction":
                {
                    string action = root.GetProperty("action").GetString() ?? "";
                    ExecuteQuickSystemAction(action);
                    break;
                }

                // --- MODULAR IN-NOTCH WIDGETS ---
                case "fetchWidgetNews":
                {
                    string cat = root.TryGetProperty("category", out var cEl) ? (cEl.GetString() ?? "tech") : _configService.Config.Settings.WidgetNewsCategory;
                    var items = await _widgetDataService.FetchNewsAsync(cat);
                    SendToWeb("widgetNewsData", new { category = cat, items });
                    break;
                }

                case "fetchWidgetSports":
                {
                    string team = root.TryGetProperty("team", out var tEl) ? (tEl.GetString() ?? "Tümü") : _configService.Config.Settings.WidgetSportsTeam;
                    var matches = await _widgetDataService.FetchSportsMatchesAsync(team);
                    SendToWeb("widgetSportsData", new { team, matches });
                    break;
                }

                case "widgetQuickTranslate":
                {
                    string txt = root.TryGetProperty("text", out var txEl) ? (txEl.GetString() ?? "") : "";
                    var (ok, resTxt, meta) = await _widgetDataService.QuickTranslateAsync(txt);
                    SendToWeb("widgetQuickAiResult", new { ok, text = resTxt, meta });
                    break;
                }

                case "widgetQuickAiAsk":
                {
                    string prompt = root.TryGetProperty("text", out var pEl) ? (pEl.GetString() ?? "").Trim() : "";
                    if (string.IsNullOrWhiteSpace(prompt)) break;

                    string apiKey = _configService.Config.Settings.GeminiApiKey;
                    if (!string.IsNullOrWhiteSpace(apiKey))
                    {
                        string concisePrompt = $"Kısa ve öz Türkçe yanıtla (en fazla 2 cümle): {prompt}";
                        var (ok, reply) = await _geminiApiService.SendChatAsync(apiKey, _configService.Config.Settings.GeminiModel, concisePrompt);
                        SendToWeb("widgetQuickAiResult", new { ok, text = reply, meta = "Gemini AI" });
                    }
                    else
                    {
                        // If no API key is configured, auto-translate if short or route seamlessly to logged-in Google Gemini Web tab!
                        _lastClipboardText = prompt;
                        try { System.Windows.Clipboard.SetText(prompt); } catch { }
                        _activeWebTab = "gemini";
                        SendToWeb("switchTab", new { tab = "gemini" });
                        SendToWeb("toast", new { message = "✨ Sorunuz panoya kopyalandı — Gemini sekmesine yapıştırabilirsiniz" });
                    }
                    break;
                }

                case "updateWaterCount":
                {
                    int cnt = Math.Clamp(root.GetProperty("count").GetInt32(), 0, 30);
                    _configService.Config.WaterCountToday = cnt;
                    _configService.Config.WaterDateIso = DateTime.Today.ToString("yyyy-MM-dd");
                    _configService.Save();
                    SendToWeb("waterUpdated", new { count = cnt });
                    break;
                }

                // --- SETTINGS & STANDALONE SETTINGS WINDOW ---
                case "openSettingsWindow":
                {
                    string sec = root.TryGetProperty("section", out var sectionEl) ? (sectionEl.GetString() ?? "") : "";
                    if (!_isPinned) CollapseNotch();
                    await OpenSettingsWindowAsync(sec);
                    break;
                }

                case "setHorizontalOffset":
                {
                    int off = Math.Clamp(root.GetProperty("offset").GetInt32(), -100, 100);
                    bool saveNow = !root.TryGetProperty("save", out var svEl) || svEl.GetBoolean();
                    _configService.Config.Settings.HorizontalOffset = off;
                    if (saveNow)
                        _configService.Save();
                    _settingsWindow?.SendToWeb("settingsUpdated", _configService.Config.Settings);
                    break;
                }

                case "updateSettings":
                {
                    if (root.TryGetProperty("settings", out var sEl))
                    {
                        var updated = JsonSerializer.Deserialize<NotchSettings>(sEl.GetRawText(), JsonOpts);
                        if (updated != null)
                        {
                            ApplyUpdatedSettingsFromUi(updated);
                        }
                    }
                    break;
                }
            }
        }
        catch
        {
        }
    }

    private List<MonitorInfoDto> GetMonitorsDtoList()
    {
        return System.Windows.Forms.Screen.AllScreens
            .Select((s, idx) => new MonitorInfoDto
            {
                Index = idx,
                Name = s.Primary ? $"Ekran {idx + 1} (Ana Ekran)" : $"Ekran {idx + 1}",
                IsPrimary = s.Primary,
                Width = s.Bounds.Width,
                Height = s.Bounds.Height
            })
            .ToList();
    }

    private void ApplyUpdatedSettingsFromUi(NotchSettings updated)
    {
        if (updated.Hotkeys == null || updated.Hotkeys.Count == 0)
            updated.Hotkeys = _configService.Config.Settings.Hotkeys;

        if (updated.WidgetOrder == null || updated.WidgetOrder.Count == 0)
            updated.WidgetOrder = _configService.Config.Settings.WidgetOrder;

        bool autoChanged = updated.AutoStart != _configService.Config.Settings.AutoStart;
        bool monChanged = updated.MonitorIndex != _configService.Config.Settings.MonitorIndex;

        _configService.Config.Settings = updated;
        EnsureWidgetDefaults();
        SyncNotifServiceSettings();
        if (autoChanged) _configService.SetAutoStart(updated.AutoStart);
        else _configService.Save();

        if (monChanged) PositionOnSelectedMonitor();

        SendToWeb("settingsUpdated", _configService.Config.Settings);
        _settingsWindow?.SendToWeb("settingsUpdated", _configService.Config.Settings);
    }

    private async Task AutoDetectAndSaveWeatherLocationAsync(bool silent)
    {
        var (ok, city, lat, lon, source) = await _widgetDataService.DetectCurrentWeatherLocationAsync();
        if (ok && !string.IsNullOrWhiteSpace(city))
        {
            _configService.Config.Settings.WeatherCity = city;
            _configService.Config.Settings.WeatherLat = lat;
            _configService.Config.Settings.WeatherLon = lon;
            _configService.Save();

            SendToWeb("settingsUpdated", _configService.Config.Settings);
            _settingsWindow?.SendToWeb("settingsUpdated", _configService.Config.Settings);

            if (!silent)
            {
                string msg = $"📍 Konum güncellendi: {city} ({source})";
                SendToWeb("toast", new { message = msg });
                _settingsWindow?.SendToWeb("weatherAutoDetected", new { ok = true, city, lat, lon, source, message = msg });
            }
        }
        else if (!silent)
        {
            const string err = "Otomatik konum alınamadı — internet veya konum servisini kontrol edin";
            SendToWeb("toast", new { message = err });
            _settingsWindow?.SendToWeb("weatherAutoDetected", new { ok = false, message = err });
        }
    }

    private async Task OpenSettingsWindowAsync(string? section = null)
    {
        if (!string.IsNullOrWhiteSpace(section))
            _pendingSettingsSection = section;

        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow();
            _settingsWindow.WebMessageJsonReceived += OnSettingsWindowWebMessage;
        }
        await _settingsWindow.ShowAndActivateAsync();

        if (!string.IsNullOrWhiteSpace(_pendingSettingsSection))
        {
            _settingsWindow.SendToWeb("openSection", new { section = _pendingSettingsSection });
        }
    }

    private void OnSettingsWindowWebMessage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string cmd = root.TryGetProperty("cmd", out var cmdEl) ? (cmdEl.GetString() ?? "") : "";

            switch (cmd)
            {
                case "settingsWinReady":
                {
                    EnsureDefaultHotkeys();
                    EnsureWidgetDefaults();
                    string initSec = _pendingSettingsSection;
                    _pendingSettingsSection = "";
                    _settingsWindow?.SendToWeb("initSettings", new
                    {
                        settings = _configService.Config.Settings,
                        monitors = GetMonitorsDtoList(),
                        initialSection = initSec
                    });
                    break;
                }

                case "setHorizontalOffset":
                {
                    int off = Math.Clamp(root.GetProperty("offset").GetInt32(), -100, 100);
                    bool saveNow = !root.TryGetProperty("save", out var svEl) || svEl.GetBoolean();
                    _configService.Config.Settings.HorizontalOffset = off;
                    if (saveNow) _configService.Save();
                    SendToWeb("settingsUpdated", _configService.Config.Settings);
                    break;
                }

                case "updateSettings":
                {
                    if (root.TryGetProperty("settings", out var sEl))
                    {
                        var updated = JsonSerializer.Deserialize<NotchSettings>(sEl.GetRawText(), JsonOpts);
                        if (updated != null)
                            ApplyUpdatedSettingsFromUi(updated);
                    }
                    break;
                }

                case "updateHotkey":
                {
                    string actionId = root.GetProperty("actionId").GetString() ?? "";
                    uint mods = (uint)root.GetProperty("modifiers").GetInt32();
                    uint vk = (uint)root.GetProperty("virtualKey").GetInt32();
                    string disp = root.GetProperty("displayText").GetString() ?? "";

                    EnsureDefaultHotkeys();
                    var target = _configService.Config.Settings.Hotkeys.FirstOrDefault(h => h.ActionId == actionId);
                    if (target != null)
                    {
                        target.Modifiers = mods;
                        target.VirtualKey = vk;
                        target.DisplayText = vk == 0 ? "Devre Dışı" : disp;
                        bool regOk = ApplyRegisteredHotkeys(actionId);
                        _configService.Save();
                        var payload = new
                        {
                            ok = vk == 0 || regOk,
                            hotkeys = _configService.Config.Settings.Hotkeys,
                            message = vk == 0
                                ? $"'{target.Label}' kısayolu devre dışı bırakıldı"
                                : (regOk ? $"⌨️ Kısayol atandı: {target.DisplayText}" : $"⚠️ '{target.DisplayText}' başka bir programda kayıtlı")
                        };
                        _settingsWindow?.SendToWeb("hotkeysUpdated", payload);
                        SendToWeb("hotkeysUpdated", payload);
                    }
                    break;
                }

                case "resetHotkeys":
                {
                    _configService.Config.Settings.Hotkeys = BuildDefaultHotkeys();
                    ApplyRegisteredHotkeys();
                    _configService.Save();
                    var payload = new
                    {
                        ok = true,
                        hotkeys = _configService.Config.Settings.Hotkeys,
                        message = "Tüm kısayollar varsayılanlara döndürüldü"
                    };
                    _settingsWindow?.SendToWeb("hotkeysUpdated", payload);
                    SendToWeb("hotkeysUpdated", payload);
                    break;
                }

                case "quitApp":
                    Dispatcher.Invoke(Close);
                    break;

                case "autoDetectWeatherLocation":
                    _ = AutoDetectAndSaveWeatherLocationAsync(silent: false);
                    break;
            }
        }
        catch
        {
        }
    }

    private void SendInitialState()
    {
        EnsureWidgetDefaults();
        var monitors = GetMonitorsDtoList();

        var mic = _voiceNoteService.GetMicrophoneStatus();
        var (stTotal, stTop) = _screenTimeService.GetTodaySummary(5);

        SendToWeb("init", new
        {
            config = _configService.Config,
            monitors,
            pinned = _isPinned,
            initialSearch = _searchService.Search("", 12),
            voiceNotes = _voiceNoteService.GetSavedNotes(),
            micStatus = new { hasMic = mic.HasMic, deviceName = mic.DeviceName },
            screenTime = new { totalText = stTotal, topApps = stTop },
            vaultHasPin = !string.IsNullOrEmpty(_configService.Config.VaultPinHash),
            winNotifications = _winNotifService.GetHistory()
        });
    }

    private void PickFileForWifiShare()
    {
        _modalOpen = true;
        try
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Telefona Wi-Fi QR ile Gönderilecek Dosyayı Seçin",
                Filter = "Tüm Dosyalar (*.*)|*.*",
                Multiselect = false
            };
            if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FileName))
            {
                string url = _shareServer.StartOrGetShareUrl(dlg.FileName);
                SendToWeb("wifiShareState", new
                {
                    active = true,
                    url,
                    sharedFileName = Path.GetFileName(dlg.FileName),
                    receiveFolder = _shareServer.ReceiveFolder
                });
            }
        }
        finally
        {
            _modalOpen = false;
        }
    }

    private void SaveScreenVideoToDisk(string dataUrlOrB64)
    {
        try
        {
            int comma = dataUrlOrB64.IndexOf(',');
            string rawB64 = comma >= 0 ? dataUrlOrB64[(comma + 1)..] : dataUrlOrB64;
            byte[] bytes = Convert.FromBase64String(rawB64);

            string folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                "Centik Kayitlari");
            Directory.CreateDirectory(folder);

            string outPath = Path.Combine(folder, $"EkranKaydi_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.webm");
            File.WriteAllBytes(outPath, bytes);
            _configService.AddShelfFile(outPath);
            SendToWeb("shelfUpdated", _configService.Config.ShelfFiles);
            SendToWeb("screenVideoSaved", new
            {
                outPath,
                fileName = Path.GetFileName(outPath),
                sizeMb = Math.Round(bytes.Length / (1024.0 * 1024.0), 2)
            });
        }
        catch
        {
            SendToWeb("toast", new { message = "Ekran kaydı kaydedilemedi" });
        }
    }

    private void SyncNotifServiceSettings()
    {
        var s = _configService.Config.Settings;
        _winNotifService.Enabled = s.EnableWinNotifications;
        _winNotifService.SuppressBottomRightPopups = s.SuppressWinPopups;
        _bluetoothService.Enabled = s.EnableBluetoothCapsule;
    }

    private void SpawnFloatingNoteWindow(string title, string text, bool syncQuickNotes)
    {
        if (!_configService.Config.Settings.EnableFloatingPip) return;
        var win = FloatingPipWindow.CreateNote(title, text, syncQuickNotes ? updatedText =>
        {
            _configService.Config.QuickNotes = updatedText;
            _configService.Save();
            SendToWeb("quickNotesSynced", new { text = updatedText });
        } : null);
        _pipWindows.Add(win);
        win.Closed += (_, _) => _pipWindows.Remove(win);
        SendToWeb("toast", new { message = "📌 Yüzen not masaüstüne sabitlendi" });
    }

    private void SpawnFloatingImageWindow(string filePath)
    {
        if (!_configService.Config.Settings.EnableFloatingPip) return;
        var win = FloatingPipWindow.CreateImage(filePath);
        if (win != null)
        {
            _pipWindows.Add(win);
            win.Closed += (_, _) => _pipWindows.Remove(win);
            SendToWeb("toast", new { message = "🖼️ Yüzen görsel (PiP) masaüstüne sabitlendi" });
        }
        else
        {
            SendToWeb("toast", new { message = "Görsel dosyası açılamadı" });
        }
    }

    private void CloseAllPipWindows()
    {
        foreach (var w in _pipWindows.ToList())
        {
            try { w.Close(); } catch { }
        }
        _pipWindows.Clear();
    }

    private void ExpandForVaultHotkey()
    {
        PositionOnSelectedMonitor();
        _hiddenForFullscreen = false;
        Opacity = 1.0;
        _isExpanded = true;
        _hotkeyOpen = true;
        _hotkeyOpenedAt = DateTime.UtcNow;
        _outsideSince = null;
        _activeWebTab = "tools";

        NativeMethods.SetForegroundWindow(_hwnd);
        Activate();
        WebView.Focus();

        SendToWeb("openVaultHotkey", new { expanded = true, pinned = _isPinned });
    }

    private void PickImageForConverter()
    {
        _modalOpen = true;
        try
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Dönüştürülecek Görseli Seçin (WEBP, PNG, JPG, BMP, GIF)",
                Filter = "Görseller (*.webp;*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.webp;*.png;*.jpg;*.jpeg;*.bmp;*.gif|Tüm Dosyalar (*.*)|*.*",
                Multiselect = false
            };
            if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FileName))
            {
                SendImageSourceToConverter(dlg.FileName);
            }
        }
        finally
        {
            _modalOpen = false;
        }
    }

    private void SendImageSourceToConverter(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return;
            byte[] bytes = File.ReadAllBytes(filePath);
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            string mime = ext switch
            {
                ".webp" => "image/webp",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif",
                ".bmp" => "image/bmp",
                ".svg" => "image/svg+xml",
                _ => "image/png"
            };
            SendToWeb("convertImageLoaded", new
            {
                sourcePath = filePath,
                fileName = Path.GetFileName(filePath),
                sizeKb = Math.Round(bytes.Length / 1024.0, 1),
                dataUrl = $"data:{mime};base64,{Convert.ToBase64String(bytes)}"
            });
        }
        catch
        {
            SendToWeb("toast", new { message = "Görsel okunamadı" });
        }
    }

    private void SaveConvertedImageToDisk(string sourcePath, string targetExt, string dataUrlOrB64)
    {
        try
        {
            int comma = dataUrlOrB64.IndexOf(',');
            string rawB64 = comma >= 0 ? dataUrlOrB64[(comma + 1)..] : dataUrlOrB64;
            byte[] outBytes = Convert.FromBase64String(rawB64);

            string folder = (!string.IsNullOrWhiteSpace(sourcePath) && File.Exists(sourcePath))
                ? (Path.GetDirectoryName(sourcePath) ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))
                : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

            string baseName = !string.IsNullOrWhiteSpace(sourcePath)
                ? Path.GetFileNameWithoutExtension(sourcePath)
                : $"Gorsel_{DateTime.Now:HHmmss}";

            string cleanExt = targetExt.TrimStart('.').ToLowerInvariant();
            string outPath = Path.Combine(folder, $"{baseName}_centik.{cleanExt}");
            int suffix = 1;
            while (File.Exists(outPath))
            {
                outPath = Path.Combine(folder, $"{baseName}_centik_{suffix}.{cleanExt}");
                suffix++;
            }

            File.WriteAllBytes(outPath, outBytes);
            SendToWeb("imageConvertedSaved", new
            {
                outPath,
                outName = Path.GetFileName(outPath),
                sizeKb = Math.Round(outBytes.Length / 1024.0, 1)
            });
        }
        catch
        {
            SendToWeb("toast", new { message = "Dönüştürülen görsel kaydedilemedi" });
        }
    }

    private void OnWindowPreviewDragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = System.Windows.DragDropEffects.None;
            return;
        }

        e.Effects = System.Windows.DragDropEffects.Copy;
        e.Handled = true;
        _oleDragging = true;
        _outsideSince = null;
        _geminiWindow?.HideOverlay();

        if (!_isExpanded)
        {
            _isExpanded = true;
            SendToWeb("stateChange", new { expanded = true, reason = "drag", pinned = _isPinned });
        }

        var pos = e.GetPosition(this);
        string[]? files = e.Data.GetData(System.Windows.DataFormats.FileDrop) as string[];
        string zone = ResolveDropZone(pos, files);

        if (zone != _lastDragZone)
        {
            _lastDragZone = zone;
            bool splitMode = _activeWebTab is not ("apps" or "shelf");
            SendToWeb("dragState", new { active = true, zone, splitMode });
        }
    }

    private void OnWindowPreviewDragLeave(object sender, System.Windows.DragEventArgs e)
    {
        // Actual exit from notch bounds is cleanly tracked by _hitTimer without child-element flicker
    }

    private void OnWindowPreviewDrop(object sender, System.Windows.DragEventArgs e)
    {
        _oleDragging = false;
        string zone = _lastDragZone;
        _lastDragZone = "";
        SendToWeb("dragState", new { active = false, zone = "", splitMode = false });

        if (!e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
            return;

        e.Handled = true;
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is not string[] files || files.Length == 0)
            return;

        var pos = e.GetPosition(this);
        if (string.IsNullOrEmpty(zone))
            zone = ResolveDropZone(pos, files);

        if (zone == "apps")
        {
            int added = 0;
            foreach (var f in files)
            {
                if (File.Exists(f) || Directory.Exists(f))
                {
                    _configService.AddDockApp(f);
                    added++;
                }
            }
            if (added > 0)
            {
                _activeWebTab = "apps";
                SendToWeb("dockUpdated", _configService.Config.DockApps);
                SendToWeb("switchTab", new { tab = "apps" });
                SendToWeb("toast", new { message = $"{added} uygulama / kısayol eklendi" });
            }
        }
        else
        {
            int added = 0;
            foreach (var f in files)
            {
                if (_configService.AddShelfFile(f) != null)
                    added++;
            }
            if (added > 0)
            {
                _activeWebTab = "shelf";
                SendToWeb("shelfUpdated", _configService.Config.ShelfFiles);
                SendToWeb("switchTab", new { tab = "shelf" });
                SendToWeb("toast", new { message = $"{added} dosya rafa eklendi" });
            }
        }
    }

    private string ResolveDropZone(System.Windows.Point pos, string[]? files)
    {
        if (_activeWebTab == "apps") return "apps";
        if (_activeWebTab == "shelf") return "shelf";

        // When dragging from Desktop onto closed notch or other tabs, split Left = Apps, Right = File Shelf
        // (and if near center-left or shortcut files, left half goes to Apps, right half goes to File Shelf)
        bool allAppLike = files != null && files.Length > 0 && files.All(f =>
        {
            string ext = Path.GetExtension(f).ToLowerInvariant();
            return ext is ".exe" or ".lnk" or ".url" or ".appref-ms" or ".bat" or ".cmd";
        });

        double notchCenterX = _currentReportedRect.Left + _currentReportedRect.Width * (allAppLike ? 0.62 : 0.5);
        return pos.X <= notchCenterX ? "apps" : "shelf";
    }

    private void PickDockAppFromDialog()
    {
        _modalOpen = true;
        try
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Çentiğe Eklenecek Uygulama veya Kısayolu Seçin",
                Filter = "Uygulamalar ve Kısayollar (*.exe;*.lnk;*.url;*.bat;*.cmd;*.appref-ms)|*.exe;*.lnk;*.url;*.bat;*.cmd;*.appref-ms|Tüm Dosyalar (*.*)|*.*",
                DereferenceLinks = false,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Multiselect = true
            };
            if (dlg.ShowDialog(this) == true)
            {
                foreach (var file in dlg.FileNames)
                    _configService.AddDockApp(file);

                SendToWeb("dockUpdated", _configService.Config.DockApps);
                SendToWeb("toast", new { message = "Uygulamalara eklendi" });
            }
        }
        finally
        {
            _modalOpen = false;
        }
    }

    private void PickShelfFilesFromDialog()
    {
        _modalOpen = true;
        try
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Dosya Rafına Eklenecek Dosyaları Seçin",
                Filter = "Tüm Dosyalar (*.*)|*.*",
                Multiselect = true
            };
            if (dlg.ShowDialog(this) == true)
            {
                foreach (var file in dlg.FileNames)
                    _configService.AddShelfFile(file);

                SendToWeb("shelfUpdated", _configService.Config.ShelfFiles);
            }
        }
        finally
        {
            _modalOpen = false;
        }
    }

    private void PasteClipboardFilesToShelf()
    {
        try
        {
            if (System.Windows.Clipboard.ContainsFileDropList())
            {
                var list = System.Windows.Clipboard.GetFileDropList();
                bool any = false;
                foreach (string? item in list)
                {
                    if (!string.IsNullOrWhiteSpace(item) && _configService.AddShelfFile(item) != null)
                        any = true;
                }
                if (any)
                    SendToWeb("shelfUpdated", _configService.Config.ShelfFiles);
            }
        }
        catch
        {
        }
    }

    private async void RunScreenColorPicker()
    {
        _modalOpen = true;
        Visibility = Visibility.Hidden;
        await Task.Delay(120);

        try
        {
            var picker = new ColorPickerWindow();
            bool? ok = picker.ShowDialog();
            Visibility = Visibility.Visible;

            if (ok == true && !string.IsNullOrEmpty(picker.PickedHex))
            {
                _lastClipboardText = picker.PickedHex;
                System.Windows.Clipboard.SetText(picker.PickedHex);

                _configService.Config.PickedColors.Remove(picker.PickedHex);
                _configService.Config.PickedColors.Insert(0, picker.PickedHex);
                if (_configService.Config.PickedColors.Count > 12)
                    _configService.Config.PickedColors.RemoveRange(12, _configService.Config.PickedColors.Count - 12);
                _configService.Save();

                _isExpanded = true;
                SendToWeb("colorPicked", new
                {
                    hex = picker.PickedHex,
                    rgb = picker.PickedRgb,
                    colors = _configService.Config.PickedColors
                });
            }
        }
        finally
        {
            Visibility = Visibility.Visible;
            _modalOpen = false;
        }
    }

    private void ExecuteQuickSystemAction(string action)
    {
        switch (action)
        {
            case "caffeine":
                bool active = _sysMonitor.ToggleCaffeine();
                SendToWeb("caffeineChanged", new { active });
                break;

            case "snip":
                LaunchTarget("ms-screenclip:");
                if (!_isPinned) CollapseNotch();
                break;

            case "lock":
                CollapseNotch();
                NativeMethods.LockWorkStation();
                break;

            case "taskmgr":
                LaunchTarget("Taskmgr.exe");
                if (!_isPinned) CollapseNotch();
                break;

            case "settings":
                LaunchTarget("ms-settings:");
                if (!_isPinned) CollapseNotch();
                break;

            case "emptyTrash":
                Task.Run(() =>
                {
                    try
                    {
                        NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null,
                            NativeMethods.SHERB_NOCONFIRMATION | NativeMethods.SHERB_NOPROGRESSUI | NativeMethods.SHERB_NOSOUND);
                    }
                    catch { }
                });
                SendToWeb("toast", new { message = "Geri Dönüşüm Kutusu boşaltıldı" });
                break;

            case "downloads":
                LaunchTarget(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
                if (!_isPinned) CollapseNotch();
                break;
        }
    }

    private static void LaunchTarget(string path, string args = "")
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string ext = Path.GetExtension(path).ToLowerInvariant();

        try
        {
            // .url shortcuts (Steam / Epic Games / Web shortcuts on Desktop)
            if (ext == ".url" && File.Exists(path))
            {
                string? targetUrl = NativeMethods.TryReadIniValue(path, "URL");
                if (!string.IsNullOrWhiteSpace(targetUrl))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = targetUrl,
                        UseShellExecute = true
                    });
                    return;
                }
            }

            var psi = new ProcessStartInfo
            {
                FileName = path,
                Arguments = args,
                UseShellExecute = true
            };

            // Only set WorkingDirectory for direct executables/scripts; NEVER override a .lnk shortcut's internal Start-In directory!
            if (ext is ".exe" or ".bat" or ".cmd" && File.Exists(path))
            {
                psi.WorkingDirectory = Path.GetDirectoryName(path) ?? "";
            }

            Process.Start(psi);
        }
        catch (System.ComponentModel.Win32Exception w32) when (w32.NativeErrorCode == 1223)
        {
            // User cancelled UAC elevation dialog; do nothing
        }
        catch
        {
            // Fallback via Windows Explorer shell launcher for special UWP/shell .lnk shortcuts
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{path}\"",
                    UseShellExecute = true
                });
            }
            catch
            {
            }
        }
    }

    private void ActivateNotificationTarget(string aumid, string appName, string title, string body, string targetPath)
    {
        try
        {
            // 1) Explicit target file / folder / URI (e.g. Phone Wi-Fi Drop file or ms-settings:)
            if (!string.IsNullOrWhiteSpace(targetPath))
            {
                if (File.Exists(targetPath))
                {
                    RevealInExplorer(targetPath);
                    return;
                }
                if (Directory.Exists(targetPath) || targetPath.Contains(":"))
                {
                    LaunchTarget(targetPath);
                    return;
                }
            }

            // 2) Try to find & bring forward an ALREADY OPEN window belonging to this app (so browsers/editors don't open duplicate empty windows!)
            IntPtr existingHwnd = FindMatchingOpenWindow(aumid, appName, title, body);
            if (existingHwnd != IntPtr.Zero)
            {
                NativeMethods.BringWindowToFront(existingHwnd);
                return;
            }

            // 3) Special built-in Windows AUMIDs
            if (aumid.Contains("Windows.Defender.SecurityCenter", StringComparison.OrdinalIgnoreCase))
            {
                LaunchTarget("windowsdefender:");
                return;
            }
            if (aumid.Contains("immersivecontrolpanel", StringComparison.OrdinalIgnoreCase))
            {
                LaunchTarget("ms-settings:");
                return;
            }
            if (aumid.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(aumid))
            {
                LaunchTarget(aumid);
                return;
            }

            // 4) Launch via Windows native shell:AppsFolder\{AUMID} (supports all Store/UWP apps like WhatsApp/Spotify AND Win32 Start Menu apps!)
            if (!string.IsNullOrWhiteSpace(aumid))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"shell:AppsFolder\\{aumid}",
                        UseShellExecute = true
                    });
                    return;
                }
                catch
                {
                }
            }

            // 5) Fallback: search indexed Start Menu apps by DisplayName
            if (!string.IsNullOrWhiteSpace(appName))
            {
                var hit = _searchService.Search(appName, 4).FirstOrDefault(r => r.Kind is "app" or "system");
                if (hit != null && !string.IsNullOrWhiteSpace(hit.Path))
                {
                    LaunchTarget(hit.Path, hit.Arguments);
                }
            }
        }
        catch
        {
        }
    }

    private IntPtr FindMatchingOpenWindow(string aumid, string appName, string notifTitle, string notifBody)
    {
        string normAumid = (aumid ?? "").ToLowerInvariant();
        string normApp = (appName ?? "").ToLowerInvariant();
        string normTitle = (notifTitle ?? "").ToLowerInvariant();
        string normBody = (notifBody ?? "").ToLowerInvariant();

        // Map common AUMIDs & app names to expected process name tokens
        var tokens = new List<string>();
        if (normAumid.Contains("chrome") || normApp.Contains("chrome")) tokens.Add("chrome");
        if (normAumid.Contains("msedge") || normApp.Contains("edge")) tokens.Add("msedge");
        if (normAumid.Contains("brave") || normApp.Contains("brave")) tokens.Add("brave");
        if (normAumid.Contains("opera") || normApp.Contains("opera")) tokens.Add("opera");
        if (normAumid.Contains("firefox") || normApp.Contains("firefox")) tokens.Add("firefox");
        if (normAumid.Contains("spotify") || normApp.Contains("spotify")) tokens.Add("spotify");
        if (normAumid.Contains("whatsapp") || normApp.Contains("whatsapp")) tokens.Add("whatsapp");
        if (normAumid.Contains("telegram") || normApp.Contains("telegram")) tokens.Add("telegram");
        if (normAumid.Contains("discord") || normApp.Contains("discord")) tokens.Add("discord");
        if (normAumid.Contains("visualstudiocode") || normApp.Contains("visual studio code") || normApp == "vs code") tokens.Add("code");
        if (normAumid.Contains("teams") || normApp.Contains("teams")) tokens.Add("ms-teams");
        if (normAumid.Contains("outlook") || normApp.Contains("outlook")) { tokens.Add("olk"); tokens.Add("outlook"); }
        if (normAumid.Contains("steam") || normApp.Contains("steam")) tokens.Add("steam");
        if (normAumid.Contains("vlc") || normApp.Contains("vlc")) tokens.Add("vlc");
        if (normAumid.Contains("snippingtool") || normApp.Contains("ekran alıntısı")) tokens.Add("snippingtool");
        if (normAumid.Contains("nvapp") || normApp.Contains("nvidia")) tokens.Add("nvidia");

        if (tokens.Count == 0 && !string.IsNullOrWhiteSpace(normApp))
        {
            string cleanWord = normApp.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            if (cleanWord.Length >= 3) tokens.Add(cleanWord);
        }

        IntPtr bestHwnd = IntPtr.Zero;
        int bestScore = 0;

        foreach (var (hwnd, procName, winTitle) in NativeMethods.EnumerateVisibleAppWindows())
        {
            if (hwnd == _hwnd) continue;
            string pLow = procName.ToLowerInvariant();
            string wLow = winTitle.ToLowerInvariant();

            int score = 0;
            foreach (var tk in tokens)
            {
                if (pLow == tk || pLow.Contains(tk))
                {
                    score += 50;
                    break;
                }
            }

            // UWP / MSIX apps hosted inside ApplicationFrameHost (e.g. WhatsApp Desktop, Windows Settings)
            if (pLow == "applicationframehost" && !string.IsNullOrWhiteSpace(normApp) && wLow.Contains(normApp))
            {
                score += 65;
            }

            if (score == 0) continue;

            // Bonus score if window title matches notification title or web domain (e.g., WhatsApp / YouTube tab in Chrome)
            if (!string.IsNullOrWhiteSpace(normTitle) && normTitle.Length >= 3 && wLow.Contains(normTitle))
                score += 30;
            if (normBody.Contains("whatsapp") && wLow.Contains("whatsapp"))
                score += 25;
            if (normBody.Contains("youtube") && wLow.Contains("youtube"))
                score += 25;
            if (normBody.Contains("mail.google") && (wLow.Contains("gmail") || wLow.Contains("posta")))
                score += 25;

            if (score > bestScore)
            {
                bestScore = score;
                bestHwnd = hwnd;
            }
        }

        return bestScore >= 50 ? bestHwnd : IntPtr.Zero;
    }

    private static void RevealInExplorer(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            }
            else if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            }
        }
        catch
        {
        }
    }

    private void SendToWeb(string type, object payload)
    {
        if (!_webReady || WebView.CoreWebView2 == null) return;
        try
        {
            string json = JsonSerializer.Serialize(new { type, payload }, JsonOpts);
            WebView.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch
        {
        }
    }

    private GeminiWebWindow GetOrCreateGeminiWindow()
    {
        if (_geminiWindow == null)
        {
            _geminiWindow = new GeminiWebWindow(this, uri => LaunchTarget(uri));
            _geminiWindow.Activated += (_, _) =>
            {
                _geminiHoldOpen = true;
                _hotkeyOpenedAt = DateTime.UtcNow;
            };
        }
        return _geminiWindow;
    }

    private async Task HandleGeminiWebActionAsync(string action)
    {
        var gwWin = GetOrCreateGeminiWindow();
        await gwWin.EnsureInitializedAsync(_configService.Config.Settings.GeminiWebZoom);

        var browser = gwWin.Browser;
        if (browser.CoreWebView2 == null) return;

        switch (action)
        {
            case "back":
                if (browser.CoreWebView2.CanGoBack)
                    browser.CoreWebView2.GoBack();
                break;

            case "reload":
                browser.CoreWebView2.Reload();
                break;

            case "home":
                browser.CoreWebView2.Navigate("https://gemini.google.com/app");
                break;

            case "zoomIn":
                browser.ZoomFactor = Math.Clamp(browser.ZoomFactor + 0.08, 0.6, 1.25);
                _configService.Config.Settings.GeminiWebZoom = Math.Round(browser.ZoomFactor, 2);
                _configService.Save();
                break;

            case "zoomOut":
                browser.ZoomFactor = Math.Clamp(browser.ZoomFactor - 0.08, 0.6, 1.25);
                _configService.Config.Settings.GeminiWebZoom = Math.Round(browser.ZoomFactor, 2);
                _configService.Save();
                break;

            case "openExternal":
                LaunchTarget(browser.CoreWebView2.Source ?? "https://gemini.google.com/app");
                break;
        }
    }

    private async void RunScreenOcr()
    {
        _modalOpen = true;
        _geminiWindow?.HideOverlay();
        Visibility = Visibility.Hidden;
        await Task.Delay(110);

        ScreenOcrWindow? ocrWin = null;
        try
        {
            ocrWin = new ScreenOcrWindow();
            bool? ok = ocrWin.ShowDialog();
            Visibility = Visibility.Visible;

            if (ok == true)
            {
                string text = await ocrWin.ExtractTextAndDisposeAsync();
                ocrWin = null;

                _hiddenForFullscreen = false;
                Opacity = 1.0;
                _isExpanded = true;
                _hotkeyOpen = true;
                _hotkeyOpenedAt = DateTime.UtcNow;

                if (!string.IsNullOrWhiteSpace(text))
                {
                    _lastClipboardText = text;
                    System.Windows.Clipboard.SetText(text);
                    SendToWeb("ocrCompleted", new { ok = true, text });
                }
                else
                {
                    SendToWeb("ocrCompleted", new { ok = false, text = "" });
                }
            }
            else
            {
                ocrWin.DisposeBitmap();
                ocrWin = null;
            }
        }
        finally
        {
            ocrWin?.DisposeBitmap();
            Visibility = Visibility.Visible;
            _modalOpen = false;
        }
    }

    private void ToggleTargetWindowTopmost(IntPtr target)
    {
        var (ok, isTop, title) = NativeMethods.ToggleWindowTopmost(target);
        if (!ok)
        {
            SendToWeb("toast", new { message = "Sabitlenecek aktif pencere bulunamadı" });
            return;
        }

        string shortTitle = title.Length > 26 ? title[..26] + "…" : title;
        SendToWeb("capsuleAlert", new
        {
            kind = "pin",
            title = isTop ? $"Üste Sabitlendi: {shortTitle}" : $"Sabitleme Kaldırıldı: {shortTitle}",
            subtitle = "Pencere",
            active = isTop
        });
        SendToWeb("toast", new
        {
            message = isTop ? $"📌 '{shortTitle}' her zaman üstte" : $"'{shortTitle}' normal moda döndü"
        });
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY)
        {
            int hkId = wParam.ToInt32();
            if (hkId == HOTKEY_ID_SEARCH)
            {
                _hiddenForFullscreen = false;
                Opacity = 1.0;
                ExpandForSearchHotkey();
                handled = true;
            }
            else if (hkId == HOTKEY_ID_GEMINI)
            {
                _hiddenForFullscreen = false;
                Opacity = 1.0;
                ExpandForGeminiHotkey();
                handled = true;
            }
            else if (hkId == HOTKEY_ID_TOPMOST)
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (!NativeMethods.IsExternalAppWindow(fg))
                    fg = _lastExternalHwnd;
                ToggleTargetWindowTopmost(fg);
                handled = true;
            }
            else if (hkId == HOTKEY_ID_OCR)
            {
                RunScreenOcr();
                handled = true;
            }
            else if (hkId == HOTKEY_ID_SCREENREC)
            {
                if (_configService.Config.Settings.EnableScreenRecorder)
                {
                    SendToWeb("hotkeyToggleScreenRec", new { });
                }
                handled = true;
            }
            else if (hkId == HOTKEY_ID_PIPNOTE)
            {
                SpawnFloatingNoteWindow("Hızlı Not", _configService.Config.QuickNotes, syncQuickNotes: true);
                handled = true;
            }
            else if (hkId == HOTKEY_ID_VAULT)
            {
                ExpandForVaultHotkey();
                handled = true;
            }
        }
        else if (msg == NativeMethods.WM_DEVICECHANGE)
        {
            int code = wParam.ToInt32();
            if ((code == 0x8000 || code == 0x8004 || code == 0x0007) &&
                (DateTime.UtcNow - _lastDeviceAlertUtc).TotalSeconds > 3.0)
            {
                _lastDeviceAlertUtc = DateTime.UtcNow;
                if (_configService.Config.Settings.CapsuleNotifications && !_hiddenForFullscreen)
                {
                    string lbl = code == 0x8004 ? "Cihaz Çıkarıldı" : "Donanım / Cihaz Bağlandı";
                    SendToWeb("capsuleAlert", new
                    {
                        kind = "usb",
                        title = lbl,
                        subtitle = "Sistem",
                        active = code != 0x8004
                    });
                }
            }
        }
        else if (msg == WM_CLIPBOARDUPDATE)
        {
            CaptureClipboardText();
        }
        return IntPtr.Zero;
    }

    private void CaptureClipboardText()
    {
        try
        {
            if (!System.Windows.Clipboard.ContainsText()) return;
            string text = System.Windows.Clipboard.GetText().Trim();
            if (string.IsNullOrWhiteSpace(text) || text.Length > 4000) return;
            if (text == _lastClipboardText) return;
            _lastClipboardText = text;

            var hist = _configService.Config.ClipboardHistory;
            var existing = hist.FirstOrDefault(x => x.Text == text);
            bool wasPinned = existing?.Pinned ?? false;
            if (existing != null) hist.Remove(existing);

            hist.Insert(0, new ClipboardEntry
            {
                Text = text,
                Timestamp = DateTime.Now.ToString("HH:mm"),
                Pinned = wasPinned
            });

            // Keep max 25 items while keeping pinned entries
            while (hist.Count > 25)
            {
                var unpinned = hist.LastOrDefault(x => !x.Pinned);
                if (unpinned != null) hist.Remove(unpinned);
                else break;
            }

            _configService.Save();
            SendToWeb("clipboardUpdated", hist);
        }
        catch
        {
        }
    }

    private void SetupTrayIcon()
    {
        var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(System.Drawing.Color.Transparent);
            using var bgBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 16, 16, 22));
            using var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, 139, 92, 246), 2.5f);
            g.FillEllipse(bgBrush, 2, 2, 28, 28);
            g.DrawEllipse(pen, 2, 2, 28, 28);
            using var pillBrush = new SolidBrush(System.Drawing.Color.White);
            g.FillRectangle(pillBrush, 8, 12, 16, 8);
        }

        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Çentiği Aç", null, (_, _) => Dispatcher.Invoke(() =>
        {
            _isExpanded = true;
            _hotkeyOpen = true;
            _hotkeyOpenedAt = DateTime.UtcNow;
            SendToWeb("stateChange", new { expanded = true, reason = "tray", pinned = _isPinned });
        }));
        menu.Items.Add("Ayarlar Penceresi", null, (_, _) => Dispatcher.Invoke(async () => await OpenSettingsWindowAsync()));
        menu.Items.Add("Hızlı Arama (Alt + Space)", null, (_, _) => Dispatcher.Invoke(ExpandForSearchHotkey));
        menu.Items.Add("Gemini Sohbet (Alt + G)", null, (_, _) => Dispatcher.Invoke(ExpandForGeminiHotkey));
        menu.Items.Add("Ekrandan Yazı Kopyala / OCR (Ctrl + Alt + O)", null, (_, _) => Dispatcher.Invoke(RunScreenOcr));
        menu.Items.Add("Sabitle / Sabitlemeyi Kaldır", null, (_, _) => Dispatcher.Invoke(() =>
        {
            _isPinned = !_isPinned;
            if (_isPinned) _isExpanded = true;
            SendToWeb("stateChange", new { expanded = _isExpanded, reason = "tray", pinned = _isPinned });
            SendToWeb("pinChanged", new { pinned = _isPinned });
        }));
        menu.Items.Add("Konumu Ortala / Sıfırla", null, (_, _) => Dispatcher.Invoke(() =>
        {
            _configService.Config.Settings.HorizontalOffset = 0;
            _configService.Save();
            PositionOnSelectedMonitor();
            SendToWeb("settingsUpdated", _configService.Config.Settings);
        }));
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Çıkış", null, (_, _) => Dispatcher.Invoke(Close));

        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Text = "Çentik — Windows Dynamic Island (Alt + Space)",
            Icon = System.Drawing.Icon.FromHandle(bmp.GetHicon()),
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(ExpandForSearchHotkey);
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _hitTimer.Stop();
        _telemetryTimer.Stop();
        _spectrumTimer.Stop();

        // Restore OS toast banner visibility when Centik exits so user doesn't miss notifications while Centik is closed
        _winNotifService.Dispose();
        _spectrumService.Dispose();
        _screenTimeService.Save();
        _shareServer.Dispose();

        CloseAllPipWindows();

        if (_hwnd != IntPtr.Zero)
        {
            int[] allIds = { HOTKEY_ID_SEARCH, HOTKEY_ID_GEMINI, HOTKEY_ID_TOPMOST, HOTKEY_ID_OCR, HOTKEY_ID_SCREENREC, HOTKEY_ID_PIPNOTE, HOTKEY_ID_VAULT };
            foreach (int id in allIds)
                NativeMethods.UnregisterHotKey(_hwnd, id);
            RemoveClipboardFormatListener(_hwnd);
        }

        if (_voiceNoteService.IsRecording)
            _voiceNoteService.StopAndSaveRecording();

        if (_sysMonitor.CaffeineActive)
            NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS);

        _audioBrightness.Dispose();
        try { _geminiWindow?.Close(); } catch { }
        try { _settingsWindow?.DestroyWindow(); } catch { }

        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
    }
}
