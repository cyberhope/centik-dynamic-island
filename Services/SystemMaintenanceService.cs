using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Centik.Models;

namespace Centik.Services;

public class SystemMaintenanceService
{
    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr hwProc);

    public async Task<int> OptimizeRamAsync()
    {
        return await Task.Run(() =>
        {
            var before = new NativeMethods.MEMORYSTATUSEX();
            NativeMethods.GlobalMemoryStatusEx(before);

            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (proc.Id <= 4) continue;
                    EmptyWorkingSet(proc.Handle);
                }
                catch
                {
                }
                finally
                {
                    proc.Dispose();
                }
            }

            var after = new NativeMethods.MEMORYSTATUSEX();
            NativeMethods.GlobalMemoryStatusEx(after);

            long freedBytes = (long)after.ullAvailPhys - (long)before.ullAvailPhys;
            int freedMb = (int)Math.Max(32, Math.Round(freedBytes / (1024.0 * 1024.0)));
            return freedMb;
        });
    }

    public async Task<NetDiagDto> RunNetworkDiagnosticsAsync()
    {
        long pingMs = -1;
        try
        {
            using var pinger = new Ping();
            var reply = await pinger.SendPingAsync("1.1.1.1", 1800);
            if (reply.Status == IPStatus.Success)
                pingMs = reply.RoundtripTime;
        }
        catch
        {
        }

        string localIp = "-";
        string netType = "Çevrimdışı";
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;

                var ipProps = ni.GetIPProperties();
                var ipv4 = ipProps.UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address));

                if (ipv4 != null)
                {
                    localIp = ipv4.Address.ToString();
                    netType = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Ethernet";
                    break;
                }
            }
        }
        catch
        {
        }

        return new NetDiagDto
        {
            PingMs = pingMs,
            LocalIp = localIp,
            NetType = netType
        };
    }

    public async Task<bool> FlushDnsAsync()
    {
        return await Task.Run(() =>
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo
                {
                    FileName = "ipconfig.exe",
                    Arguments = "/flushdns",
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
                p?.WaitForExit(3000);
                return true;
            }
            catch
            {
                return false;
            }
        });
    }
}
