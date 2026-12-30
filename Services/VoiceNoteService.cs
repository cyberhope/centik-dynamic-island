using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Centik.Models;

namespace Centik.Services;

public class VoiceNoteService
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendString(string command, StringBuilder? buffer, int bufferSize, IntPtr hwndCallback);

    [DllImport("winmm.dll")]
    private static extern uint waveInGetNumDevs();

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern uint waveInGetDevCapsW(UIntPtr uDeviceID, ref WAVEINCAPS pwoc, uint cbwoc);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WAVEINCAPS
    {
        public ushort wMid;
        public ushort wPid;
        public uint vDriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public uint dwFormats;
        public ushort wChannels;
        public ushort wReserved1;
    }

    private readonly string _notesFolder;
    private DateTime _recordStartedUtc;
    public bool IsRecording { get; private set; }

    public int ElapsedSeconds => IsRecording
        ? Math.Max(0, (int)(DateTime.UtcNow - _recordStartedUtc).TotalSeconds)
        : 0;

    public string NotesFolder => _notesFolder;

    public VoiceNoteService()
    {
        _notesFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Centik Sesli Notlar");
    }

    public bool StartRecording()
    {
        if (IsRecording) return true;
        try
        {
            Directory.CreateDirectory(_notesFolder);
            mciSendString("close centikrec", null, 0, IntPtr.Zero);
            int errOpen = mciSendString("open new Type waveaudio Alias centikrec", null, 0, IntPtr.Zero);
            if (errOpen != 0) return false;

            mciSendString("set centikrec bitspersample 16 channels 1 samplespersec 44100", null, 0, IntPtr.Zero);
            int errRec = mciSendString("record centikrec", null, 0, IntPtr.Zero);
            if (errRec != 0)
            {
                mciSendString("close centikrec", null, 0, IntPtr.Zero);
                return false;
            }

            _recordStartedUtc = DateTime.UtcNow;
            IsRecording = true;
            return true;
        }
        catch
        {
            IsRecording = false;
            return false;
        }
    }

    public (bool HasMic, string DeviceName) GetMicrophoneStatus()
    {
        try
        {
            uint count = waveInGetNumDevs();
            if (count == 0) return (false, "");
            var caps = new WAVEINCAPS();
            uint res = waveInGetDevCapsW(UIntPtr.Zero, ref caps, (uint)Marshal.SizeOf<WAVEINCAPS>());
            string name = res == 0 && !string.IsNullOrWhiteSpace(caps.szPname) ? caps.szPname.Trim() : "Mikrofon";
            return (true, name);
        }
        catch
        {
            return (false, "");
        }
    }

    public static void TriggerWindowsNativeDictationHotkey()
    {
        try
        {
            const byte VK_LWIN = 0x5B;
            const byte VK_H = 0x48;
            const uint KEYEVENTF_KEYUP = 0x0002;
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_H, 0, 0, UIntPtr.Zero);
            keybd_event(VK_H, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
        catch
        {
        }
    }

    public string? StopAndSaveRecording(string? transcriptText = null)
    {
        if (!IsRecording) return null;
        IsRecording = false;
        try
        {
            Directory.CreateDirectory(_notesFolder);
            string fileName = $"SesliNot_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.wav";
            string fullPath = Path.Combine(_notesFolder, fileName);

            mciSendString("stop centikrec", null, 0, IntPtr.Zero);
            mciSendString($"save centikrec \"{fullPath}\"", null, 0, IntPtr.Zero);
            mciSendString("close centikrec", null, 0, IntPtr.Zero);

            if (!string.IsNullOrWhiteSpace(transcriptText))
            {
                string txtPath = Path.ChangeExtension(fullPath, ".txt");
                File.WriteAllText(txtPath, transcriptText.Trim(), Encoding.UTF8);
            }

            return File.Exists(fullPath) ? fullPath : null;
        }
        catch
        {
            try { mciSendString("close centikrec", null, 0, IntPtr.Zero); } catch { }
            return null;
        }
    }

    public List<VoiceNoteDto> GetSavedNotes()
    {
        var list = new List<VoiceNoteDto>();
        try
        {
            if (!Directory.Exists(_notesFolder)) return list;

            foreach (var fi in new DirectoryInfo(_notesFolder)
                         .EnumerateFiles("*.wav")
                         .OrderByDescending(f => f.CreationTimeUtc)
                         .Take(15))
            {
                double kb = fi.Length / 1024.0;
                string sizeTxt = kb >= 1024 ? $"{kb / 1024.0:0.1} MB" : $"{kb:0} KB";
                string txtPath = Path.ChangeExtension(fi.FullName, ".txt");
                string transcript = "";
                try
                {
                    if (File.Exists(txtPath))
                        transcript = File.ReadAllText(txtPath, Encoding.UTF8).Trim();
                }
                catch { }
                list.Add(new VoiceNoteDto
                {
                    FileName = fi.Name,
                    FullPath = fi.FullName,
                    CreatedAt = fi.CreationTime.ToString("dd.MM HH:mm"),
                    SizeText = sizeTxt,
                    TranscriptText = transcript
                });
            }
        }
        catch
        {
        }
        return list;
    }

    public void DeleteNote(string fullPath)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(fullPath) && File.Exists(fullPath))
            {
                File.Delete(fullPath);
                string txtPath = Path.ChangeExtension(fullPath, ".txt");
                if (File.Exists(txtPath)) File.Delete(txtPath);
            }
        }
        catch
        {
        }
    }
}
