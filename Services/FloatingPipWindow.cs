using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;

namespace Centik.Services;

public class FloatingPipWindow : Window
{
    private static int _cascadeOffset;
    private readonly double[] _opacitySteps = { 0.96, 0.76, 0.54 };
    private int _opacityIdx;
    private double _imgZoom = 1.0;

    private readonly Border _outerBorder;
    private readonly Button _btnOpacity;
    private readonly TextBox? _noteBox;
    private readonly ScaleTransform? _imgScale;
    private readonly string? _imageFilePath;

    private FloatingPipWindow(string titleText, string? noteContent, string? imagePath, Action<string>? onNoteChanged)
    {
        _imageFilePath = imagePath;
        bool isImage = !string.IsNullOrWhiteSpace(imagePath);

        Title = titleText;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;

        Width = isImage ? 340 : 290;
        Height = isImage ? 260 : 215;
        MinWidth = 175;
        MinHeight = 125;

        var workArea = SystemParameters.WorkArea;
        int shift = (_cascadeOffset++ % 6) * 24;
        Left = Math.Max(20, workArea.Right - Width - 28 - shift);
        Top = Math.Max(54, workArea.Top + 62 + shift);

        _outerBorder = new Border
        {
            CornerRadius = new CornerRadius(15),
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(242, 13, 14, 22)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(135, 139, 92, 246)),
            BorderThickness = new Thickness(1.2),
            Margin = new Thickness(10),
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 5,
                Opacity = 0.65
            }
        };

        var rootGrid = new Grid();
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Header Bar (Draggable)
        var headerBorder = new Border
        {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(28, 255, 255, 255)),
            CornerRadius = new CornerRadius(14, 14, 0, 0),
            Padding = new Thickness(10, 0, 6, 0),
            Cursor = System.Windows.Input.Cursors.SizeAll
        };
        headerBorder.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        };

        var headerDock = new DockPanel { LastChildFill = true };

        var btnStack = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(btnStack, Dock.Right);

        _btnOpacity = MakeHeaderButton("96%", "Saydamlığı Değiştir (%96 / %76 / %54)");
        _btnOpacity.Click += (_, _) =>
        {
            _opacityIdx = (_opacityIdx + 1) % _opacitySteps.Length;
            double op = _opacitySteps[_opacityIdx];
            _outerBorder.Opacity = op;
            _btnOpacity.Content = $"{(int)Math.Round(op * 100)}%";
        };

        var btnCopy = MakeHeaderButton("Kopyala", isImage ? "Görseli Panoya Kopyala" : "Not Metnini Kopyala");
        btnCopy.Click += (_, _) =>
        {
            try
            {
                if (isImage && !string.IsNullOrEmpty(_imageFilePath) && File.Exists(_imageFilePath))
                {
                    var bmp = LoadBitmapUnlocked(_imageFilePath);
                    if (bmp != null) System.Windows.Clipboard.SetImage(bmp);
                }
                else if (_noteBox != null && !string.IsNullOrEmpty(_noteBox.Text))
                {
                    System.Windows.Clipboard.SetText(_noteBox.Text);
                }
                btnCopy.Content = "✓";
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                t.Tick += (_, _) => { btnCopy.Content = "Kopyala"; t.Stop(); };
                t.Start();
            }
            catch { }
        };

        var btnClose = MakeHeaderButton("✕", "Yüzen Kartı Kapat");
        btnClose.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(253, 164, 175));
        btnClose.Click += (_, _) => Close();

        btnStack.Children.Add(_btnOpacity);
        btnStack.Children.Add(btnCopy);
        btnStack.Children.Add(btnClose);

        var titleLbl = new TextBlock
        {
            Text = titleText,
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(226, 232, 248)),
            FontWeight = FontWeights.Bold,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 6, 0)
        };

        headerDock.Children.Add(btnStack);
        headerDock.Children.Add(titleLbl);
        headerBorder.Child = headerDock;
        Grid.SetRow(headerBorder, 0);
        rootGrid.Children.Add(headerBorder);

        // Content Body
        var bodyGrid = new Grid();
        Grid.SetRow(bodyGrid, 1);

        if (isImage && !string.IsNullOrEmpty(imagePath) && File.Exists(imagePath))
        {
            _imgScale = new ScaleTransform(1.0, 1.0);
            var imgControl = new System.Windows.Controls.Image
            {
                Source = LoadBitmapUnlocked(imagePath),
                Stretch = Stretch.Uniform,
                Margin = new Thickness(8, 6, 8, 12),
                RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
                RenderTransform = _imgScale
            };
            RenderOptions.SetBitmapScalingMode(imgControl, BitmapScalingMode.HighQuality);

            bodyGrid.PreviewMouseWheel += (_, e) =>
            {
                double step = e.Delta > 0 ? 0.12 : -0.12;
                _imgZoom = Math.Clamp(_imgZoom + step, 0.5, 3.5);
                _imgScale.ScaleX = _imgZoom;
                _imgScale.ScaleY = _imgZoom;
                e.Handled = true;
            };
            bodyGrid.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2 && _imgScale != null)
                {
                    _imgZoom = 1.0;
                    _imgScale.ScaleX = 1.0;
                    _imgScale.ScaleY = 1.0;
                }
                else if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            bodyGrid.Children.Add(imgControl);
        }
        else
        {
            _noteBox = new TextBox
            {
                Text = noteContent ?? "",
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(243, 245, 252)),
                CaretBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(167, 139, 250)),
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI, Outfit"),
                FontSize = 12.8,
                Padding = new Thickness(10, 8, 10, 14)
            };
            if (onNoteChanged != null)
            {
                _noteBox.TextChanged += (_, _) => onNoteChanged(_noteBox.Text);
            }
            bodyGrid.Children.Add(_noteBox);
        }

        // Bottom-Right Interactive Resize Thumb
        var resizeThumb = new Thumb
        {
            Width = 18,
            Height = 18,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Cursor = System.Windows.Input.Cursors.SizeNWSE,
            Opacity = 0.65,
            Background = System.Windows.Media.Brushes.Transparent,
            ToolTip = "Boyutlandırmak için sürükleyin"
        };
        var gripFactory = new FrameworkElementFactory(typeof(TextBlock));
        gripFactory.SetValue(TextBlock.TextProperty, "◢");
        gripFactory.SetValue(TextBlock.FontSizeProperty, 10.5);
        gripFactory.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(System.Windows.Media.Color.FromArgb(160, 196, 181, 253)));
        gripFactory.SetValue(HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
        gripFactory.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        resizeThumb.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = gripFactory };

        resizeThumb.DragDelta += (_, e) =>
        {
            Width = Math.Clamp(Width + e.HorizontalChange, MinWidth, 1050);
            Height = Math.Clamp(Height + e.VerticalChange, MinHeight, 900);
        };

        bodyGrid.Children.Add(resizeThumb);
        rootGrid.Children.Add(bodyGrid);
        _outerBorder.Child = rootGrid;
        Content = _outerBorder;
    }

    public static FloatingPipWindow CreateNote(string title, string text, Action<string>? onTextChanged = null)
    {
        var win = new FloatingPipWindow(string.IsNullOrWhiteSpace(title) ? "📌 Yüzen Not" : $"📌 {title}", text, null, onTextChanged);
        win.Show();
        return win;
    }

    public static FloatingPipWindow? CreateImage(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;
        string name = Path.GetFileName(filePath);
        var win = new FloatingPipWindow($"🖼️ {name}", null, filePath, null);
        win.Show();
        return win;
    }

    private static BitmapImage? LoadBitmapUnlocked(string filePath)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(filePath);
            using var ms = new MemoryStream(bytes);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static Button MakeHeaderButton(string text, string tooltip)
    {
        var btn = new Button
        {
            Content = text,
            ToolTip = tooltip,
            Cursor = System.Windows.Input.Cursors.Hand,
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(215, 222, 240)),
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(26, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            FontSize = 10.2,
            FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(6, 2, 6, 2),
            Margin = new Thickness(3, 0, 0, 0)
        };

        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        borderFactory.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        borderFactory.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        borderFactory.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        borderFactory.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });

        var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
        contentFactory.SetValue(HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
        contentFactory.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        borderFactory.AppendChild(contentFactory);

        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = borderFactory };
        return btn;
    }
}
