// Сначала здесь описаны данные — чат, сообщение, вложение. Затем идут действия с этими данными. Поиск
// возвращает позиции сообщений в списке, а чтение архива выбирает, какой из двух файлов-разборщиков вызвать.

// Подключает регулярные выражения, которыми ниже проверяются имена страниц.
using System.Text.RegularExpressions;

// Помещает типы в пространство имён библиотеки.
namespace TelegramLogViewer.Core;

// Запись с доступным только для чтения списком чатов.
public sealed record ChatArchive(IReadOnlyList<Chat> Chats);

// Один чат состоит из имени, истории и необязательного ID владельца переписки.
public sealed record Chat(string Name, IReadOnlyList<Message> Messages, string? OwnAuthorId = null);

// Объявляет модель одного сообщения. Следующие строки описывают её поля.
public sealed record Message(
    // Числовой ID сообщения в экспортированном чате.
    long Id,
    // ID автора нужен для определения стороны сообщения, а имя — для отображения.
    string AuthorId,
    string Author,
    // Дата может отсутствовать, поэтому тип указан с ?.
    DateTime? Date,
    // Список фрагментов текста, в том числе оформленных.
    IReadOnlyList<TextPart> Parts,
    // ID исходного сообщения, если эта запись является ответом.
    long? ReplyTo,
    // Признаки служебного события и редактирования.
    bool IsService,
    bool IsEdited,
    // Имя автора исходного сообщения при пересылке, если оно известно.
    string? ForwardedFrom,
    // Коллекции вложений и реакций.
    IReadOnlyList<Attachment> Attachments,
    IReadOnlyList<Reaction> Reactions)
{
    // Один раз склеивает части текста для отображения и поиска, сохраняя исходные части отдельно.
    public string Text { get; } = string.Concat(Parts.Select(part => part.Text));
}

// Фрагмент содержит текст, стиль по умолчанию plain и необязательную ссылку.
public sealed record TextPart(string Text, string Style = "plain", string? Link = null);

// Вложение хранит вид, название и два необязательных относительных пути — к файлу и миниатюре.
public sealed record Attachment(string Kind, string Name, string? Path, string? Preview);

// Реакция хранит эмодзи и количество.
public sealed record Reaction(string Emoji, int Count);

// Собирает функции поиска в отдельный статический класс.
public static class ChatSearch
{
    // Возвращает последовательность индексов совпадений, получая чат и запрос.
    public static IEnumerable<int> Find(Chat chat, string query)
    {
        // Убирает пробелы по краям. Для пустого запроса перечисление заканчивается сразу.
        query = query.Trim();
        if (query.Length == 0)
            yield break;

        // Идёт от последней записи к первой, чтобы начинать показ с конца истории.
        for (var index = chat.Messages.Count - 1; index >= 0; index--)
        {
            // Берёт сообщение по текущему индексу.
            var message = chat.Messages[index];
            // Проверяет текст, автора, источник пересылки, имя хотя бы одного вложения и эмодзи хотя бы одной
            // реакции. Достаточно одного совпадения.
            if (Contains(message.Text, query) ||
                Contains(message.Author, query) ||
                Contains(message.ForwardedFrom, query) ||
                message.Attachments.Any(file => Contains(file.Name, query)) ||
                message.Reactions.Any(reaction => Contains(reaction.Emoji, query)))
                // Отдаёт индекс найденного сообщения и продолжает при следующем шаге перечисления.
                yield return index;
        }
    }

    // Проверяет подстроку без учёта регистра. Отсутствующее значение даёт false.
    private static bool Contains(string? value, string query) =>
        value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
}

// Группирует функции для относительных путей экспорта. partial позволяет генератору .NET дописать метод
// регулярного выражения.
public static partial class ExportFiles
{
    // Регулярное выражение узнаёт имя messages.html или messages с цифрами. Группа page захватывает цифры.
    // Разрешено и расширение .htm.
    [GeneratedRegex(@"^messages(?<page>[0-9]*)\.html?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlPagePattern();

    // Проверяет только имя файла, отбросив папки.
    public static bool IsHtmlPage(string path) => HtmlPagePattern().IsMatch(FileName(path));

    // Извлекает номер страницы. При отсутствии числа принимает страницу за первую.
    public static int PageNumber(string path) =>
        int.TryParse(HtmlPagePattern().Match(FileName(path)).Groups["page"].Value, out var number) ? number : 1;

    // Берёт часть строки после последнего /. Если разделителя нет, берётся вся строка.
    public static string FileName(string path) => path[(path.LastIndexOf('/') + 1)..];

    // Берёт часть до последнего /. Для файла в корне возвращает пустую строку.
    public static string DirectoryName(string path) =>
        path.LastIndexOf('/') is var slash && slash >= 0 ? path[..slash] : "";

    // Нормализует путь к вложению относительно файла истории. decode включает обработку URL-кодирования.
    internal static string? ResolvePath(string exportPath, string? rawPath, bool decode = false)
    {
        // Пустой путь и строка-заглушка Telegram, начинающаяся скобкой, означают отсутствие пригодного пути.
        if (string.IsNullOrWhiteSpace(rawPath) || rawPath.StartsWith('('))
            return null;

        // По запросу декодирует, например, %20 в пробел. Затем заменяет обратные слеши прямыми.
        var path = (decode ? Uri.UnescapeDataString(rawPath) : rawPath).Replace('\\', '/');
        // Отбрасывает абсолютные пути, внутренние ссылки, схемы с двоеточием и управляющие символы.
        if (path.StartsWith('/') || path.StartsWith('#') || path.Contains(':') || path.Any(char.IsControl))
            return null;

        // Начинает со списка папок, в которых расположен файл истории.
        var parts = DirectoryName(exportPath).Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        // Перебирает части пути к вложению, пропуская пустые фрагменты.
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            // Две точки означают переход на одну папку вверх.
            if (part == "..")
            {
                // Если подниматься уже некуда, путь отклоняется. Иначе убирается последняя папка.
                if (parts.Count == 0)
                    return null;
                parts.RemoveAt(parts.Count - 1);
            }
            // Обычное имя добавляется в путь, одиночная точка пропускается.
            else if (part != ".")
                parts.Add(part);
        }
        // Соединяет части пути через /. Например, из photos и cat.jpg получается photos/cat.jpg. Если частей
        // не осталось, возвращает null.
        return parts.Count == 0 ? null : string.Join('/', parts);
    }

    // Пытается прочитать абсолютную ссылку и принимает только http, https и mailto.
    internal static string? WebLink(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto"
            ? uri.AbsoluteUri
            : null;

    // Создаёт вложение. Берёт заданное название, имя обычного файла из пути или подпись по виду.
    internal static Attachment CreateAttachment(string kind, string? name, string? path, string? preview) =>
        new(kind, name ?? (kind == "file" && path is not null ? FileName(path) : AttachmentName(kind)), path, preview);

    // Выбирает запасное название по техническому типу Telegram.
    private static string AttachmentName(string kind) => kind switch
    {
        // Задаёт подписи для фото, стикеров, видео, голосовых сообщений и аудио. Последняя ветка — общий
        // вариант.
        "photo" => "Фото",
        "sticker" => "Стикер",
        "video_file" or "video_message" or "animation" => "Видео",
        "voice_message" => "Голосовое сообщение",
        "audio_file" => "Аудио",
        _ => "Вложение"
    };
}

// Собирает правила выбора нужного парсера.
public static class ArchiveReader
{
    // Задаёт лимит файла истории в байтах — 256 МиБ.
    private const long MaxHistoryBytes = 256L * 1024 * 1024;

    // Принимает относительные имена файлов и функцию open, которая по имени открывает поток. Поэтому
    // библиотеке не нужен код Windows или Android.
    public static async Task<ChatArchive> ReadAsync(IReadOnlyCollection<string> paths,
        Func<string, Task<Stream>> open, bool directory, CancellationToken cancellationToken = default)
    {
        // В папке сначала ищет result.json в корне. Для одиночного файла проверяет расширение .json.
        var json = directory
            ? paths.FirstOrDefault(path => path.Equals("result.json", StringComparison.OrdinalIgnoreCase))
            : paths.FirstOrDefault(path => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase));

        // Переходит к JSON-разбору, когда найден подходящий файл.
        if (json is not null)
        {
            // Открывает поток, проверяет размер и передаёт чтение TelegramJson. await using освобождает поток
            // при выходе, в том числе при исключении.
            await using var stream = await open(json);
            CheckLength(stream);
            return await TelegramJson.ReadAsync(stream, json, cancellationToken);
        }

        // Для HTML фильтрует подходящие файлы, группирует по папке и упорядочивает группы по имени.
        var groups = paths.Where(path => directory ? ExportFiles.IsHtmlPage(path) : IsHtml(path))
            .GroupBy(ExportFiles.DirectoryName).OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase);
        // Подготавливает список готовых чатов.
        var chats = new List<Chat>();
        // Обрабатывает одну папку страниц за проход цикла.
        foreach (var group in groups)
        {
            // Создаёт один парсер на весь чат, чтобы между страницами сохранялись автор и проверка повторов.
            var parser = new TelegramHtml();
            // Перебирает страницы чата по номеру.
            foreach (var path in group.OrderBy(ExportFiles.PageNumber))
            {
                // Проверяет отмену, открывает страницу, проверяет её размер и добавляет сообщения в парсер.
                cancellationToken.ThrowIfCancellationRequested();
                await using var stream = await open(path);
                CheckLength(stream);
                await parser.AddPageAsync(stream, path, cancellationToken);
            }
            // Строит один чат из всех прочитанных страниц папки.
            chats.Add(parser.Build());
        }

        // Объясняет ошибку, если подходящих JSON или HTML не было.
        if (chats.Count == 0)
            throw new InvalidDataException("Выберите папку с result.json или messages.html либо откройте один из этих файлов.");

        // Оборачивает найденные чаты в ChatArchive.
        return new ChatArchive(chats);
    }

    // Распознаёт расширения HTML для одиночного файла.
    private static bool IsHtml(string path) => path.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".htm", StringComparison.OrdinalIgnoreCase);

    // Объявляет защиту от слишком большого файла.
    private static void CheckLength(Stream stream)
    {
        // Лимит проверяется только у потока, который поддерживает определение длины через Length.
        if (stream.CanSeek && stream.Length > MaxHistoryBytes)
            throw new InvalidDataException("Максимальный размер файла истории составляет 256 МБ.");
    }
}
