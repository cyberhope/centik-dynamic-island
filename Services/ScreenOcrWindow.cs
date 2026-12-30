using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Centik.Services;

public class ScreenOcrWindow : Window
{
    private readonly Bitmap _screenBitmap;
    private readonly double _scaleX;
    private readonly double _scaleY;
    private readonly Canvas _canvas;
    private readonly Border _selectionBox;
    private System.Windows.Point? _dragStart;

    public Rectangle? SelectedPhysicalRect { get; private set; }

    public ScreenOcrWindow()
    {
        var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
        _screenBitmap = new Bitmap(vs.Width, vs.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(_screenBitmap))
        {
            g.CopyFromScreen(vs.Left, vs.Top, 0, 0, vs.Size, CopyPixelOperation.SourceCopy);
        }

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        Cursor = System.Windows.Input.Cursors.Cross;

        _scaleX = Width > 0 ? vs.Width / Width : 1.0;
        _scaleY = Height > 0 ? vs.Height / Height : 1.0;

        _canvas = new Canvas
        {
            Background = new ImageBrush(ToBitmapSource(_screenBitmap)) { Stretch = Stretch.Fill }
        };

        var dimOverlay = new Border
        {
            Width = Width,
            Height = Height,
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(85, 6, 6, 12)),
            IsHitTestVisible = false
        };
        _canvas.Children.Add(dimOverlay);

        var banner = new Border
        {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(230, 12, 12, 18)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(120, 139, 92, 246)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16, 8, 16, 8),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = "Okunacak yazı alanını fareyle sürükleyerek seçin • İptal için ESC",
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold
            }
        };
        Canvas.SetTop(banner, 24);
        Canvas.SetLeft(banner, Math.Max(20, (Width - 460) / 2));
        _canvas.Children.Add(banner);

        _selectionBox = new Border
        {
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(139, 92, 246)),
            BorderThickness = new Thickness(2),
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 139, 92, 246)),
            CornerRadius = new CornerRadius(6),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        _canvas.Children.Add(_selectionBox);

        Content = _canvas;

        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
        MouseRightButtonDown += (_, _) => { DialogResult = false; Close(); };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                DialogResult = false;
                Close();
            }
        };
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(_canvas);
        Canvas.SetLeft(_selectionBox, _dragStart.Value.X);
        Canvas.SetTop(_selectionBox, _dragStart.Value.Y);
        _selectionBox.Width = 1;
        _selectionBox.Height = 1;
        _selectionBox.Visibility = Visibility.Visible;
        _canvas.CaptureMouse();
    }

    private void OnMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_dragStart == null) return;
        var cur = e.GetPosition(_canvas);
        double x = Math.Min(_dragStart.Value.X, cur.X);
        double y = Math.Min(_dragStart.Value.Y, cur.Y);
        double w = Math.Max(2, Math.Abs(cur.X - _dragStart.Value.X));
        double h = Math.Max(2, Math.Abs(cur.Y - _dragStart.Value.Y));

        Canvas.SetLeft(_selectionBox, x);
        Canvas.SetTop(_selectionBox, y);
        _selectionBox.Width = w;
        _selectionBox.Height = h;
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragStart == null) return;
        _canvas.ReleaseMouseCapture();
        var cur = e.GetPosition(_canvas);

        double x = Math.Min(_dragStart.Value.X, cur.X);
        double y = Math.Min(_dragStart.Value.Y, cur.Y);
        double w = Math.Abs(cur.X - _dragStart.Value.X);
        double h = Math.Abs(cur.Y - _dragStart.Value.Y);
        _dragStart = null;

        if (w < 10 || h < 10)
        {
            DialogResult = false;
            Close();
            return;
        }

        int px = Math.Clamp((int)Math.Round(x * _scaleX), 0, _screenBitmap.Width - 2);
        int py = Math.Clamp((int)Math.Round(y * _scaleY), 0, _screenBitmap.Height - 2);
        int pw = Math.Clamp((int)Math.Round(w * _scaleX), 4, _screenBitmap.Width - px);
        int ph = Math.Clamp((int)Math.Round(h * _scaleY), 4, _screenBitmap.Height - py);

        SelectedPhysicalRect = new Rectangle(px, py, pw, ph);
        DialogResult = true;
        Close();
    }

    public async Task<string> ExtractTextAndDisposeAsync()
    {
        try
        {
            if (SelectedPhysicalRect == null) return "";
            var rect = SelectedPhysicalRect.Value;

            using var cropped = _screenBitmap.Clone(rect, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            // Upscale small captures 2x for crisp OCR accuracy
            int scale = (cropped.Height < 120 || cropped.Width < 220) ? 2 : 1;
            using var prepared = new Bitmap(cropped.Width * scale, cropped.Height * scale, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(prepared))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(cropped, 0, 0, prepared.Width, prepared.Height);
            }

            using var ms = new MemoryStream();
            prepared.Save(ms, ImageFormat.Png);
            ms.Position = 0;

            using var ras = ms.AsRandomAccessStream();
            var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ras);
            using var softBmp = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);

            OcrEngine? engine = null;
            try
            {
                var trLang = new Language("tr-TR");
                if (OcrEngine.IsLanguageSupported(trLang))
                    engine = OcrEngine.TryCreateFromLanguage(trLang);
            }
            catch { }

            engine ??= OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null)
            {
                try { engine = OcrEngine.TryCreateFromLanguage(new Language("en-US")); } catch { }
            }

            if (engine == null)
                return "";

            var res = await engine.RecognizeAsync(softBmp);
            if (res?.Lines == null || res.Lines.Count == 0)
                return "";

            return string.Join(Environment.NewLine, res.Lines.Select(l => l.Text)).Trim();
        }
        catch
        {
            return "";
        }
        finally
        {
            _screenBitmap.Dispose();
        }
    }

    public void DisposeBitmap() => _screenBitmap.Dispose();

    private static BitmapSource ToBitmapSource(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        ms.Position = 0;
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.StreamSource = ms;
        bi.EndInit();
        bi.Freeze();
        return bi;
    }
}
