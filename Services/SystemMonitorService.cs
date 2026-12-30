using System;
using System.IO;
using System.Net.NetworkInformation;
using Centik.Models;

namespace Centik.Services;

public class SystemMonitorService
{
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private long _prevRxBytes;
    private long _prevTxBytes;
    private DateTime _prevNetTime = DateTime.UtcNow;
    private bool _caffeineActive;
    private int _cachedBrightness = 100;
    private DateTime _lastBrightnessPoll = DateTime.MinValue;

    private readonly AudioBrightnessService _audioBrightness;

    public SystemMonitorService(AudioBrightnessService audioBrightness)
    {
        _audioBrightness = audioBrightness;
        SampleCpu();
        (_prevRxBytes, _prevTxBytes) = ReadNetworkBytes();
    }

    public bool CaffeineActive => _caffeineActive;

    public bool ToggleCaffeine()
    {
        _caffeineActive = !_caffeineActive;
        if (_caffeineActive)
        {
            NativeMethods.SetThreadExecutionState(
                NativeMethods.ES_CONTINUOUS | NativeMethods.ES_SYSTEM_REQUIRED | NativeMethods.ES_DISPLAY_REQUIRED);
        }
        else
        {
            NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS);
        }
        return _caffeineActive;
    }

    public SystemStatsDto GetStats()
    {
        int cpu = SampleCpu();
        var (ramPct, ramUsed, ramTotal) = ReadMemory();
        var (diskPct, diskFreeGb, diskTotalGb) = ReadDisk();
        var (downKbps, upKbps, netType) = SampleNetwork();
        var (hasBat, batPct, charging) = ReadBattery();
        var (vol, muted) = _audioBrightness.GetAudioState();

        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        string uptimeTxt = up.TotalDays >= 1
            ? $"{(int)up.TotalDays}g {up.Hours}sa"
            : $"{(int)up.TotalHours}sa {up.Minutes}dk";

        if ((DateTime.UtcNow - _lastBrightnessPoll).TotalSeconds > 5)
        {
            _cachedBrightness = _audioBrightness.GetBrightness();
            _lastBrightnessPoll = DateTime.UtcNow;
        }

        return new SystemStatsDto
        {
            CpuPercent = cpu,
            CpuCores = Environment.ProcessorCount,
            UptimeText = uptimeTxt,
            RamPercent = ramPct,
            RamUsedGb = ramUsed,
            RamTotalGb = ramTotal,
            DiskPercent = diskPct,
            DiskFreeGb = diskFreeGb,
            DiskTotalGb = diskTotalGb,
            NetDownKbps = downKbps,
            NetUpKbps = upKbps,
            NetType = netType,
            HasBattery = hasBat,
            BatteryPercent = batPct,
            IsCharging = charging,
            VolumePercent = vol,
            IsMuted = muted,
            BrightnessPercent = _cachedBrightness,
            CaffeineActive = _caffeineActive
        };
    }

    public void NotifyBrightnessChanged(int percent)
    {
        _cachedBrightness = percent;
        _lastBrightnessPoll = DateTime.UtcNow;
    }

    private int SampleCpu()
    {
        if (!NativeMethods.GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
            return 0;

        ulong idle = idleFt.ToUInt64();
        ulong kernel = kernelFt.ToUInt64();
        ulong user = userFt.ToUInt64();

        ulong idleDiff = idle - _prevIdle;
        ulong kernelDiff = kernel - _prevKernel;
        ulong userDiff = user - _prevUser;

        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;

        ulong total = kernelDiff + userDiff;
        if (total == 0) return 0;

        double busy = (double)(total - idleDiff) / total * 100.0;
        return (int)Math.Clamp(Math.Round(busy), 0, 100);
    }

    private static (int Percent, double UsedGb, double TotalGb) ReadMemory()
    {
        var mem = new NativeMethods.MEMORYSTATUSEX();
        if (!NativeMethods.GlobalMemoryStatusEx(mem) || mem.ullTotalPhys == 0)
            return (0, 0, 0);

        double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
        double availGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
        double usedGb = Math.Max(0, totalGb - availGb);
        return ((int)mem.dwMemoryLoad, Math.Round(usedGb, 1), Math.Round(totalGb, 1));
    }

    private static (int Percent, double FreeGb, double TotalGb) ReadDisk()
    {
        try
        {
            string sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var drive = new DriveInfo(sysRoot);
            if (!drive.IsReady || drive.TotalSize <= 0) return (0, 0, 0);
            double totalGb = drive.TotalSize / (1024.0 * 1024.0 * 1024.0);
            double freeGb = drive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
            double used = drive.TotalSize - drive.TotalFreeSpace;
            int pct = (int)Math.Round(used / drive.TotalSize * 100.0);
            return (pct, Math.Round(freeGb, 1), Math.Round(totalGb, 0));
        }
        catch
        {
            return (0, 0, 0);
        }
    }

    private (double DownKbps, double UpKbps, string NetType) SampleNetwork()
    {
        var now = DateTime.UtcNow;
        double sec = (now - _prevNetTime).TotalSeconds;
        var (rx, tx, netType) = ReadNetworkBytesWithType();

        if (sec <= 0.2 || _prevRxBytes == 0)
        {
            _prevRxBytes = rx;
            _prevTxBytes = tx;
            _prevNetTime = now;
            return (0, 0, netType);
        }

        double downKbps = Math.Max(0, (rx - _prevRxBytes) / 1024.0 / sec);
        double upKbps = Math.Max(0, (tx - _prevTxBytes) / 1024.0 / sec);

        _prevRxBytes = rx;
        _prevTxBytes = tx;
        _prevNetTime = now;

        return (Math.Round(downKbps, 1), Math.Round(upKbps, 1), netType);
    }

    private static (long Rx, long Tx) ReadNetworkBytes()
    {
        var (rx, tx, _) = ReadNetworkBytesWithType();
        return (rx, tx);
    }

    private static (long Rx, long Tx, string NetType) ReadNetworkBytesWithType()
    {
        long rx = 0, tx = 0;
        string netType = "Çevrimdışı";
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;

                if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                    netType = "Wi-Fi";
                else if (netType == "Çevrimdışı")
                    netType = "Ethernet";

                var stats = ni.GetIPv4Statistics();
                rx += stats.BytesReceived;
                tx += stats.BytesSent;
            }
        }
        catch
        {
        }
        return (rx, tx, netType);
    }

    private static (bool HasBattery, int Percent, bool IsCharging) ReadBattery()
    {
        try
        {
            var ps = System.Windows.Forms.SystemInformation.PowerStatus;
            bool hasBat = (ps.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0
                          && ps.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.Unknown;
            if (!hasBat) return (false, 100, false);

            int pct = (int)Math.Clamp(Math.Round(ps.BatteryLifePercent * 100f), 0, 100);
            bool charging = ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
            return (true, pct, charging);
        }
        catch
        {
            return (false, 100, false);
        }
    }
}
