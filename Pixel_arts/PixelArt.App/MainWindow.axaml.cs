// Главное окно редактора: связывает интерфейс Avalonia с библиотекой PixelArt.Core.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using PixelArt.Core;

namespace PixelArt.App;

// Окно редактора, обработчики интерфейса и действия пользователя.
public partial class MainWindow : Window
{
    private readonly PixelEditor editor;
    private readonly PixelSettings settings;
    private readonly JsonImageCodec codec = new();
    private int color;
    private int backgroundColor;
    private string tool = "pencil";
    private int zoom = 16;
    private bool showGrid = true,
        dragging;
    private (int X, int Y) start,
        last;
    private readonly List<(int X, int Y)> stroke = [];
    private string? currentPath;

    // Инициализирует окно, загружает настройки и открывает проект из аргумента запуска.
    public MainWindow()
    {
        InitializeComponent();
        PaletteSize.SelectionChanged += PaletteSize_Changed;
        var settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PixelStudio",
            "settings.json"
        );
        settings = PixelSettings.Load(settingsPath);
        zoom = Math.Clamp(settings.Zoom, 4, 40);
        showGrid = settings.ShowGrid;
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        editor = new PixelEditor();
        if (args.Length > 0 && File.Exists(args[0]))
            try
            {
                editor.Replace(codec.Load(args[0]));
                currentPath = args[0];
            }
            catch { }
        editor.Changed += (_, _) => Render();
        Render();
        KeyDown += OnKeyDown;
        Closed += (_, _) =>
        {
            settings.Zoom = zoom;
            settings.ShowGrid = showGrid;
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
            settings.Save(settingsPath);
        };
    }

    // Перерисовывает холст, строку состояния и кнопки цветовой палитры.
    private void Render()
    {
        var d = editor.Document;
        backgroundColor = Math.Max(
            0,
            d.Palette.FindIndex(c =>
                string.Equals(c, "#FFFFFF", StringComparison.OrdinalIgnoreCase)
            )
        );
        color = Math.Clamp(color, 0, d.Palette.Count - 1);
        PixelCanvas.Show(d, zoom, showGrid);
        ZoomText.Text = $"{zoom}×";
        StatusText.Text = $"{d.Width} × {d.Height} px  •  {tool}";
        PalettePanel.Children.Clear();
        for (var i = 0; i < d.Palette.Count; i++)
        {
            var index = i;
            var b = new Button
            {
                Width = 27,
                Height = 27,
                Margin = new Thickness(2),
                Background = new SolidColorBrush(Color.Parse(d.Palette[i])),
                BorderBrush = i == color ? Brushes.White : Brushes.Transparent,
                BorderThickness = new Thickness(i == color ? 2 : 0),
            };
            ToolTip.SetTip(b, d.Palette[i]);
            b.Click += (_, _) =>
            {
                color = index;
                Render();
            };
            PalettePanel.Children.Add(b);
        }
    }

    // Преобразует координату мыши в координату клетки пиксельной сетки.
    private (int X, int Y) Cell(PointerEventArgs e)
    {
        var p = e.GetPosition(PixelCanvas);
        return (
            Math.Clamp((int)Math.Floor(p.X / zoom), 0, editor.Document.Width - 1),
            Math.Clamp((int)Math.Floor(p.Y / zoom), 0, editor.Document.Height - 1)
        );
    }

    // Начинает действие на холсте и захватывает указатель мыши.
    private void Canvas_PointerPressed(object? s, PointerPressedEventArgs e)
    {
        start = last = Cell(e);
        dragging = true;
        stroke.Clear();
        if (tool is "pencil" or "erase")
            stroke.Add(start);
        else if (tool == "fill")
            editor.FloodFill(start.X, start.Y, color);
        e.Pointer.Capture(PixelCanvas);
    }

    // Добавляет клетки в штрих и показывает предварительное изменение.
    private void Canvas_PointerMoved(object? s, PointerEventArgs e)
    {
        if (!dragging || tool is not ("pencil" or "erase"))
            return;
        var p = Cell(e);
        AddLine(last, p);
        last = p;
        PixelCanvas.ShowPreview(stroke.Distinct().ToArray(), tool == "erase" ? backgroundColor : color);
    }

    // Фиксирует штрих или фигуру после отпускания кнопки мыши.
    private void Canvas_PointerReleased(object? s, PointerReleasedEventArgs e)
    {
        if (!dragging)
            return;
        dragging = false;
        var p = Cell(e);
        if (tool is "pencil" or "erase")
        {
            AddLine(last, p);
            editor.PaintStroke(stroke, tool == "erase" ? backgroundColor : color);
        }
        else if (tool == "rect")
            editor.Rectangle(start.X, start.Y, p.X, p.Y, color);
        else if (tool == "ellipse")
            editor.Ellipse(start.X, start.Y, p.X, p.Y, color);
        else if (tool == "line")
            editor.Line(start.X, start.Y, p.X, p.Y, color);
        PixelCanvas.ShowPreview([], color);
        e.Pointer.Capture(null);
    }

    // Добавляет клетки непрерывной линии между двумя точками в текущий штрих.
    private void AddLine((int X, int Y) a, (int X, int Y) b)
    {
        var dx = Math.Abs(b.X - a.X);
        var sx = a.X < b.X ? 1 : -1;
        var dy = -Math.Abs(b.Y - a.Y);
        var sy = a.Y < b.Y ? 1 : -1;
        var err = dx + dy;
        while (true)
        {
            stroke.Add((a.X, a.Y));
            if (a == b)
                break;
            var e2 = 2 * err;
            if (e2 >= dy)
            {
                err += dy;
                a.X += sx;
            }
            if (e2 <= dx)
            {
                err += dx;
                a.Y += sy;
            }
        }
    }

    // Запрашивает размеры и создаёт новый холст.
    private async void New_Click(object? s, RoutedEventArgs e)
    {
        var w = await AskInt("Ширина холста", 32);
        var h = await AskInt("Высота холста", 32);
        if (w > 0 && h > 0)
        {
            editor.Replace(new PixelDocument(Math.Min(w, 256), Math.Min(h, 256)));
            currentPath = null;
        }
    }

    // Показывает диалог ввода целого числа с ограничением размера холста.
    private async Task<int> AskInt(string title, int initial)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 300,
            Height = 150,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var box = new TextBox { Text = initial.ToString(), Margin = new Thickness(12) };
        var ok = new Button
        {
            Content = "Создать",
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Margin = new Thickness(12),
        };
        var panel = new StackPanel();
        panel.Children.Add(box);
        panel.Children.Add(ok);
        dialog.Content = panel;
        ok.Click += (_, _) =>
            dialog.Close(int.TryParse(box.Text, out var n) ? Math.Clamp(n, 1, 256) : 0);
        return await dialog.ShowDialog<int>(this);
    }

    // Выбирает и загружает проект .pxa или JSON.
    private async void Open_Click(object? s, RoutedEventArgs e)
    {
        var f = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "Открыть пиксельный проект",
                AllowMultiple = false,
                FileTypeFilter = [new("PixelArt / JSON") { Patterns = ["*.pxa", "*.json"] }],
            }
        );
        if (f.Count == 0)
            return;
        try
        {
            editor.Replace(codec.Load(f[0].Path.LocalPath));
            currentPath = f[0].Path.LocalPath;
        }
        catch (Exception ex)
        {
            await Message(ex.Message);
        }
    }

    // Выбирает PPM P3-файл и импортирует его как пиксельный документ.
    private async void Import_Click(object? s, RoutedEventArgs e)
    {
        var f = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "Импорт PPM P3",
                AllowMultiple = false,
                FileTypeFilter = [new("PPM P3") { Patterns = ["*.ppm"] }],
            }
        );
        if (f.Count == 0)
            return;
        try
        {
            editor.Replace(new PpmImporter().Import(f[0].Path.LocalPath));
            currentPath = null;
        }
        catch (Exception ex)
        {
            await Message(ex.Message);
        }
    }

    // Импортирует PNG, предварительно запрашивая размеры новой сетки.
    private async void ImportPng_Click(object? s, RoutedEventArgs e)
    {
        var f = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "Импорт PNG",
                AllowMultiple = false,
                FileTypeFilter = [new("PNG изображение") { Patterns = ["*.png"] }],
            }
        );
        if (f.Count == 0)
            return;
        var w = await AskInt("Ширина пиксельной сетки", 32);
        if (w < 1)
            return;
        var h = await AskInt("Высота пиксельной сетки", 32);
        if (h < 1)
            return;
        try
        {
            editor.Replace(new PngImporter().Import(f[0].Path.LocalPath, w, h));
            currentPath = null;
        }
        catch (Exception ex)
        {
            await Message(ex.Message);
        }
    }

    // Сохраняет текущий проект в файл .pxa.
    private async void Save_Click(object? s, RoutedEventArgs e)
    {
        var path = currentPath;
        if (path is null)
        {
            var f = await StorageProvider.SaveFilePickerAsync(
                new FilePickerSaveOptions
                {
                    Title = "Сохранить проект",
                    SuggestedFileName = "pixel-art.pxa",
                    FileTypeChoices = [new("PixelArt JSON") { Patterns = ["*.pxa"] }],
                }
            );
            path = f?.Path.LocalPath;
        }
        if (path is null)
            return;
        codec.Save(editor.Document, path);
        currentPath = path;
    }

    // Сохраняет проект или изображение PNG по выбранному расширению.
    private async void SaveAs_Click(object? s, RoutedEventArgs e)
    {
        var f = await StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions
            {
                Title = "Сохранить как",
                SuggestedFileName = "pixel-art.pxa",
                FileTypeChoices =
                [
                    new("PixelArt (*.pxa)") { Patterns = ["*.pxa"] },
                    new("PNG (*.png)") { Patterns = ["*.png"] },
                ],
            }
        );
        if (f is null)
            return;
        var path = f.Path.LocalPath;
        if (Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase))
            PngExporter.Export(editor.Document, path, 1);
        else
            codec.Save(editor.Document, path);
        currentPath = Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase)
            ? null
            : path;
    }

    // Открывает диалог выбора пути и выполняет PNG-экспорт.
    private async void Export_Click(object? s, RoutedEventArgs e)
    {
        var f = await StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions
            {
                Title = "Экспорт PNG",
                SuggestedFileName = "pixel-art.png",
                FileTypeChoices = [new("PNG image") { Patterns = ["*.png"] }],
            }
        );
        if (f is null)
            return;
        try
        {
            PngExporter.Export(editor.Document, f.Path.LocalPath, 1);
        }
        catch (Exception ex)
        {
            await Message(ex.Message);
        }
    }

    // Показывает пользователю информационное сообщение или ошибку.
    private async Task Message(string text)
    {
        var d = new Window
        {
            Title = "Pixel Studio",
            Width = 360,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new TextBlock
            {
                Text = text,
                Margin = new Thickness(20),
                TextWrapping = TextWrapping.Wrap,
            },
        };
        await d.ShowDialog(this);
    }

    // Выбирает инструмент карандаша.
    private void Pencil_Click(object? s, RoutedEventArgs e) => SetTool("pencil");

    // Выбирает ластик, рисующий цветом фона.
    private void Erase_Click(object? s, RoutedEventArgs e) => SetTool("erase");

    // Выбирает инструмент заливки.
    private void Fill_Click(object? s, RoutedEventArgs e) => SetTool("fill");

    // Выбирает инструмент прямоугольника.
    private void Rect_Click(object? s, RoutedEventArgs e) => SetTool("rect");

    // Выбирает инструмент эллипса.
    private void Ellipse_Click(object? s, RoutedEventArgs e) => SetTool("ellipse");

    // Выбирает инструмент линии.
    private void Line_Click(object? s, RoutedEventArgs e) => SetTool("line");

    // Переключает текущий инструмент и обновляет строку состояния.
    private void SetTool(string t)
    {
        tool = t;
        Render();
    }

    // Создаёт палитру нужного размера и не допускает удаления используемых цветов.
    private void PaletteSize_Changed(object? s, SelectionChangedEventArgs e)
    {
        if (!IsInitialized || PaletteSize.SelectedIndex < 0)
            return;
        var count = new[] { 2, 4, 16, 256 }[PaletteSize.SelectedIndex];
        var colors = new List<string>
        {
            "#FFFFFF",
            "#000000",
            "#FF004D",
            "#29ADFF",
            "#00E756",
            "#FFEC27",
            "#83769C",
            "#FF77A8",
            "#AB5236",
            "#5F574F",
            "#C2C3C7",
            "#639BFF",
            "#5FCDE4",
            "#CBDBFC",
            "#99E550",
            "#6ABE30",
        };
        while (colors.Count < count)
        {
            var i = colors.Count;
            colors.Add($"#{(i * 73 % 256):X2}{(i * 137 % 256):X2}{(i * 199 % 256):X2}");
        }
        var newPalette = colors.Take(count).ToList();
        var removedColorUsed = editor.Document.Pixels
            .Any(index => index >= newPalette.Count);
        if (removedColorUsed)
        {
            PaletteSize.SelectionChanged -= PaletteSize_Changed;
            PaletteSize.SelectedIndex = GetPaletteSizeIndex(editor.Document.Palette.Count);
            PaletteSize.SelectionChanged += PaletteSize_Changed;
            _ = Message("Нельзя уменьшить палитру: на холсте используются цвета, которых нет в выбранной группе.");
            return;
        }
        editor.Document.Palette = newPalette;
        color = Math.Min(color, count - 1);
        Render();
    }

    // Определяет пункт выпадающего списка, соответствующий числу цветов.
    private static int GetPaletteSizeIndex(int count) => count switch
    {
        <= 2 => 0,
        <= 4 => 1,
        <= 16 => 2,
        _ => 3,
    };

    // Запрашивает пользовательский цвет и добавляет его в палитру.
    private async void Color_Click(object? s, RoutedEventArgs e)
    {
        var dialog = new Window
        {
            Title = "Новый цвет (#RRGGBB)",
            Width = 320,
            Height = 140,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var box = new TextBox { Text = "#FF7A18", Margin = new Thickness(12) };
        var btn = new Button
        {
            Content = "Добавить",
            Margin = new Thickness(12),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
        };
        var p = new StackPanel();
        p.Children.Add(box);
        p.Children.Add(btn);
        dialog.Content = p;
        btn.Click += (_, _) => dialog.Close(box.Text);
        var value = await dialog.ShowDialog<string?>(this);
        try
        {
            if (value is not null)
            {
                Color.Parse(value);
                editor.Document.Palette.Add(value);
                color = editor.Document.Palette.Count - 1;
                Render();
            }
        }
        catch
        {
            await Message("Введите цвет в формате #RRGGBB.");
        }
    }

    // Переключает отображение сетки поверх холста.
    private void Grid_Click(object? s, RoutedEventArgs e)
    {
        showGrid = !showGrid;
        Render();
    }

    // Увеличивает масштаб холста.
    private void ZoomIn_Click(object? s, RoutedEventArgs e) => SetZoom(zoom + 2);

    // Уменьшает масштаб холста.
    private void ZoomOut_Click(object? s, RoutedEventArgs e) => SetZoom(zoom - 2);

    // Устанавливает масштаб в допустимом диапазоне.
    private void SetZoom(int z)
    {
        zoom = Math.Clamp(z, 4, 40);
        Render();
    }

    // Отменяет последнее действие.
    private void Undo_Click(object? s, RoutedEventArgs e) => editor.Undo();

    // Повторяет отменённое действие.
    private void Redo_Click(object? s, RoutedEventArgs e) => editor.Redo();

    // Поворачивает холст против часовой стрелки.
    private void RotateLeft_Click(object? s, RoutedEventArgs e) => editor.Rotate(-90);

    // Поворачивает холст по часовой стрелке.
    private void RotateRight_Click(object? s, RoutedEventArgs e) => editor.Rotate(90);

    // Сдвигает содержимое холста влево на одну клетку.
    private void MoveLeft_Click(object? s, RoutedEventArgs e) => editor.Move(-1, 0);

    // Сдвигает содержимое холста вправо на одну клетку.
    private void MoveRight_Click(object? s, RoutedEventArgs e) => editor.Move(1, 0);

    // Сдвигает содержимое холста вверх на одну клетку.
    private void MoveUp_Click(object? s, RoutedEventArgs e) => editor.Move(0, -1);

    // Сдвигает содержимое холста вниз на одну клетку.
    private void MoveDown_Click(object? s, RoutedEventArgs e) => editor.Move(0, 1);

    // Обрабатывает горячие клавиши справки, истории, файлов и масштаба.
    private async void OnKeyDown(object? s, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            await Message(
                "ЛКМ рисует. Ctrl+Z отмена, Ctrl+Y повтор, Ctrl+S сохранить, Ctrl+O открыть, G сетка, +/− масштаб. Выберите инструмент и цвет слева."
            );
            e.Handled = true;
        }
        else if (e.Key == Key.Z && (e.KeyModifiers & KeyModifiers.Control) != 0)
        {
            editor.Undo();
            e.Handled = true;
        }
        else if (e.Key == Key.Y && (e.KeyModifiers & KeyModifiers.Control) != 0)
        {
            editor.Redo();
            e.Handled = true;
        }
        else if (e.Key == Key.S && (e.KeyModifiers & KeyModifiers.Control) != 0)
        {
            Save_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.O && (e.KeyModifiers & KeyModifiers.Control) != 0)
        {
            Open_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.G)
        {
            Grid_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.Add || e.Key == Key.OemPlus)
        {
            SetZoom(zoom + 2);
            e.Handled = true;
        }
        else if (e.Key == Key.Subtract || e.Key == Key.OemMinus)
        {
            SetZoom(zoom - 2);
            e.Handled = true;
        }
    }
}
