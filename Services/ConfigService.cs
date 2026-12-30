using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Centik.Models;
using Microsoft.Win32;

namespace Centik.Services;

public class ConfigService
{
    private readonly string _configDir;
    private readonly string _configPath;
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public AppConfig Config { get; private set; } = new();

    public ConfigService()
    {
        _configDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Centik");
        _configPath = Path.Combine(_configDir, "config.json");
        Load();
    }

    public void Load()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                string json = File.ReadAllText(_configPath);
                var loaded = JsonSerializer.Deserialize<AppConfig>(json, JsonOpts);
                if (loaded != null)
                {
                    Config = loaded;
                    HydrateIcons();
                    return;
                }
            }
        }
        catch
        {
        }

        Config = CreateDefaultConfig();
        Save();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(_configDir);
            string json = JsonSerializer.Serialize(Config, JsonOpts);
            File.WriteAllText(_configPath, json);
        }
        catch
        {
        }
    }

    public void SetAutoStart(bool enabled)
    {
        Config.Settings.AutoStart = enabled;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
            if (key != null)
            {
                if (enabled)
                {
                    string? exePath = Process.GetCurrentProcess().MainModule?.FileName;
                    if (!string.IsNullOrWhiteSpace(exePath))
                        key.SetValue("Centik", $"\"{exePath}\"");
                }
                else
                {
                    key.DeleteValue("Centik", false);
                }
            }
        }
        catch
        {
        }
        Save();
    }

    public DockAppItem AddDockApp(string filePath, string? customName = null)
    {
        bool isDir = Directory.Exists(filePath);
        string rawName = customName ?? (isDir
            ? new DirectoryInfo(filePath).Name
            : Path.GetFileNameWithoutExtension(filePath));

        string name = rawName
            .Replace(" - Kısayol", "", StringComparison.OrdinalIgnoreCase)
            .Replace(" - Shortcut", "", StringComparison.OrdinalIgnoreCase)
            .Trim();

        if (string.IsNullOrWhiteSpace(name))
            name = filePath;

        var existing = Config.DockApps.Find(a => string.Equals(a.Path, filePath, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.Name = name;
            existing.IconBase64 = NativeMethods.GetIconBase64(filePath, isDir);
            Save();
            return existing;
        }

        var item = new DockAppItem
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Path = filePath,
            IconBase64 = NativeMethods.GetIconBase64(filePath, isDir)
        };

        Config.DockApps.Add(item);
        Save();
        return item;
    }

    public ShelfFileItem? AddShelfFile(string path)
    {
        bool isDir = Directory.Exists(path);
        bool isFile = File.Exists(path);
        if (!isDir && !isFile) return null;

        // Avoid duplicate paths
        Config.ShelfFiles.RemoveAll(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));

        string sizeText = "Klasör";
        if (isFile)
        {
            try
            {
                var fi = new FileInfo(path);
                sizeText = FormatBytes(fi.Length);
            }
            catch
            {
                sizeText = "Dosya";
            }
        }

        var item = new ShelfFileItem
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = isDir ? new DirectoryInfo(path).Name : Path.GetFileName(path),
            Path = path,
            IsDirectory = isDir,
            SizeText = sizeText,
            IconBase64 = NativeMethods.GetIconBase64(path, isDir),
            AddedAt = DateTime.Now.ToString("HH:mm")
        };

        Config.ShelfFiles.Insert(0, item);
        if (Config.ShelfFiles.Count > 30)
            Config.ShelfFiles.RemoveRange(30, Config.ShelfFiles.Count - 30);

        Save();
        return item;
    }

    private void HydrateIcons()
    {
        foreach (var app in Config.DockApps)
        {
            if (!app.Path.StartsWith("ms-", StringComparison.OrdinalIgnoreCase))
            {
                bool isDir = Directory.Exists(app.Path);
                string? fresh = NativeMethods.GetIconBase64(app.Path, isDir);
                if (!string.IsNullOrEmpty(fresh))
                    app.IconBase64 = fresh;
            }
        }
        foreach (var f in Config.ShelfFiles)
        {
            string? fresh = NativeMethods.GetIconBase64(f.Path, f.IsDirectory);
            if (!string.IsNullOrEmpty(fresh))
                f.IconBase64 = fresh;
        }
    }

    private static AppConfig CreateDefaultConfig()
    {
        var cfg = new AppConfig
        {
            QuickNotes = "Çentik Hızlı Notlar\n- Alt + Space ile her yerden hızlı aramayı açabilirsin.\n- Çentik üzerinde fare tekerleği ile sesi açıp kısabilirsin.",
            Todos = new List<TodoItem>
            {
                new() { Text = "Sık kullandığın programları + butonuyla ekle", Done = false },
                new() { Text = "Müzik açıp canlı ses dalgasını dene", Done = false }
            }
        };

        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);

        TrySeedApp(cfg, "Dosya Gezgini", Path.Combine(winDir, "explorer.exe"));

        // Prefer Chrome or Edge if installed
        string chrome1 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe");
        string chrome2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe");
        string edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe");
        if (File.Exists(chrome1)) TrySeedApp(cfg, "Chrome", chrome1);
        else if (File.Exists(chrome2)) TrySeedApp(cfg, "Chrome", chrome2);
        else if (File.Exists(edge)) TrySeedApp(cfg, "Edge", edge);

        TrySeedApp(cfg, "Not Defteri", Path.Combine(sys32, "notepad.exe"));
        TrySeedApp(cfg, "Hesap Makinesi", Path.Combine(sys32, "calc.exe"));
        TrySeedApp(cfg, "Görev Yöneticisi", Path.Combine(sys32, "Taskmgr.exe"));

        string wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");
        if (File.Exists(wt))
            TrySeedApp(cfg, "Terminal", wt);
        else
            TrySeedApp(cfg, "PowerShell", Path.Combine(sys32, @"WindowsPowerShell\v1.0\powershell.exe"));

        TrySeedApp(cfg, "İndirilenler", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));

        return cfg;
    }

    private static void TrySeedApp(AppConfig cfg, string name, string path)
    {
        bool isDir = Directory.Exists(path);
        if (!isDir && !File.Exists(path)) return;

        cfg.DockApps.Add(new DockAppItem
        {
            Name = name,
            Path = path,
            IconBase64 = NativeMethods.GetIconBase64(path, isDir)
        });
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return $"{kb:0.#} KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:0.#} MB";
        double gb = mb / 1024.0;
        return $"{gb:0.##} GB";
    }
}
