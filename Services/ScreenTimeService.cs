using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using Centik.Models;

namespace Centik.Services;

public class ScreenTimeService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    private sealed class DailyStore
    {
        public string DateIso { get; set; } = "";
        public Dictionary<string, int> AppSeconds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> AppExePaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly string _storePath;
    private DailyStore _store = new();
    private int _ticksSinceSave;

    public ScreenTimeService()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Centik");
        Directory.CreateDirectory(dir);
        _storePath = Path.Combine(dir, "screentime.json");
        Load();
    }

    public int GetIdleSeconds()
    {
        try
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            if (GetLastInputInfo(ref info))
            {
                uint elapsedMs = unchecked((uint)Environment.TickCount - info.dwTime);
                return (int)(elapsedMs / 1000);
            }
        }
        catch
        {
        }
        return 0;
    }

    public void TickSecond()
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (_store.DateIso != today)
        {
            _store = new DailyStore { DateIso = today };
        }

        // Pause counting when user has been idle > 3 minutes
        if (GetIdleSeconds() > 180) return;

        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero) return;

        NativeMethods.GetWindowThreadProcessId(fg, out uint pidU);
        int pid = (int)pidU;
        if (pid <= 4 || pid == Environment.ProcessId) return;

        try
        {
            using var proc = Process.GetProcessById(pid);
            string raw = proc.ProcessName;
            if (string.IsNullOrWhiteSpace(raw)) return;
            if (raw is "explorer" or "SearchHost" or "ShellExperienceHost" or "StartMenuExperienceHost" or "LockApp")
                return;

            string friendly = raw.ToLowerInvariant() switch
            {
                "chrome" => "Google Chrome",
                "msedge" => "Microsoft Edge",
                "spotify" => "Spotify",
                "discord" => "Discord",
                "code" => "VS Code",
                "firefox" => "Firefox",
                "vlc" => "VLC Player",
                _ => char.ToUpperInvariant(raw[0]) + raw[1..]
            };

            _store.AppSeconds[friendly] = (_store.AppSeconds.TryGetValue(friendly, out int cur) ? cur : 0) + 1;

            if (!_store.AppExePaths.ContainsKey(friendly))
            {
                try
                {
                    string? exe = proc.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(exe))
                        _store.AppExePaths[friendly] = exe;
                }
                catch { }
            }

            _ticksSinceSave++;
            if (_ticksSinceSave >= 30)
            {
                _ticksSinceSave = 0;
                Save();
            }
        }
        catch
        {
        }
    }

    public (string TotalText, List<ScreenTimeItemDto> TopApps) GetTodaySummary(int maxItems = 5)
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (_store.DateIso != today)
            return ("0 dk", new List<ScreenTimeItemDto>());

        int totalSec = _store.AppSeconds.Values.Sum();
        var top = _store.AppSeconds
            .OrderByDescending(kv => kv.Value)
            .Take(maxItems)
            .ToList();

        int maxSec = top.Count > 0 ? Math.Max(1, top[0].Value) : 1;
        var list = top.Select(kv =>
        {
            string? icon = null;
            if (_store.AppExePaths.TryGetValue(kv.Key, out var exe) && File.Exists(exe))
                icon = NativeMethods.GetIconBase64(exe, false);

            return new ScreenTimeItemDto
            {
                AppName = kv.Key,
                Seconds = kv.Value,
                FormattedTime = FormatDuration(kv.Value),
                PercentOfTop = (int)Math.Clamp(Math.Round((double)kv.Value / maxSec * 100.0), 6, 100),
                IconBase64 = icon
            };
        }).ToList();

        return (FormatDuration(totalSec), list);
    }

    private static string FormatDuration(int sec)
    {
        if (sec < 60) return $"{sec} sn";
        int mins = sec / 60;
        if (mins < 60) return $"{mins} dk";
        int hrs = mins / 60;
        int remM = mins % 60;
        return $"{hrs}sa {remM}dk";
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_storePath))
            {
                var loaded = JsonSerializer.Deserialize<DailyStore>(File.ReadAllText(_storePath));
                if (loaded != null && loaded.DateIso == DateTime.Now.ToString("yyyy-MM-dd"))
                {
                    _store = loaded;
                    return;
                }
            }
        }
        catch { }

        _store = new DailyStore { DateIso = DateTime.Now.ToString("yyyy-MM-dd") };
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(_storePath, JsonSerializer.Serialize(_store));
        }
        catch { }
    }
}
