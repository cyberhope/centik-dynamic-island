using System;
using System.Collections.Generic;

namespace Centik.Models;

public class AppConfig
{
    public List<DockAppItem> DockApps { get; set; } = new();
    public List<ShelfFileItem> ShelfFiles { get; set; } = new();
    public List<ClipboardEntry> ClipboardHistory { get; set; } = new();
    public string QuickNotes { get; set; } = "";
    public List<TodoItem> Todos { get; set; } = new();
    public List<ReminderItem> Reminders { get; set; } = new();
    public List<CalendarEventItem> CalendarEvents { get; set; } = new();
    public List<SnippetItem> QuickSnippets { get; set; } = new();
    public string VaultPinHash { get; set; } = "";
    public string VaultEncryptedData { get; set; } = "";
    public List<string> PickedColors { get; set; } = new();
    public int WaterCountToday { get; set; } = 0;
    public string WaterDateIso { get; set; } = "";
    public NotchSettings Settings { get; set; } = new();
}

public class SnippetItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
}

public class ScreenTimeItemDto
{
    public string AppName { get; set; } = "";
    public int Seconds { get; set; }
    public string FormattedTime { get; set; } = "";
    public int PercentOfTop { get; set; }
    public string? IconBase64 { get; set; }
}

public class CalendarEventItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string DateIso { get; set; } = ""; // YYYY-MM-DD
    public string Title { get; set; } = "";
    public string Note { get; set; } = "";
    public bool HasAlarm { get; set; } = true;
    public string TimeHHmm { get; set; } = "09:00";
    public bool Triggered { get; set; } = false;
}

public class ReminderItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public string TimeHHmm { get; set; } = "18:00";
    public bool Enabled { get; set; } = true;
    public string LastTriggeredDate { get; set; } = "";
}

public class VoiceNoteDto
{
    public string FileName { get; set; } = "";
    public string FullPath { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public string SizeText { get; set; } = "";
    public string TranscriptText { get; set; } = "";
}

public class AppAudioSessionDto
{
    public int ProcessId { get; set; }
    public string Name { get; set; } = "";
    public int VolumePercent { get; set; }
    public bool IsMuted { get; set; }
    public string? IconBase64 { get; set; }
}

public class NetDiagDto
{
    public long PingMs { get; set; } = -1;
    public string LocalIp { get; set; } = "-";
    public string NetType { get; set; } = "-";
}

public class DockAppItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string? IconBase64 { get; set; }
}

public class ShelfFileItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string SizeText { get; set; } = "";
    public bool IsDirectory { get; set; }
    public string? IconBase64 { get; set; }
    public string AddedAt { get; set; } = DateTime.Now.ToString("HH:mm");
}

public class ClipboardEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public string Timestamp { get; set; } = DateTime.Now.ToString("HH:mm");
    public bool Pinned { get; set; }
}

public class TodoItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

public class NotchSettings
{
    public int MonitorIndex { get; set; } = 0;
    public int HorizontalOffset { get; set; } = 0; // -100 (Far Left) .. 0 (Center) .. +100 (Far Right)
    public string AccentColor { get; set; } = "auto";
    public string FontStyle { get; set; } = "neotech"; // neotech, cyber, editorial, avantgarde
    public string CompactSize { get; set; } = "medium"; // small, medium, large
    public double Opacity { get; set; } = 0.96;
    public bool AutoStart { get; set; } = false;
    public bool ShowClockInCompact { get; set; } = true;
    public bool ShowStatsInCompact { get; set; } = false;
    public bool ShowCpuInCompact { get; set; } = false;
    public bool AmbientGlow { get; set; } = true;
    public string WeatherCity { get; set; } = "İstanbul";
    public double WeatherLat { get; set; } = 41.0082;
    public double WeatherLon { get; set; } = 28.9784;
    public bool AutoWeatherLocation { get; set; } = false;
    public string GeminiMode { get; set; } = "web"; // "web" (Google Account default) or "api"
    public string GeminiApiKey { get; set; } = "";
    public string GeminiModel { get; set; } = "gemini-2.5-flash";
    public double GeminiWebZoom { get; set; } = 0.85;
    public int GeminiHeight { get; set; } = 580;
    public int GeminiWidth { get; set; } = 720;
    public bool AutoHideFullscreen { get; set; } = true;
    public bool CapsuleNotifications { get; set; } = true;
    public bool WheelVolumeOnCompact { get; set; } = true;
    public bool EnableWinNotifications { get; set; } = true;
    public bool SuppressWinPopups { get; set; } = true;
    public bool EnableLiveLyrics { get; set; } = true;
    public bool LyricsInCompact { get; set; } = false;
    public bool EnableProfiles { get; set; } = true;
    public bool EnableProcessHunter { get; set; } = true;
    public bool EnableImageConverter { get; set; } = true;
    public bool EnableRealSpectrum { get; set; } = true;
    public bool EnableSongChangePopup { get; set; } = true;
    public string NotchSkin { get; set; } = "obsidian"; // obsidian, glass, rgb, oled, matrix
    public bool EnableWifiDrop { get; set; } = true;
    public bool EnableAmbientMixer { get; set; } = true;
    public bool EnableVaultSnippets { get; set; } = true;
    public bool EnableScreenTime { get; set; } = true;
    public bool EnableScreenRecorder { get; set; } = true;
    public bool AutoNightDimEnabled { get; set; } = false;
    public string AutoNightTimeHHmm { get; set; } = "23:00";
    public int AutoNightBrightness { get; set; } = 55;
    public int AutoLockIdleMinutes { get; set; } = 0; // 0 = disabled, e.g. 15, 30, 60
    public bool EnableBluetoothCapsule { get; set; } = true;
    public bool EnableFloatingPip { get; set; } = true;

    // Modular In-Notch Card Widgets (All OFF by default; user enables desired ones in Settings -> Çentik Widget'ları)
    public bool WidgetControl { get; set; } = false;
    public bool WidgetMarket { get; set; } = false;
    public bool WidgetForecast { get; set; } = false;
    public bool WidgetQuickAi { get; set; } = false;
    public bool WidgetAgenda { get; set; } = false;
    public bool WidgetNews { get; set; } = false;
    public bool WidgetSports { get; set; } = false;
    public bool WidgetWellness { get; set; } = false;
    public List<string> WidgetOrder { get; set; } = new()
    {
        "control", "market", "forecast", "quickai", "agenda", "news", "sports", "wellness"
    };
    public string WidgetNewsCategory { get; set; } = "tech"; // tech, general, github
    public string WidgetSportsTeam { get; set; } = "Tümü";
    public int WidgetWaterGoal { get; set; } = 8;

    public List<HotkeyBindingDto> Hotkeys { get; set; } = new();
}

public class WidgetNewsItemDto
{
    public string Title { get; set; } = "";
    public string Source { get; set; } = "";
    public string Url { get; set; } = "";
    public string TimeText { get; set; } = "";
}

public class WidgetMatchItemDto
{
    public string League { get; set; } = "";
    public string HomeTeam { get; set; } = "";
    public string AwayTeam { get; set; } = "";
    public string ScoreText { get; set; } = "- : -";
    public string StatusText { get; set; } = "";
    public bool IsLive { get; set; }
    public bool IsFavorite { get; set; }
}

public class BluetoothDeviceDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public bool IsConnected { get; set; }
    public int BatteryPercent { get; set; } = -1;
    public string Kind { get; set; } = "device"; // headphones, gamepad, input, phone, device
}

public class HotkeyBindingDto
{
    public string ActionId { get; set; } = "";
    public string Label { get; set; } = "";
    public uint Modifiers { get; set; } // MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4
    public uint VirtualKey { get; set; } // 0 = disabled
    public string DisplayText { get; set; } = "";
}

public class NotchNotificationDto
{
    public uint Id { get; set; }
    public string AppName { get; set; } = "";
    public string AppUserModelId { get; set; } = "";
    public string TargetPath { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string TimeText { get; set; } = "";
    public string? IconBase64 { get; set; }
}

public class HeavyProcessDto
{
    public int ProcessId { get; set; }
    public string Name { get; set; } = "";
    public double CpuPercent { get; set; }
    public double RamMb { get; set; }
    public string? IconBase64 { get; set; }
}

public class MediaStateDto
{
    public bool HasMedia { get; set; }
    public bool IsPlaying { get; set; }
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public string SourceApp { get; set; } = "";
    public string SourceAumid { get; set; } = "";
    public double PositionSec { get; set; }
    public double DurationSec { get; set; }
    public string? ThumbnailBase64 { get; set; }
}

public class SystemStatsDto
{
    public int CpuPercent { get; set; }
    public int CpuCores { get; set; }
    public string UptimeText { get; set; } = "";
    public int RamPercent { get; set; }
    public double RamUsedGb { get; set; }
    public double RamTotalGb { get; set; }
    public int DiskPercent { get; set; }
    public double DiskFreeGb { get; set; }
    public double DiskTotalGb { get; set; }
    public double NetDownKbps { get; set; }
    public double NetUpKbps { get; set; }
    public string NetType { get; set; } = "Ağ";
    public int BatteryPercent { get; set; }
    public bool HasBattery { get; set; }
    public bool IsCharging { get; set; }
    public int VolumePercent { get; set; }
    public bool IsMuted { get; set; }
    public int BrightnessPercent { get; set; } = 100;
    public bool CaffeineActive { get; set; }
}

public class SearchResultDto
{
    public string Name { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string Path { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string Kind { get; set; } = "file"; // app, system, folder, file
    public string? IconBase64 { get; set; }
}

public class MonitorInfoDto
{
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public bool IsPrimary { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}
