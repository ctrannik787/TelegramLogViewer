// Модели изображений и платформенно-независимые операции редактирования.
using System.Text.Json;

namespace PixelArt.Core;
// Контракт сериализаторов файлов проекта.
public interface IImageCodec
{
    // Загружает документ из файла указанного формата.
    PixelDocument Load(string path);
    // Сохраняет документ в файл указанного формата.
    void Save(PixelDocument document, string path);
}
// Модель растрового холста и его цветовой палитры.
public sealed class PixelDocument
{
    // Ширина холста в пикселях.
    public int Width { get; set; }
    // Высота холста в пикселях.
    public int Height { get; set; }
    // Цвета, на которые ссылаются индексы массива Pixels.
    public List<string> Palette { get; set; } =
    [
        "#FFFFFF", "#000000", "#FF004D", "#29ADFF",
        "#00E756", "#FFEC27", "#83769C", "#FF77A8",
        "#AB5236", "#5F574F", "#C2C3C7", "#639BFF",
        "#5FCDE4", "#CBDBFC", "#99E550", "#6ABE30",
    ];
    // Индекс цвета для каждой клетки; значение −1 означает прозрачность.
    public int[] Pixels { get; set; } = [];
    // Пустой конструктор, используемый JSON-десериализатором.
    public PixelDocument() { }
    // Создаёт холст заданного размера и заполняет его выбранным индексом цвета.
    public PixelDocument(int width, int height, int color = 0)
    {
        if (width is < 1 or > 256 || height is < 1 or > 256)
            throw new ArgumentOutOfRangeException(
                nameof(width),
                "Размер холста должен быть от 1 до 256 пикселей."
            );
        Width = width;
        Height = height;
        Pixels = Enumerable.Repeat(color, width * height).ToArray();
    }
    // Индексатор для чтения и записи пикселя по координатам x и y.
    public int this[int x, int y]
    {
        get => Pixels[y * Width + x];
        set => Pixels[y * Width + x] = value;
    }
    // Возвращает независимую копию документа и его коллекций.
    public PixelDocument Clone() =>
        new()
        {
            Width = Width,
            Height = Height,
            Palette = [.. Palette],
            Pixels = [.. Pixels],
        };
}
// Читает и записывает проект .pxa как JSON-документ.
public sealed class JsonImageCodec : IImageCodec
{
    // Настройки форматирования JSON-файла.
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    // Загружает JSON и проверяет целостность холста и индексов цветов.
    public PixelDocument Load(string path)
    {
        var image = JsonSerializer.Deserialize<PixelDocument>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Пустой файл проекта.");
        if (
            image.Width is < 1 or > 256
            || image.Height is < 1 or > 256
            || image.Pixels.Length != image.Width * image.Height
            || image.Palette.Count == 0
            || image.Pixels.Any(p => p < -1 || p >= image.Palette.Count)
        )
            throw new InvalidDataException("Файл содержит некорректный холст или палитру.");
        return image;
    }
    // Сериализует документ и записывает его в указанный файл.
    public void Save(PixelDocument document, string path) =>
        File.WriteAllText(path, JsonSerializer.Serialize(document, Options));
}
// Контракт классов, импортирующих изображения в модель холста.
public interface IPixelImporter
{
    // Импортирует изображение с заданными ограничениями палитры и размера.
    PixelDocument Import(string path, int maxColors = 16, int maxSize = 256);
}
// Импортирует текстовые изображения формата PPM P3.
public sealed class PpmImporter : IPixelImporter
{
    // Читает пиксели PPM, уменьшает холст и подбирает ограниченную палитру.
    public PixelDocument Import(string path, int maxColors = 16, int maxSize = 256)
    {
        using var stream = File.OpenRead(path);
        var tokens = new List<string>();
        var token = new System.Text.StringBuilder();
        while (tokens.Count < 4)
        {
            var c = stream.ReadByte();
            if (c < 0)
                break;
            if (char.IsWhiteSpace((char)c))
            {
                if (token.Length > 0)
                {
                    tokens.Add(token.ToString());
                    token.Clear();
                }
                continue;
            }
            if (c == '#')
            {
                while ((c = stream.ReadByte()) >= 0 && c != '\n') { }
                continue;
            }
            token.Append((char)c);
        }
        if (token.Length > 0)
            tokens.Add(token.ToString());
        if (
            tokens.Count != 4
            || tokens[0] != "P3"
            || !int.TryParse(tokens[1], out var sw)
            || !int.TryParse(tokens[2], out var sh)
            || !int.TryParse(tokens[3], out var max)
            || sw < 1
            || sh < 1
            || max < 1
        )
            throw new InvalidDataException("Импорт поддерживает PPM P3 (текстовый RGB).");
        var rgb = new List<(int R, int G, int B)>();
        while (true)
        {
            var c = stream.ReadByte();
            if (c < 0)
            {
                if (token.Length > 0)
                    tokens.Add(token.ToString());
                break;
            }
            if (char.IsWhiteSpace((char)c))
            {
                if (token.Length > 0)
                {
                    tokens.Add(token.ToString());
                    token.Clear();
                }
                continue;
            }
            if (c == '#')
            {
                while ((c = stream.ReadByte()) >= 0 && c != '\n') { }
                continue;
            }
            token.Append((char)c);
        }
        var vals = tokens.Skip(4).Select(int.Parse).ToArray();
        if (vals.Length < sw * sh * 3)
            throw new InvalidDataException("В PPM не хватает данных.");
        for (var i = 0; i < sw * sh; i++)
            rgb.Add((vals[i * 3], vals[i * 3 + 1], vals[i * 3 + 2]));
        var width = Math.Clamp(Math.Min(sw, maxSize), 1, 256);
        var height = Math.Clamp(Math.Min(sh, maxSize), 1, 256);
        var quant = rgb.Select(c =>
                $"#{Scale(c.R, max):X2}{Scale(c.G, max):X2}{Scale(c.B, max):X2}"
            )
            .ToArray();
        var palette = quant
            .GroupBy(x => x)
            .OrderByDescending(g => g.Count())
            .Take(Math.Clamp(maxColors, 2, 256))
            .Select(g => g.Key)
            .ToList();
        var d = new PixelDocument(width, height) { Palette = palette };
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var c = quant[(int)((long)y * sh / height) * sw + (int)((long)x * sw / width)];
            d[x, y] = Enumerable.Range(0, palette.Count).MinBy(i => Distance(c, palette[i]));
        }
        return d;
    }

    // Переводит канал PPM в стандартный диапазон значений от 0 до 255.
    private static int Scale(int c, int m) => Math.Clamp((int)Math.Round(c * 255.0 / m), 0, 255);

    // Вычисляет квадрат расстояния RGB для поиска близкого цвета палитры.
    private static int Distance(string a, string b) =>
        Enumerable
            .Range(1, 3)
            .Sum(i =>
            {
                var d =
                    Convert.ToInt32(a.Substring(i * 2 - 1, 2), 16)
                    - Convert.ToInt32(b.Substring(i * 2 - 1, 2), 16);
                return d * d;
            });
}
// Декодирует PNG и преобразует его в пиксельный документ.
public sealed class PngImporter
{
    // Загружает PNG и пересэмплирует его на выбранную пользователем сетку.
    public PixelDocument Import(string path, int width, int height, int maxColors = 16)
    {
        using var file = File.OpenRead(path);
        using var reader = new BinaryReader(file);
        if (!reader.ReadBytes(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            throw new InvalidDataException("Некорректный PNG.");
        int sw = 0,
            sh = 0,
            depth = 0,
            type = 0;
        using var compressed = new MemoryStream();
        while (file.Position < file.Length)
        {
            var len = ReadInt(reader);
            var name = System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4));
            var data = reader.ReadBytes(len);
            reader.ReadBytes(4);
            if (name == "IHDR")
            {
                sw = ReadInt(data, 0);
                sh = ReadInt(data, 4);
                depth = data[8];
                type = data[9];
                if (data[12] != 0)
                    throw new InvalidDataException("Чересстрочный PNG не поддерживается.");
            }
            else if (name == "IDAT")
                compressed.Write(data);
            else if (name == "IEND")
                break;
        }
        if (depth != 8 || type is not (2 or 6) || sw < 1 || sh < 1)
            throw new InvalidDataException("Поддерживаются PNG RGB/RGBA с глубиной 8 бит.");
        var bpp = type == 6 ? 4 : 3;
        var stride = sw * bpp;
        var raw = new byte[(stride + 1) * sh];
        compressed.Position = 0;
        using (
            var z = new System.IO.Compression.ZLibStream(
                compressed,
                System.IO.Compression.CompressionMode.Decompress
            )
        )
            z.ReadExactly(raw);
        var rgb = new byte[sh * stride];
        for (var y = 0; y < sh; y++)
        {
            var f = raw[y * (stride + 1)];
            var row = y * stride;
            for (var x = 0; x < stride; x++)
            {
                var a = x >= bpp ? rgb[row + x - bpp] : 0;
                var b = y > 0 ? rgb[row - stride + x] : 0;
                var c = y > 0 && x >= bpp ? rgb[row - stride + x - bpp] : 0;
                var v = raw[y * (stride + 1) + 1 + x];
                rgb[row + x] = unchecked(
                    (byte)(
                        v
                        + (
                            f switch
                            {
                                0 => 0,
                                1 => a,
                                2 => b,
                                3 => (a + b) / 2,
                                4 => Paeth(a, b, c),
                                _ => throw new InvalidDataException("Неизвестный PNG filter."),
                            }
                        )
                    )
                );
            }
        }
        var counts = new Dictionary<int, int>();
        for (var i = 0; i < sw * sh; i++)
        {
            var a = type == 6 ? rgb[i * 4 + 3] : 255;
            if (a < 128)
                continue;
            var key = rgb[i * bpp] << 16 | rgb[i * bpp + 1] << 8 | rgb[i * bpp + 2];
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }
        var palette = counts
            .OrderByDescending(x => x.Value)
            .Take(Math.Clamp(maxColors, 2, 256))
            .Select(x => $"#{x.Key >> 16:X2}{(x.Key >> 8) & 255:X2}{x.Key & 255:X2}")
            .ToList();
        if (palette.Count == 0)
            palette.Add("#FFFFFF");
        var doc = new PixelDocument(width, height) { Palette = palette };
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var sx = Math.Min(sw - 1, (int)((long)x * sw / width));
            var sy = Math.Min(sh - 1, (int)((long)y * sh / height));
            var i = (sy * sw + sx) * bpp;
            if (type == 6 && rgb[i + 3] < 128)
            {
                doc[x, y] = 0;
                continue;
            }
            var hex = $"#{rgb[i]:X2}{rgb[i + 1]:X2}{rgb[i + 2]:X2}";
            doc[x, y] = Enumerable
                .Range(0, palette.Count)
                .MinBy(k => ColorDistance(hex, palette[k]));
        }
        return doc;
    }

    // Считывает 32-битное целое из PNG-потока в сетевом порядке байтов.
    private static int ReadInt(BinaryReader r)
    {
        var b = r.ReadBytes(4);
        return ReadInt(b, 0);
    }

    // Преобразует четыре байта массива в число PNG.
    private static int ReadInt(byte[] b, int i) =>
        System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(b, i));

    // Вычисляет предиктор, нужный для восстановления строки PNG-фильтра Paeth.
    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a
            : pb <= pc ? b
            : c;
    }

    // Считает различие RGB между исходным цветом и цветом палитры.
    private static int ColorDistance(string a, string b)
    {
        var sum = 0;
        for (var i = 1; i < 7; i += 2)
        {
            var d = Convert.ToInt32(a.Substring(i, 2), 16) - Convert.ToInt32(b.Substring(i, 2), 16);
            sum += d * d;
        }
        return sum;
    }
}
// Настройки интерфейса, сохраняемые между запусками редактора.
public sealed class PixelSettings
{
    // Состояние отображения пиксельной сетки.
    public bool ShowGrid { get; set; } = true;
    // Текущий коэффициент увеличения холста.
    public int Zoom { get; set; } = 16;
    // Название темы приложения.
    public string Theme { get; set; } = "dark";
    // Цвет фона рабочей области.
    public string Background { get; set; } = "#252A33";
    // Читает настройки из JSON либо возвращает настройки по умолчанию.
    public static PixelSettings Load(string path) =>
        File.Exists(path)
            ? System.Text.Json.JsonSerializer.Deserialize<PixelSettings>(File.ReadAllText(path))
                ?? new()
            : new();
    // Сериализует текущие настройки и сохраняет их в файл.
    public void Save(string path) =>
        File.WriteAllText(
            path,
            System.Text.Json.JsonSerializer.Serialize(
                this,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }
            )
        );
}
// Реализует команды редактирования холста, историю отмены и событие обновления.
public sealed class PixelEditor
{
    // Стек предыдущих состояний для отмены действий.
    private readonly Stack<PixelDocument> undo = new();
    // Стек отменённых состояний для их повторного применения.
    private readonly Stack<PixelDocument> redo = new();
    // Ограничивает расход памяти историей из последних пятидесяти состояний.
    private const int HistoryLimit = 50;
    // Текущий документ редактора.
    public PixelDocument Document { get; private set; }
    // Сигнал интерфейсу о том, что данные холста изменились.
    public event EventHandler? Changed;
    // Создаёт редактор с новым холстом заданного размера.
    public PixelEditor(int width = 32, int height = 32) =>
        Document = new PixelDocument(width, height);
    // Сохраняет снимок состояния, выполняет операцию и уведомляет UI.
    private void Edit(Action<PixelDocument> change)
    {
        undo.Push(Document.Clone());
        if (undo.Count > HistoryLimit)
        {
            var keep = undo.Reverse().TakeLast(HistoryLimit).ToArray();
            undo.Clear();
            foreach (var item in keep)
                undo.Push(item);
        }
        redo.Clear();
        change(Document);
        Changed?.Invoke(this, EventArgs.Empty);
    }
    // Заменяет текущий документ и очищает историю операций.
    public void Replace(PixelDocument image)
    {
        Document = image.Clone();
        undo.Clear();
        redo.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }
    // Меняет цвет отдельной клетки, проверив координаты и индекс палитры.
    public void SetPixel(int x, int y, int color)
    {
        if (
            !Inside(x, y)
            || color < -1
            || color >= Document.Palette.Count
            || Document[x, y] == color
        )
            return;
        Edit(d => d[x, y] = color);
    }
    // Закрашивает набор клеток одним действием истории.
    public void PaintStroke(IEnumerable<(int X, int Y)> points, int color)
    {
        var cells = points
            .Distinct()
            .Where(p =>
                Inside(p.X, p.Y)
                && p.X >= 0
                && p.Y >= 0
                && p.X < Document.Width
                && p.Y < Document.Height
                && Document[p.X, p.Y] != color
            )
            .ToArray();
        if (cells.Length == 0)
            return;
        Edit(d =>
        {
            foreach (var p in cells)
                d[p.X, p.Y] = color;
        });
    }
    // Рисует линию по пиксельным клеткам между двумя точками.
    public void Line(int x0, int y0, int x1, int y1, int color) =>
        Edit(d => DrawLine(d, x0, y0, x1, y1, color));
    // Растеризует линию алгоритмом Брезенхэма.
    private static void DrawLine(PixelDocument d, int x0, int y0, int x1, int y1, int c)
    {
        var dx = Math.Abs(x1 - x0);
        var sx = x0 < x1 ? 1 : -1;
        var dy = -Math.Abs(y1 - y0);
        var sy = y0 < y1 ? 1 : -1;
        var err = dx + dy;
        while (true)
        {
            if (x0 >= 0 && y0 >= 0 && x0 < d.Width && y0 < d.Height)
                d[x0, y0] = c;
            if (x0 == x1 && y0 == y1)
                break;
            var e = 2 * err;
            if (e >= dy)
            {
                err += dy;
                x0 += sx;
            }
            if (e <= dx)
            {
                err += dx;
                y0 += sy;
            }
        }
    }
    // Рисует контур прямоугольника или заполняет его цветом.
    public void Rectangle(int x0, int y0, int x1, int y1, int color, bool filled = false) =>
        Edit(d =>
        {
            var l = Math.Min(x0, x1);
            var r = Math.Max(x0, x1);
            var t = Math.Min(y0, y1);
            var b = Math.Max(y0, y1);
            for (var y = t; y <= b; y++)
            for (var x = l; x <= r; x++)
                if (
                    x >= 0
                    && y >= 0
                    && x < d.Width
                    && y < d.Height
                    && (filled || x == l || x == r || y == t || y == b)
                )
                    d[x, y] = color;
        });
    // Рисует контур эллипса или заполняет его цветом.
    public void Ellipse(int x0, int y0, int x1, int y1, int color, bool filled = false) =>
        Edit(d =>
        {
            var l = Math.Min(x0, x1);
            var r = Math.Max(x0, x1);
            var t = Math.Min(y0, y1);
            var b = Math.Max(y0, y1);
            var rx = Math.Max(0.5, (r - l) / 2.0);
            var ry = Math.Max(0.5, (b - t) / 2.0);
            var cx = (l + r) / 2.0;
            var cy = (t + b) / 2.0;
            for (var y = t; y <= b; y++)
            for (var x = l; x <= r; x++)
            {
                var q = Math.Pow((x - cx) / rx, 2) + Math.Pow((y - cy) / ry, 2);
                if (
                    x >= 0
                    && y >= 0
                    && x < d.Width
                    && y < d.Height
                    && (filled ? q <= 1 : Math.Abs(q - 1) < Math.Max(1 / rx, 1 / ry) * 1.5)
                )
                    d[x, y] = color;
            }
        });
    // Заполняет смежную область пикселей исходного цвета.
    public void FloodFill(int x, int y, int color)
    {
        if (!Inside(x, y) || Document[x, y] == color)
            return;
        Edit(d =>
        {
            var old = d[x, y];
            var q = new Queue<(int X, int Y)>();
            q.Enqueue((x, y));
            d[x, y] = color;
            while (q.Count > 0)
            {
                var (a, b) = q.Dequeue();
                foreach (var (nx, ny) in new[] { (a - 1, b), (a + 1, b), (a, b - 1), (a, b + 1) })
                    if (nx >= 0 && ny >= 0 && nx < d.Width && ny < d.Height && d[nx, ny] == old)
                    {
                        d[nx, ny] = color;
                        q.Enqueue((nx, ny));
                    }
            }
        });
    }
    // Поворачивает холст на 90 или −90 градусов.
    public void Rotate(int degrees)
    {
        if (degrees is not (-90 or 90))
            throw new ArgumentException("Угол поворота: -90 или 90.");
        Edit(d =>
        {
            var n = new PixelDocument(d.Height, d.Width);
            n.Palette = [.. d.Palette];
            for (var y = 0; y < d.Height; y++)
            for (var x = 0; x < d.Width; x++)
                if (degrees == 90)
                    n[d.Height - 1 - y, x] = d[x, y];
                else
                    n[y, d.Width - 1 - x] = d[x, y];
            Document = n;
        });
    }
    // Сдвигает содержимое холста на dx и dy клеток.
    public void Move(int dx, int dy) =>
        Edit(d =>
        {
            var pixels = new int[d.Pixels.Length];
            Array.Fill(pixels, -1);
            for (var y = 0; y < d.Height; y++)
            for (var x = 0; x < d.Width; x++)
            {
                var nx = x + dx;
                var ny = y + dy;
                if (nx >= 0 && ny >= 0 && nx < d.Width && ny < d.Height)
                    pixels[ny * d.Width + nx] = d[x, y];
            }
            d.Pixels = pixels;
        });
    // Восстанавливает предыдущее состояние холста.
    public void Undo()
    {
        if (undo.Count == 0)
            return;
        redo.Push(Document.Clone());
        Document = undo.Pop();
        Changed?.Invoke(this, EventArgs.Empty);
    }
    // Возвращает состояние, отменённое последней операцией Undo.
    public void Redo()
    {
        if (redo.Count == 0)
            return;
        undo.Push(Document.Clone());
        Document = redo.Pop();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // Показывает, доступно ли действие отмены.
    public bool CanUndo => undo.Count > 0;
    // Показывает, доступно ли действие повтора.
    public bool CanRedo => redo.Count > 0;
    // Проверяет, лежат ли координаты внутри границ холста.
    private bool Inside(int x, int y) =>
        x >= 0 && y >= 0 && x < Document.Width && y < Document.Height;
}
