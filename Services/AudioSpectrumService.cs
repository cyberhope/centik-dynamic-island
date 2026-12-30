using System;
using System.Runtime.InteropServices;

namespace Centik.Services;

public class AudioSpectrumService : IDisposable
{
    private const int AUDCLNT_SHAREMODE_SHARED = 0;
    private const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
    private const int FFT_SIZE = 512;
    public const int BAND_COUNT = 28;

    private IAudioMeterInformation? _meter;
    private IAudioClient? _audioClient;
    private IAudioCaptureClient? _captureClient;
    private int _channels = 2;
    private int _bitsPerSample = 32;
    private bool _isFloat = true;
    private DateTime _lastInitTry = DateTime.MinValue;

    private readonly float[] _ringBuffer = new float[FFT_SIZE];
    private int _ringWritePos;
    private readonly double[] _fftReal = new double[FFT_SIZE];
    private readonly double[] _fftImag = new double[FFT_SIZE];
    private readonly double[] _hannWindow = new double[FFT_SIZE];
    private readonly double[] _smoothBands = new double[BAND_COUNT];

    public AudioSpectrumService()
    {
        for (int i = 0; i < FFT_SIZE; i++)
        {
            _hannWindow[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (FFT_SIZE - 1)));
        }
    }

    public (double Left, double Right, double Peak, double[] Bands) SampleSpectrum()
    {
        if ((_meter == null || _captureClient == null) && (DateTime.UtcNow - _lastInitTry).TotalSeconds > 4)
        {
            _lastInitTry = DateTime.UtcNow;
            InitializeEndpoints();
        }

        double left = 0, right = 0, peak = 0;

        try
        {
            if (_meter != null)
            {
                _meter.GetPeakValue(out float pk);
                peak = Math.Round(pk, 3);
                _meter.GetMeteringChannelCount(out uint chCount);
                if (chCount >= 2)
                {
                    float[] ch = new float[chCount];
                    _meter.GetChannelsPeakValues(chCount, ch);
                    left = Math.Round(ch[0], 3);
                    right = Math.Round(ch[1], 3);
                }
                else
                {
                    left = right = peak;
                }
            }
        }
        catch
        {
            _meter = null;
        }

        bool gotFftSamples = DrainLoopbackSamples(ref left, ref right, ref peak);
        var outBands = new double[BAND_COUNT];

        if (gotFftSamples && peak > 0.004)
        {
            ComputeFftBands(outBands);
        }
        else if (peak > 0.004)
        {
            // Smooth procedural fallback bands if loopback stream isn't active
            double t = Environment.TickCount64 * 0.007;
            for (int i = 0; i < BAND_COUNT; i++)
            {
                double ratio = (double)i / BAND_COUNT;
                double chVal = ratio < 0.5 ? left : right;
                double wave = 0.55 + 0.45 * Math.Sin(t * (1.1 + ratio * 1.7) + i * 0.55);
                double target = Math.Clamp(Math.Pow(chVal * 1.6, 0.75) * wave, 0.0, 1.0);
                _smoothBands[i] = _smoothBands[i] * 0.45 + target * 0.55;
                outBands[i] = Math.Round(_smoothBands[i], 3);
            }
        }
        else
        {
            for (int i = 0; i < BAND_COUNT; i++)
            {
                _smoothBands[i] *= 0.65;
                outBands[i] = _smoothBands[i] < 0.01 ? 0 : Math.Round(_smoothBands[i], 3);
            }
        }

        return (left, right, peak, outBands);
    }

    private bool DrainLoopbackSamples(ref double left, ref double right, ref double peak)
    {
        if (_captureClient == null) return false;

        bool readAny = false;
        float maxL = 0f, maxR = 0f;

        try
        {
            int guard = 0;
            while (guard++ < 32)
            {
                int hr = _captureClient.GetNextPacketSize(out uint packetFrames);
                if (hr != 0 || packetFrames == 0) break;

                hr = _captureClient.GetBuffer(out IntPtr dataPtr, out uint numFrames, out uint flags, out _, out _);
                if (hr != 0) break;

                try
                {
                    bool silent = (flags & 0x2) != 0; // AUDCLNT_BUFFERFLAGS_SILENT
                    if (!silent && dataPtr != IntPtr.Zero && numFrames > 0)
                    {
                        readAny = true;
                        if (_isFloat && _bitsPerSample == 32)
                        {
                            unsafe
                            {
                                float* samples = (float*)dataPtr.ToPointer();
                                int ch = Math.Max(1, _channels);
                                for (uint f = 0; f < numFrames; f++)
                                {
                                    float sL = samples[f * ch];
                                    float sR = ch > 1 ? samples[f * ch + 1] : sL;
                                    float aL = MathF.Abs(sL);
                                    float aR = MathF.Abs(sR);
                                    if (aL > maxL) maxL = aL;
                                    if (aR > maxR) maxR = aR;

                                    _ringBuffer[_ringWritePos] = (sL + sR) * 0.5f;
                                    _ringWritePos = (_ringWritePos + 1) & (FFT_SIZE - 1);
                                }
                            }
                        }
                        else if (_bitsPerSample == 16)
                        {
                            unsafe
                            {
                                short* samples = (short*)dataPtr.ToPointer();
                                int ch = Math.Max(1, _channels);
                                for (uint f = 0; f < numFrames; f++)
                                {
                                    float sL = samples[f * ch] / 32768f;
                                    float sR = ch > 1 ? samples[f * ch + 1] / 32768f : sL;
                                    float aL = MathF.Abs(sL);
                                    float aR = MathF.Abs(sR);
                                    if (aL > maxL) maxL = aL;
                                    if (aR > maxR) maxR = aR;

                                    _ringBuffer[_ringWritePos] = (sL + sR) * 0.5f;
                                    _ringWritePos = (_ringWritePos + 1) & (FFT_SIZE - 1);
                                }
                            }
                        }
                    }
                }
                finally
                {
                    _captureClient.ReleaseBuffer(numFrames);
                }
            }

            if (readAny && peak <= 0.001)
            {
                left = Math.Round(maxL, 3);
                right = Math.Round(maxR, 3);
                peak = Math.Max(left, right);
            }
        }
        catch
        {
            CleanupLoopback();
            return false;
        }

        return readAny;
    }

    private void ComputeFftBands(double[] outBands)
    {
        for (int i = 0; i < FFT_SIZE; i++)
        {
            int idx = (_ringWritePos + i) & (FFT_SIZE - 1);
            _fftReal[i] = _ringBuffer[idx] * _hannWindow[i];
            _fftImag[i] = 0.0;
        }

        // In-place Radix-2 Cooley-Tukey FFT
        int n = FFT_SIZE;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
                j ^= bit;
            j ^= bit;

            if (i < j)
            {
                (_fftReal[i], _fftReal[j]) = (_fftReal[j], _fftReal[i]);
                (_fftImag[i], _fftImag[j]) = (_fftImag[j], _fftImag[i]);
            }
        }

        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2.0 * Math.PI / len;
            double wlenCos = Math.Cos(ang);
            double wlenSin = Math.Sin(ang);
            int half = len >> 1;

            for (int i = 0; i < n; i += len)
            {
                double wCos = 1.0, wSin = 0.0;
                for (int j = 0; j < half; j++)
                {
                    int u = i + j;
                    int v = u + half;
                    double vr = _fftReal[v] * wCos - _fftImag[v] * wSin;
                    double vi = _fftReal[v] * wSin + _fftImag[v] * wCos;

                    _fftReal[v] = _fftReal[u] - vr;
                    _fftImag[v] = _fftImag[u] - vi;
                    _fftReal[u] += vr;
                    _fftImag[u] += vi;

                    double nextWCos = wCos * wlenCos - wSin * wlenSin;
                    wSin = wCos * wlenSin + wSin * wlenCos;
                    wCos = nextWCos;
                }
            }
        }

        // Logarithmic bin grouping across 1..185 (~90 Hz .. 17.3 kHz at 48kHz)
        int maxBin = (FFT_SIZE / 2) - 20;
        double minLog = Math.Log(1.0);
        double maxLog = Math.Log(maxBin);

        for (int b = 0; b < BAND_COUNT; b++)
        {
            double t0 = (double)b / BAND_COUNT;
            double t1 = (double)(b + 1) / BAND_COUNT;
            int binStart = Math.Max(1, (int)Math.Floor(Math.Exp(minLog + (maxLog - minLog) * t0)));
            int binEnd = Math.Max(binStart, (int)Math.Ceiling(Math.Exp(minLog + (maxLog - minLog) * t1)));
            binEnd = Math.Min(maxBin, binEnd);

            double sumMag = 0;
            int count = 0;
            for (int k = binStart; k <= binEnd; k++)
            {
                double mag = Math.Sqrt(_fftReal[k] * _fftReal[k] + _fftImag[k] * _fftImag[k]) / (FFT_SIZE * 0.16);
                if (mag > sumMag) sumMag = mag; // Peak-per-band gives punchier musical response
                count++;
            }

            // Slight treble compensation because natural music has 1/f pink spectrum falloff
            double freqBoost = 0.85 + ((double)b / BAND_COUNT) * 1.65;
            double norm = count > 0 ? Math.Clamp(Math.Pow(sumMag * freqBoost, 0.62), 0.0, 1.0) : 0.0;

            // Fast attack, smooth decay
            _smoothBands[b] = norm > _smoothBands[b]
                ? _smoothBands[b] * 0.28 + norm * 0.72
                : _smoothBands[b] * 0.66 + norm * 0.34;

            outBands[b] = Math.Round(_smoothBands[b], 3);
        }
    }

    private void InitializeEndpoints()
    {
        try
        {
            var enumType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
            if (enumType == null) return;
            var enumerator = (IMMDeviceEnumerator?)Activator.CreateInstance(enumType);
            if (enumerator == null) return;

            enumerator.GetDefaultAudioEndpoint(0, 0, out var device);
            if (device == null) return;

            if (_meter == null)
            {
                Guid iidMeter = typeof(IAudioMeterInformation).GUID;
                device.Activate(ref iidMeter, 0x17, IntPtr.Zero, out object meterObj);
                _meter = meterObj as IAudioMeterInformation;
            }

            if (_captureClient == null)
            {
                CleanupLoopback();
                Guid iidClient = typeof(IAudioClient).GUID;
                device.Activate(ref iidClient, 0x17, IntPtr.Zero, out object clientObj);
                _audioClient = clientObj as IAudioClient;
                if (_audioClient != null)
                {
                    _audioClient.GetMixFormat(out IntPtr pwfx);
                    if (pwfx != IntPtr.Zero)
                    {
                        try
                        {
                            ushort formatTag = (ushort)Marshal.ReadInt16(pwfx, 0);
                            _channels = Marshal.ReadInt16(pwfx, 2);
                            _bitsPerSample = Marshal.ReadInt16(pwfx, 14);
                            _isFloat = formatTag == 3; // WAVE_FORMAT_IEEE_FLOAT
                            if (formatTag == 0xFFFE) // WAVE_FORMAT_EXTENSIBLE
                            {
                                byte[] subGuidBytes = new byte[16];
                                Marshal.Copy(pwfx + 24, subGuidBytes, 0, 16);
                                var subFormat = new Guid(subGuidBytes);
                                _isFloat = subFormat == new Guid("00000003-0000-0010-8000-00aa00389b71");
                            }

                            int hrInit = _audioClient.Initialize(
                                AUDCLNT_SHAREMODE_SHARED,
                                AUDCLNT_STREAMFLAGS_LOOPBACK,
                                500_000, // 50ms buffer
                                0,
                                pwfx,
                                IntPtr.Zero);

                            if (hrInit == 0)
                            {
                                Guid iidCap = typeof(IAudioCaptureClient).GUID;
                                _audioClient.GetService(ref iidCap, out object capObj);
                                _captureClient = capObj as IAudioCaptureClient;
                                _audioClient.Start();
                            }
                        }
                        finally
                        {
                            Marshal.FreeCoTaskMem(pwfx);
                        }
                    }
                }
            }
        }
        catch
        {
            CleanupLoopback();
        }
    }

    private void CleanupLoopback()
    {
        try { _audioClient?.Stop(); } catch { }
        _captureClient = null;
        _audioClient = null;
    }

    public void Dispose()
    {
        CleanupLoopback();
        _meter = null;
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
    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        int GetPeakValue(out float pfPeak);
        int GetMeteringChannelCount(out uint pnChannelCount);
        int GetChannelsPeakValues(uint u32ChannelCount, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] float[] afPeakValues);
        int QueryHardwareSupport(out uint pdwHardwareSupportMask);
    }

    [ComImport]
    [Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        int Initialize(int ShareMode, int StreamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr AudioSessionGuid);
        int GetBufferSize(out uint pNumBufferFrames);
        int GetStreamLatency(out long phnsLatency);
        int GetCurrentPadding(out uint pNumPaddingFrames);
        int IsFormatSupported(int ShareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
        int GetMixFormat(out IntPtr ppDeviceFormat);
        int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
        int Start();
        int Stop();
        int Reset();
        int SetEventHandle(IntPtr eventHandle);
        int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
    }

    [ComImport]
    [Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        int GetBuffer(out IntPtr ppData, out uint pNumFramesToRead, out uint pdwFlags, out ulong pu64DevicePosition, out ulong pu64QPCPosition);
        int ReleaseBuffer(uint NumFramesRead);
        int GetNextPacketSize(out uint pNumFramesInNextPacket);
    }
}
