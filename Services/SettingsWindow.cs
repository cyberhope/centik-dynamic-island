using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Centik.Services;

public class SettingsWindow : Window
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly WebView2 _browser;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _initialized;
    private bool _webReady;
    private bool _allowDestroy;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public event Action<string>? WebMessageJsonReceived;

    public SettingsWindow()
    {
        Title = "Çentik — Ayarlar ve Özelleştirme Merkezi";
        Width = 920;
        Height = 650;
        MinWidth = 740;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(11, 12, 19));
        Icon = BuildWindowIcon();

        _browser = new WebView2
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Content = _browser;

        SourceInitialized += OnSourceInitialized;
    }

    private static void LogSettings(string msg)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Centik");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "settings.log"), $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n");
        }
        catch
        {
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int dark = 1;
            _ = DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));

            int round = 2;
            _ = DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));

            int captionColor = 0x00130C0B;
            _ = DwmSetWindowAttribute(hwnd, 35, ref captionColor, sizeof(int));
        }
        catch
        {
        }
    }

    public async Task ShowAndActivateAsync()
    {
        if (!IsVisible)
        {
            Show();
        }
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
        Focus();

        // Yield until WPF layout/Loaded completes so HwndHost builds its native child HWND
        await Dispatcher.Yield(DispatcherPriority.Loaded);

        await EnsureInitializedAsync();
    }

    public async Task EnsureInitializedAsync()
    {
        if (_initialized) return;

        await _initLock.WaitAsync();
        try
        {
            if (_initialized) return;

            if (!IsLoaded && !IsVisible)
            {
                Show();
                await Dispatcher.Yield(DispatcherPriority.Loaded);
            }

            // Dedicated profile for HWND-hosted Settings WebView2 (avoids Composition-vs-HWND controller conflict with MainWindow)
            string settingsProfileDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Centik", "SettingsProfile");

            LogSettings("Creating CoreWebView2Environment for SettingsProfile...");
            var env = await CoreWebView2Environment.CreateAsync(null, settingsProfileDir);

            LogSettings("Ensuring CoreWebView2...");
            await _browser.EnsureCoreWebView2Async(env);
            _browser.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 11, 12, 19);

            var core = _browser.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;

            core.WebMessageReceived += (_, args) =>
            {
                try
                {
                    using var doc = JsonDocument.Parse(args.WebMessageAsJson);
                    if (doc.RootElement.TryGetProperty("cmd", out var cmdEl) && cmdEl.GetString() == "settingsWinReady")
                    {
                        _webReady = true;
                        LogSettings("settingsWinReady received from settings.html");
                    }
                }
                catch { }

                WebMessageJsonReceived?.Invoke(args.WebMessageAsJson);
            };

            core.NavigationCompleted += (_, args) =>
            {
                LogSettings($"NavigationCompleted: IsSuccess={args.IsSuccess}, Status={args.WebErrorStatus}, Source={core.Source}");
            };

            string wwwroot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot");
            if (!Directory.Exists(wwwroot))
            {
                string devRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                if (Directory.Exists(devRoot)) wwwroot = devRoot;
            }

            core.SetVirtualHostNameToFolderMapping(
                "centik.settings",
                wwwroot,
                CoreWebView2HostResourceAccessKind.Allow);

            LogSettings($"Navigating to https://centik.settings/settings.html (wwwroot={wwwroot})");
            core.Navigate("https://centik.settings/settings.html");
            _initialized = true;
        }
        catch (Exception ex)
        {
            LogSettings($"ERROR in SettingsWindow.EnsureInitializedAsync: {ex}");
            _initialized = false;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public void SendToWeb(string type, object payload)
    {
        if (!_webReady || _browser.CoreWebView2 == null) return;
        try
        {
            string json = JsonSerializer.Serialize(new { type, payload }, JsonOpts);
            _browser.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch
        {
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowDestroy)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    public void DestroyWindow()
    {
        _allowDestroy = true;
        try { Close(); } catch { }
    }

    private static BitmapSource? BuildWindowIcon()
    {
        try
        {
            using var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);
                using var bgBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 16, 16, 24));
                using var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, 139, 92, 246), 2.5f);
                g.FillEllipse(bgBrush, 2, 2, 28, 28);
                g.DrawEllipse(pen, 2, 2, 28, 28);
                using var pillBrush = new SolidBrush(System.Drawing.Color.White);
                g.FillRectangle(pillBrush, 8, 12, 16, 8);
            }
            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            ms.Position = 0;
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.StreamSource = ms;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch
        {
            return null;
        }
    }
}
