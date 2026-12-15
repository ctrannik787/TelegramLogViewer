// Консольные команды создания проектов, импорта PPM и экспорта PNG.
using System.IO.Compression;
using PixelArt.Core;

// Печатает краткую справку со списком команд и аргументов.
static void Help() =>
    Console.WriteLine(
        "PixelArt CLI\n  --new W H FILE.pxa          создать холст\n  --export FILE.pxa FILE.png [SCALE]  экспорт PNG\n  --import FILE.ppm FILE.pxa [COLORS] импорт PPM P3\n  --help                      справка"
    );

// Разбирает аргументы командной строки и выполняет запрошенную операцию.
try
{
    var codec = new JsonImageCodec();
    if (args.Length == 0 || args[0] == "--help")
    {
        Help();
        return;
    }
    if (
        args[0] == "--new"
        && args.Length == 4
        && int.TryParse(args[1], out var w)
        && int.TryParse(args[2], out var h)
    )
    {
        codec.Save(new PixelDocument(w, h), args[3]);
        Console.WriteLine($"Создан холст {w}×{h}: {args[3]}");
        return;
    }
    if (args[0] == "--export" && args.Length is 3 or 4)
    {
        var scale = args.Length == 4 && int.TryParse(args[3], out var s) ? Math.Clamp(s, 1, 32) : 1;
        PngExporter.Export(codec.Load(args[1]), args[2], scale);
        Console.WriteLine($"Экспортировано: {args[2]}");
        return;
    }
    if (args[0] == "--import" && args.Length is 3 or 4)
    {
        var limit = args.Length == 4 && int.TryParse(args[3], out var n) ? n : 16;
        var doc = new PpmImporter().Import(args[1], limit);
        codec.Save(doc, args[2]);
        Console.WriteLine($"Импортировано {doc.Width}×{doc.Height}: {args[2]}");
        return;
    }
    Help();
    Environment.ExitCode = 2;
}
// Выводит ошибку команды и устанавливает ненулевой код завершения.
catch (Exception ex)
{
    Console.Error.WriteLine($"Ошибка: {ex.Message}");
    Environment.ExitCode = 1;
}
