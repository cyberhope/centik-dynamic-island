using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Centik.Services;

public class GeminiWebWindow : Window
{
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    private IntPtr _hwnd;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _initialized;
    private bool _wantVisible;
    private int _lastW;
    private int _lastH;
    private readonly WebView2 _webView;
    private readonly Action<string> _openExternalUrl;

    public WebView2 Browser => _webView;

    public GeminiWebWindow(Window owner, Action<string> openExternalUrl)
    {
        Owner = owner;
        _openExternalUrl = openExternalUrl;

        Title = "Gemini";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = false;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -3000;
        Top = -3000;
        Width = 640;
        Height = 420;
        Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(19, 19, 20));

        _webView = new WebView2
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };

        Content = _webView;

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, ex | NativeMethods.WS_EX_TOOLWINDOW);
        };
    }

    private static void LogDiag(string msg)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Centik");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "gemini.log"), $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n");
        }
        catch
        {
        }
    }

    public async Task EnsureInitializedAsync(double initialZoom)
    {
        if (_initialized) return;

        await _initLock.WaitAsync();
        try
        {
            if (_initialized) return;

            // HwndHost (WebView2) requires Window.Show() at least once so WPF builds the child HWND
            if (!IsLoaded)
            {
                Left = -3200;
                Top = -3200;
                Show();
            }

            string geminiDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Centik", "GeminiProfile");

            LogDiag("Creating CoreWebView2Environment for GeminiProfile...");
            var env = await CoreWebView2Environment.CreateAsync(null, geminiDataFolder);

            LogDiag("Calling EnsureCoreWebView2Async...");
            await _webView.EnsureCoreWebView2Async(env);
            _webView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 19, 19, 20);

            var core = _webView.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            _webView.ZoomFactor = Math.Clamp(initialZoom, 0.6, 1.25);

            core.PermissionRequested += (_, args) =>
            {
                if (args.PermissionKind is CoreWebView2PermissionKind.Microphone
                    or CoreWebView2PermissionKind.Camera
                    or CoreWebView2PermissionKind.ClipboardRead)
                {
                    args.State = CoreWebView2PermissionState.Allow;
                }
            };

            core.NewWindowRequested += (_, args) =>
            {
                string uri = args.Uri ?? "";
                if (uri.Contains("accounts.google.com", StringComparison.OrdinalIgnoreCase) ||
                    uri.Contains("gemini.google.com", StringComparison.OrdinalIgnoreCase) ||
                    uri.Contains("google.com/accounts", StringComparison.OrdinalIgnoreCase) ||
                    uri.Contains("myaccount.google.com", StringComparison.OrdinalIgnoreCase))
                {
                    args.Handled = true;
                    core.Navigate(uri);
                }
                else if (!string.IsNullOrWhiteSpace(uri))
                {
                    args.Handled = true;
                    _openExternalUrl(uri);
                }
            };

            core.NavigationCompleted += (_, args) =>
            {
                LogDiag($"NavigationCompleted: IsSuccess={args.IsSuccess}, Status={args.WebErrorStatus}, HttpStatus={args.HttpStatusCode}, Uri={core.Source}");
            };

            LogDiag("Navigating to https://gemini.google.com/app ...");
            core.Navigate("https://gemini.google.com/app");
            _initialized = true;

            if (!_wantVisible)
            {
                Hide();
            }
        }
        catch (Exception ex)
        {
            LogDiag($"ERROR in EnsureInitializedAsync: {ex}");
            _initialized = false;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public void HideOverlay()
    {
        _wantVisible = false;
        if (IsVisible)
            Hide();
    }

    public void ShowAtPhysicalBounds(int x, int y, int width, int height)
    {
        _wantVisible = true;
        // Update WPF DIPs as well so WPF layout inside HwndHost matches exact size!
        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
        Left = x / sx;
        Top = y / sy;
        Width = width / sx;
        Height = height / sy;

        if (!IsVisible)
            Show();

        if (_hwnd == IntPtr.Zero)
            _hwnd = new WindowInteropHelper(this).Handle;

        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.SetWindowPos(
                _hwnd,
                HWND_TOPMOST,
                x,
                y,
                width,
                height,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

            if (width != _lastW || height != _lastH)
            {
                _lastW = width;
                _lastH = height;
                IntPtr hRgn = NativeMethods.CreateRoundRectRgn(0, 0, width + 1, height + 1, 20, 20);
                if (hRgn != IntPtr.Zero)
                    NativeMethods.SetWindowRgn(_hwnd, hRgn, true);
            }
        }
    }

    public void SetResizePassthrough(bool passthrough)
    {
        if (_hwnd == IntPtr.Zero) return;
        int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
        int desired = ex | NativeMethods.WS_EX_TOOLWINDOW;
        if (passthrough)
            desired |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TRANSPARENT;
        else
            desired &= ~(NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TRANSPARENT);

        if (desired != ex)
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, desired);
    }
}
