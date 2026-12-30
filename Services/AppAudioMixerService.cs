using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Centik.Models;

namespace Centik.Services;

public class AppAudioMixerService
{
    public List<AppAudioSessionDto> GetActiveSessions()
    {
        var result = new Dictionary<int, AppAudioSessionDto>();
        try
        {
            var mgr = GetSessionManager2();
            if (mgr == null) return new List<AppAudioSessionDto>();

            mgr.GetSessionEnumerator(out var enumerator);
            if (enumerator == null) return new List<AppAudioSessionDto>();

            enumerator.GetCount(out int count);
            int selfPid = Environment.ProcessId;

            for (int i = 0; i < count; i++)
            {
                enumerator.GetSession(i, out var ctl);
                if (ctl is not IAudioSessionControl2 ctl2) continue;

                ctl2.GetProcessId(out uint pidU);
                int pid = (int)pidU;
                if (pid <= 0 || pid == selfPid) continue;

                ctl.GetState(out int state);
                // 0 = Inactive, 1 = Active, 2 = Expired
                if (state == 2) continue;

                if (ctl is not ISimpleAudioVolume vol) continue;
                vol.GetMasterVolume(out float level);
                vol.GetMute(out bool muted);

                if (result.ContainsKey(pid)) continue;

                string appName = "";
                string? exePath = null;
                try
                {
                    using var proc = Process.GetProcessById(pid);
                    appName = proc.ProcessName;
                    try { exePath = proc.MainModule?.FileName; } catch { }
                    if (!string.IsNullOrWhiteSpace(proc.MainWindowTitle) && appName.Length <= 3)
                        appName = proc.MainWindowTitle;
                }
                catch
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(appName)) continue;

                // Beautify common process names
                string cleanName = appName.ToLowerInvariant() switch
                {
                    "chrome" => "Google Chrome",
                    "msedge" => "Microsoft Edge",
                    "spotify" => "Spotify",
                    "discord" => "Discord",
                    "firefox" => "Firefox",
                    "vlc" => "VLC Player",
                    "opera" => "Opera",
                    "brave" => "Brave",
                    _ => char.ToUpperInvariant(appName[0]) + appName[1..]
                };

                result[pid] = new AppAudioSessionDto
                {
                    ProcessId = pid,
                    Name = cleanName,
                    VolumePercent = (int)Math.Clamp(Math.Round(level * 100f), 0, 100),
                    IsMuted = muted,
                    IconBase64 = !string.IsNullOrEmpty(exePath) ? NativeMethods.GetIconBase64(exePath, false) : null
                };
            }
        }
        catch
        {
        }

        return result.Values.OrderBy(x => x.Name).Take(10).ToList();
    }

    public void SetAppVolume(int targetPid, int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        ForEachProcessSession(targetPid, vol =>
        {
            vol.SetMasterVolume(percent / 100f, IntPtr.Zero);
            if (percent > 0) vol.SetMute(false, IntPtr.Zero);
        });
    }

    public void ToggleAppMute(int targetPid)
    {
        bool? nextMute = null;
        ForEachProcessSession(targetPid, vol =>
        {
            if (nextMute == null)
            {
                vol.GetMute(out bool cur);
                nextMute = !cur;
            }
            vol.SetMute(nextMute.Value, IntPtr.Zero);
        });
    }

    private static void ForEachProcessSession(int targetPid, Action<ISimpleAudioVolume> action)
    {
        try
        {
            var mgr = GetSessionManager2();
            if (mgr == null) return;
            mgr.GetSessionEnumerator(out var enumerator);
            if (enumerator == null) return;
            enumerator.GetCount(out int count);

            for (int i = 0; i < count; i++)
            {
                enumerator.GetSession(i, out var ctl);
                if (ctl is IAudioSessionControl2 ctl2 && ctl is ISimpleAudioVolume vol)
                {
                    ctl2.GetProcessId(out uint pid);
                    if ((int)pid == targetPid)
                        action(vol);
                }
            }
        }
        catch
        {
        }
    }

    private static IAudioSessionManager2? GetSessionManager2()
    {
        var enumType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
        if (enumType == null) return null;
        var enumerator = (IMMDeviceEnumerator?)Activator.CreateInstance(enumType);
        if (enumerator == null) return null;

        enumerator.GetDefaultAudioEndpoint(0, 1, out var device);
        if (device == null) return null;

        Guid iid = typeof(IAudioSessionManager2).GUID;
        device.Activate(ref iid, 0x17, IntPtr.Zero, out object mgrObj);
        return mgrObj as IAudioSessionManager2;
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport]
    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        int GetAudioSessionControl(IntPtr AudioSessionGuid, uint StreamFlags, out IntPtr SessionControl);
        int GetSimpleAudioVolume(IntPtr AudioSessionGuid, uint StreamFlags, out ISimpleAudioVolume AudioVolume);
        int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
    }

    [ComImport]
    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        int GetCount(out int SessionCount);
        int GetSession(int SessionCount, out IAudioSessionControl Session);
    }

    [ComImport]
    [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl
    {
        int GetState(out int pRetVal);
        int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, IntPtr EventContext);
        int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, IntPtr EventContext);
        int GetGroupingParam(out Guid pRetVal);
        int SetGroupingParam(ref Guid Override, IntPtr EventContext);
        int RegisterAudioSessionNotification(IntPtr NewNotifications);
        int UnregisterAudioSessionNotification(IntPtr NewNotifications);
    }

    [ComImport]
    [Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        // IAudioSessionControl base methods (must appear in vtable order!)
        int GetState(out int pRetVal);
        int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, IntPtr EventContext);
        int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, IntPtr EventContext);
        int GetGroupingParam(out Guid pRetVal);
        int SetGroupingParam(ref Guid Override, IntPtr EventContext);
        int RegisterAudioSessionNotification(IntPtr NewNotifications);
        int UnregisterAudioSessionNotification(IntPtr NewNotifications);
        // IAudioSessionControl2 methods
        int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int GetProcessId(out uint pRetVal);
        int IsSystemSoundsSession();
        int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport]
    [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        int SetMasterVolume(float fLevel, IntPtr EventContext);
        int GetMasterVolume(out float pfLevel);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, IntPtr EventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }
}
