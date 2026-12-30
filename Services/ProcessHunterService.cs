using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Centik.Models;

namespace Centik.Services;

public class ProcessHunterService
{
    private Dictionary<int, (TimeSpan CpuTime, DateTime SampledUtc)> _prevSamples = new();

    public List<HeavyProcessDto> GetTopHeavyProcesses(int count = 6)
    {
        var now = DateTime.UtcNow;
        var nextSamples = new Dictionary<int, (TimeSpan CpuTime, DateTime SampledUtc)>();
        var list = new List<HeavyProcessDto>();
        int cores = Math.Max(1, Environment.ProcessorCount);
        int selfPid = Environment.ProcessId;

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                int pid = proc.Id;
                if (pid <= 4 || pid == selfPid) continue;

                string name = proc.ProcessName;
                if (name.Equals("Idle", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("System", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Memory Compression", StringComparison.OrdinalIgnoreCase))
                    continue;

                double ramMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 0);
                if (ramMb < 25) continue;

                double cpuPct = 0;
                try
                {
                    var totalCpu = proc.TotalProcessorTime;
                    nextSamples[pid] = (totalCpu, now);

                    if (_prevSamples.TryGetValue(pid, out var prev))
                    {
                        double elapsedMs = (now - prev.SampledUtc).TotalMilliseconds;
                        if (elapsedMs > 200)
                        {
                            double cpuDeltaMs = (totalCpu - prev.CpuTime).TotalMilliseconds;
                            cpuPct = Math.Clamp(Math.Round(cpuDeltaMs / (elapsedMs * cores) * 100.0, 1), 0, 100);
                        }
                    }
                }
                catch
                {
                }

                list.Add(new HeavyProcessDto
                {
                    ProcessId = pid,
                    Name = name,
                    CpuPercent = cpuPct,
                    RamMb = ramMb
                });
            }
            catch
            {
            }
            finally
            {
                proc.Dispose();
            }
        }

        _prevSamples = nextSamples;

        // Group multi-process apps (like Chrome/Edge/WebView2) or pick top processes and lazily hydrate icons for top N
        var top = list
            .OrderByDescending(p => p.CpuPercent * 18.0 + p.RamMb)
            .Take(count)
            .ToList();

        foreach (var item in top)
        {
            try
            {
                using var p = Process.GetProcessById(item.ProcessId);
                string? exe = p.MainModule?.FileName;
                if (!string.IsNullOrEmpty(exe))
                    item.IconBase64 = NativeMethods.GetIconBase64(exe, false);
            }
            catch
            {
            }
        }

        return top;
    }

    public bool KillProcess(int pid)
    {
        try
        {
            if (pid <= 4 || pid == Environment.ProcessId) return false;
            using var p = Process.GetProcessById(pid);
            p.Kill();
            return true;
        }
        catch
        {
            return false;
        }
    }
}
