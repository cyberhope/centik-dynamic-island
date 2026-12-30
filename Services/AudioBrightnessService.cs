using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Centik.Services;

public class AudioBrightnessService : IDisposable
{
    private int _softwareBrightness = 100;
    private bool? _wmiSupported;
    private readonly List<Window> _dimmerWindows = new();

    public (int Volume, bool Muted) GetAudioState()
    {
        try
        {
            var ep = GetEndpointVolume();
            if (ep == null) return (50, false);
            ep.GetMasterVolumeLevelScalar(out float level);
            ep.GetMute(out bool muted);
            return ((int)Math.Round(level * 100f), muted);
        }
        catch
        {
            return (50, false);
        }
    }

    public void SetVolume(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        try
        {
            var ep = GetEndpointVolume();
            if (ep == null) return;
            ep.SetMasterVolumeLevelScalar(percent / 100f, IntPtr.Zero);
            if (percent > 0)
            {
                ep.GetMute(out bool muted);
                if (muted) ep.SetMute(false, IntPtr.Zero);
            }
        }
        catch
        {
        }
    }

    public bool ToggleMute()
    {
        try
        {
            var ep = GetEndpointVolume();
            if (ep == null) return false;
            ep.GetMute(out bool muted);
            bool next = !muted;
            ep.SetMute(next, IntPtr.Zero);
            return next;
        }
        catch
        {
            return false;
        }
    }

    public int StepVolume(int delta)
    {
        var (vol, _) = GetAudioState();
        int next = Math.Clamp(vol + delta, 0, 100);
        SetVolume(next);
        return next;
    }

    public int GetBrightness()
    {
        if (_wmiSupported != false)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
                foreach (ManagementObject obj in searcher.Get())
                {
                    _wmiSupported = true;
                    _softwareBrightness = Convert.ToInt32(obj["CurrentBrightness"]);
                    return _softwareBrightness;
                }
                _wmiSupported = false;
            }
            catch
            {
                _wmiSupported = false;
            }
        }
        return _softwareBrightness;
    }

    public void SetBrightness(int percent)
    {
        percent = Math.Clamp(percent, 10, 100);
        _softwareBrightness = percent;

        if (_wmiSupported != false)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
                bool any = false;
                foreach (ManagementObject obj in searcher.Get())
                {
                    obj.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)percent });
                    any = true;
                }
                if (any)
                {
                    _wmiSupported = true;
                    return;
                }
                _wmiSupported = false;
            }
            catch
            {
                _wmiSupported = false;
            }
        }

        // Software screen dimmer fallback for desktop external monitors without WMI brightness
        System.Windows.Application.Current?.Dispatcher.Invoke(() => ApplySoftwareDimmer(percent));
    }

    private void ApplySoftwareDimmer(int percent)
    {
        if (percent >= 99)
        {
            CloseDimmers();
            return;
        }

        double alpha = Math.Clamp((100 - percent) / 100.0 * 0.72, 0.0, 0.72);
        var screens = System.Windows.Forms.Screen.AllScreens;

        if (_dimmerWindows.Count != screens.Length)
        {
            CloseDimmers();
            foreach (var scr in screens)
            {
                var win = new Window
                {
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(alpha * 255), 0, 0, 0)),
                    Topmost = true,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    ResizeMode = ResizeMode.NoResize,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = scr.Bounds.Left,
                    Top = scr.Bounds.Top,
                    Width = scr.Bounds.Width,
                    Height = scr.Bounds.Height,
                    IsHitTestVisible = false
                };
                win.SourceInitialized += (_, _) =>
                {
                    var hwnd = new WindowInteropHelper(win).Handle;
                    int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                    NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE,
                        ex | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_NOACTIVATE);
                };
                win.Show();
                _dimmerWindows.Add(win);
            }
        }
        else
        {
            foreach (var win in _dimmerWindows)
            {
                win.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(alpha * 255), 0, 0, 0));
            }
        }
    }

    private void CloseDimmers()
    {
        foreach (var w in _dimmerWindows)
        {
            try { w.Close(); } catch { }
        }
        _dimmerWindows.Clear();
    }

    public void Dispose()
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(CloseDimmers);
    }

    private static IAudioEndpointVolume? GetEndpointVolume()
    {
        var enumeratorType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
        if (enumeratorType == null) return null;
        var enumerator = (IMMDeviceEnumerator?)Activator.CreateInstance(enumeratorType);
        if (enumerator == null) return null;

        enumerator.GetDefaultAudioEndpoint(0, 1, out var device);
        if (device == null) return null;

        Guid iid = typeof(IAudioEndpointVolume).GUID;
        device.Activate(ref iid, 0x17, IntPtr.Zero, out object epObj);
        return epObj as IAudioEndpointVolume;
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
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr pNotify);
        int UnregisterControlChangeNotify(IntPtr pNotify);
        int GetChannelCount(out uint pnChannelCount);
        int SetMasterVolumeLevel(float fLevelDB, IntPtr pguidEventContext);
        int SetMasterVolumeLevelScalar(float fLevel, IntPtr pguidEventContext);
        int GetMasterVolumeLevel(out float pfLevelDB);
        int GetMasterVolumeLevelScalar(out float pfLevel);
        int SetChannelVolumeLevel(uint nChannel, float fLevelDB, IntPtr pguidEventContext);
        int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, IntPtr pguidEventContext);
        int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, IntPtr pguidEventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }
}
