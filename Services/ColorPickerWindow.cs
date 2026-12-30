using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Centik.Services;

public class ColorPickerWindow : Window
{
    private readonly Bitmap _screenBitmap;
    private readonly int _virtualLeft;
    private readonly int _virtualTop;
    private readonly Border _hudCard;
    private readonly Border _colorSwatch;
    private readonly TextBlock _hexText;
    private readonly TextBlock _rgbText;
    private readonly Canvas _rootCanvas;

    public string? PickedHex { get; private set; }
    public string? PickedRgb { get; private set; }

    public ColorPickerWindow()
    {
        var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
        _virtualLeft = vs.Left;
        _virtualTop = vs.Top;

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

        _rootCanvas = new Canvas
        {
            Background = new ImageBrush(ToBitmapSource(_screenBitmap))
            {
                Stretch = Stretch.Fill
            }
        };

        var hintBanner = new Border
        {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(220, 12, 12, 16)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(90, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16, 8, 16, 8),
            Child = new TextBlock
            {
                Text = "Renk seçmek için ekranda herhangi bir noktaya tıkla • İptal için ESC",
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 13,
                FontWeight = FontWeights.Medium
            }
        };
        Canvas.SetTop(hintBanner, 22);
        Canvas.SetLeft(hintBanner, (Width - 440) / 2);
        _rootCanvas.Children.Add(hintBanner);

        _colorSwatch = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(9),
            BorderBrush = System.Windows.Media.Brushes.White,
            BorderThickness = new Thickness(2),
            Margin = new Thickness(0, 0, 10, 0)
        };

        _hexText = new TextBlock
        {
            Text = "#FFFFFF",
            Foreground = System.Windows.Media.Brushes.White,
            FontWeight = FontWeights.Bold,
            FontSize = 14
        };

        _rgbText = new TextBlock
        {
            Text = "rgb(255, 255, 255)",
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(180, 184, 200)),
            FontSize = 11
        };

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        textStack.Children.Add(_hexText);
        textStack.Children.Add(_rgbText);

        var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        row.Children.Add(_colorSwatch);
        row.Children.Add(textStack);

        _hudCard = new Border
        {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(235, 14, 14, 20)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(80, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 8, 12, 8),
            Child = row,
            IsHitTestVisible = false
        };
        _rootCanvas.Children.Add(_hudCard);

        Content = _rootCanvas;

        MouseMove += OnPickerMouseMove;
        MouseLeftButtonDown += OnPickerClick;
        MouseRightButtonDown += (_, _) => { DialogResult = false; Close(); };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                DialogResult = false;
                Close();
            }
        };
        Closed += (_, _) => _screenBitmap.Dispose();
    }

    private void OnPickerMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var pos = e.GetPosition(_rootCanvas);
        var c = SampleAtCursor();

        string hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        string rgb = $"rgb({c.R}, {c.G}, {c.B})";
        _hexText.Text = hex;
        _rgbText.Text = rgb;
        _colorSwatch.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(c.R, c.G, c.B));

        double left = pos.X + 18;
        double top = pos.Y + 18;
        if (left + 180 > Width) left = pos.X - 185;
        if (top + 65 > Height) top = pos.Y - 70;

        Canvas.SetLeft(_hudCard, left);
        Canvas.SetTop(_hudCard, top);
    }

    private void OnPickerClick(object sender, MouseButtonEventArgs e)
    {
        var c = SampleAtCursor();
        PickedHex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        PickedRgb = $"rgb({c.R}, {c.G}, {c.B})";
        DialogResult = true;
        Close();
    }

    private System.Drawing.Color SampleAtCursor()
    {
        NativeMethods.GetCursorPos(out var pt);
        int bx = Math.Clamp(pt.X - _virtualLeft, 0, _screenBitmap.Width - 1);
        int by = Math.Clamp(pt.Y - _virtualTop, 0, _screenBitmap.Height - 1);
        return _screenBitmap.GetPixel(bx, by);
    }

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
