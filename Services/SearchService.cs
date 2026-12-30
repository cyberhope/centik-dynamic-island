using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Centik.Models;

namespace Centik.Services;

public class SearchService
{
    private sealed class IndexEntry
    {
        public string Name { get; init; } = "";
        public string NormalizedName { get; init; } = "";
        public string Subtitle { get; init; } = "";
        public string Path { get; init; } = "";
        public string Arguments { get; init; } = "";
        public string Kind { get; init; } = "file"; // app, system, folder, file
        public bool IsDirectory { get; init; }
        public int BaseWeight { get; init; }
    }

    private volatile List<IndexEntry> _entries = new();
    private int _isIndexing;

    private static readonly HashSet<string> SkipDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", ".git", ".vs", ".idea", "bin", "obj", "AppData", "$RECYCLE.BIN",
        "System Volume Information", "__pycache__", ".venv", "venv", "packages"
    };

    public int IndexedCount => _entries.Count;

    public void StartBackgroundIndex()
    {
        if (Interlocked.Exchange(ref _isIndexing, 1) == 1) return;

        Task.Run(() =>
        {
            try
            {
                var list = new List<IndexEntry>(8192);
                var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                AddSystemCommands(list);
                IndexStartMenu(list, seenPaths);
                IndexUserFolders(list, seenPaths);

                _entries = list;
            }
            catch
            {
            }
            finally
            {
                Interlocked.Exchange(ref _isIndexing, 0);
            }
        });
    }

    public List<SearchResultDto> Search(string query, int maxResults = 14)
    {
        var snapshot = _entries;
        if (string.IsNullOrWhiteSpace(query))
        {
            return snapshot
                .Where(e => e.Kind is "app" or "system")
                .Take(maxResults)
                .Select(ToDto)
                .ToList();
        }

        string qNorm = NormalizeTurkish(query.Trim());
        string[] tokens = qNorm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return new List<SearchResultDto>();

        var scored = new List<(IndexEntry Entry, int Score)>(64);

        foreach (var entry in snapshot)
        {
            int score = ScoreEntry(entry, qNorm, tokens);
            if (score > 0)
                scored.Add((entry, score));
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Entry.Name.Length)
            .Take(maxResults)
            .Select(x => ToDto(x.Entry))
            .ToList();
    }

    private static SearchResultDto ToDto(IndexEntry e)
    {
        string? icon = null;
        if (!e.Path.StartsWith("ms-", StringComparison.OrdinalIgnoreCase) && !e.Path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            icon = NativeMethods.GetIconBase64(e.Path, e.IsDirectory);
        }

        return new SearchResultDto
        {
            Name = e.Name,
            Subtitle = e.Subtitle,
            Path = e.Path,
            Arguments = e.Arguments,
            Kind = e.Kind,
            IconBase64 = icon
        };
    }

    private static int ScoreEntry(IndexEntry e, string fullQuery, string[] tokens)
    {
        string name = e.NormalizedName;

        foreach (var tok in tokens)
        {
            if (!name.Contains(tok, StringComparison.Ordinal))
                return 0;
        }

        int score = e.BaseWeight;
        if (name.Equals(fullQuery, StringComparison.Ordinal))
            score += 500;
        else if (name.StartsWith(fullQuery, StringComparison.Ordinal))
            score += 320;
        else if (name.Contains(" " + fullQuery, StringComparison.Ordinal))
            score += 220;
        else
            score += 110;

        return score;
    }

    private static void AddSystemCommands(List<IndexEntry> list)
    {
        string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        void AddSys(string name, string subtitle, string path, string args = "")
        {
            list.Add(new IndexEntry
            {
                Name = name,
                NormalizedName = NormalizeTurkish(name + " " + subtitle),
                Subtitle = subtitle,
                Path = path,
                Arguments = args,
                Kind = "system",
                BaseWeight = 240
            });
        }

        AddSys("Windows Ayarları", "Sistem Ayarları", "ms-settings:");
        AddSys("Ses Ayarları", "Windows Ses Çıkışı ve Mikser", "ms-settings:sound");
        AddSys("Ekran Ayarları", "Çözünürlük, Parlaklık ve Gece Işığı", "ms-settings:display");
        AddSys("Bluetooth ve Cihazlar", "Bluetooth Bağlantıları", "ms-settings:bluetooth");
        AddSys("Ağ ve İnternet", "Wi-Fi ve Ethernet Ayarları", "ms-settings:network");
        AddSys("Uygulamalar ve Özellikler", "Yüklü Programları Yönet", "ms-settings:appsfeatures");
        AddSys("Windows Update", "Güncelleştirmeleri Denetle", "ms-settings:windowsupdate");
        AddSys("Görev Yöneticisi", "Sistem Performansı ve İşlemler", Path.Combine(sys32, "Taskmgr.exe"));
        AddSys("Denetim Masası", "Klasik Windows Denetim Masası", Path.Combine(sys32, "control.exe"));
        AddSys("Hesap Makinesi", "Windows Hesap Makinesi", Path.Combine(sys32, "calc.exe"));
        AddSys("Not Defteri", "Metin Düzenleyici", Path.Combine(sys32, "notepad.exe"));
        AddSys("Dosya Gezgini", "Windows Explorer", Path.Combine(winDir, "explorer.exe"));
        AddSys("Komut İstemi (CMD)", "Terminal", Path.Combine(sys32, "cmd.exe"));
        AddSys("Aygıt Yöneticisi", "Donanım ve Sürücüler", Path.Combine(sys32, "mmc.exe"), "devmgmt.msc");
        AddSys("Disk Temizleme", "Depolama Alanı Aç", Path.Combine(sys32, "cleanmgr.exe"));
        AddSys("Ekran Alıntısı Aracı", "Ekran Görüntüsü Yakala", "ms-screenclip:");
    }

    private static void IndexStartMenu(List<IndexEntry> list, HashSet<string> seenPaths)
    {
        string[] roots =
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)
        };

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;

            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext is not (".lnk" or ".appref-ms" or ".exe")) continue;

                    string name = Path.GetFileNameWithoutExtension(file);
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    if (name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("kaldır", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (!seenPaths.Add(file) || !seenNames.Add(name)) continue;

                    list.Add(new IndexEntry
                    {
                        Name = name,
                        NormalizedName = NormalizeTurkish(name),
                        Subtitle = "Uygulama",
                        Path = file,
                        Kind = "app",
                        BaseWeight = 300
                    });
                }
            }
            catch
            {
            }
        }
    }

    private static void IndexUserFolders(List<IndexEntry> list, HashSet<string> seenPaths)
    {
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        (string Label, string Dir, int MaxDepth)[] roots =
        {
            ("Masaüstü", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), 3),
            ("İndirilenler", Path.Combine(userProfile, "Downloads"), 2),
            ("Belgeler", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), 3),
            ("Resimler", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), 2),
            ("Müzikler", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), 2),
            ("Videolar", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), 2)
        };

        foreach (var (label, dir, maxDepth) in roots)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;

            if (seenPaths.Add(dir))
            {
                list.Add(new IndexEntry
                {
                    Name = label,
                    NormalizedName = NormalizeTurkish(label + " " + Path.GetFileName(dir)),
                    Subtitle = dir,
                    Path = dir,
                    Kind = "folder",
                    IsDirectory = true,
                    BaseWeight = 210
                });
            }

            CrawlDirectory(dir, label, 0, maxDepth, list, seenPaths);
        }
    }

    private static void CrawlDirectory(string currentDir, string rootLabel, int depth, int maxDepth, List<IndexEntry> list, HashSet<string> seenPaths)
    {
        if (depth >= maxDepth || list.Count > 18000) return;

        try
        {
            foreach (var subDir in Directory.EnumerateDirectories(currentDir))
            {
                string dirName = Path.GetFileName(subDir);
                if (string.IsNullOrEmpty(dirName) || dirName.StartsWith('.') || SkipDirs.Contains(dirName))
                    continue;

                var di = new DirectoryInfo(subDir);
                if ((di.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0)
                    continue;

                if (seenPaths.Add(subDir))
                {
                    list.Add(new IndexEntry
                    {
                        Name = dirName,
                        NormalizedName = NormalizeTurkish(dirName),
                        Subtitle = $"{rootLabel} • Klasör",
                        Path = subDir,
                        Kind = "folder",
                        IsDirectory = true,
                        BaseWeight = 160 - depth * 15
                    });
                }

                CrawlDirectory(subDir, rootLabel, depth + 1, maxDepth, list, seenPaths);
            }

            foreach (var file in Directory.EnumerateFiles(currentDir))
            {
                if (list.Count > 18000) break;
                string fileName = Path.GetFileName(file);
                if (string.IsNullOrEmpty(fileName) || fileName.StartsWith('.') || fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!seenPaths.Add(file)) continue;

                string ext = Path.GetExtension(file).ToLowerInvariant();
                bool isApp = ext is ".exe" or ".lnk";

                list.Add(new IndexEntry
                {
                    Name = isApp ? Path.GetFileNameWithoutExtension(fileName) : fileName,
                    NormalizedName = NormalizeTurkish(fileName),
                    Subtitle = $"{rootLabel} • {(isApp ? "Uygulama / Kısayol" : FormatExtLabel(ext))}",
                    Path = file,
                    Kind = isApp ? "app" : "file",
                    IsDirectory = false,
                    BaseWeight = (isApp ? 230 : 125) - depth * 10
                });
            }
        }
        catch
        {
        }
    }

    private static string FormatExtLabel(string ext)
    {
        if (string.IsNullOrEmpty(ext)) return "Dosya";
        return ext.TrimStart('.').ToUpperInvariant() + " Dosyası";
    }

    public static string NormalizeTurkish(string input)
    {
        if (string.IsNullOrEmpty(input)) return "";
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            char mapped = c switch
            {
                'Ç' or 'ç' => 'c',
                'Ğ' or 'ğ' => 'g',
                'I' or 'ı' or 'İ' => 'i',
                'Ö' or 'ö' => 'o',
                'Ş' or 'ş' => 's',
                'Ü' or 'ü' => 'u',
                _ => char.ToLowerInvariant(c)
            };
            sb.Append(mapped);
        }
        return sb.ToString();
    }
}
