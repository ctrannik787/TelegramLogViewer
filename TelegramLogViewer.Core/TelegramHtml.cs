// HTML похож на список вложенных коробок. Например, <div><b>Привет</b></div> содержит жирный текст внутри
// div. Код сначала выделяет теги и текст, затем ищет блоки сообщений и получает из них такие же записи
// Message, как при чтении JSON.

// Подключает разбор дат, HTML-декодирование, UTF-8 и регулярные выражения.
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

// Помещает парсер в пространство имён библиотеки.
namespace TelegramLogViewer.Core;

// Класс одного HTML-чата. partial нужен для генератора регулярных выражений.
public sealed partial class TelegramHtml
{
    // Хранит сообщения всех уже добавленных страниц.
    private readonly List<Message> messages = [];
    // Хранит встреченные ID, чтобы не добавлять дубликаты.
    private readonly HashSet<long> messageIds = [];
    // Сохраняет запасное имя, найденное имя и последнего известного автора.
    private readonly string fallbackName;
    private string? name;
    private string? lastAuthor;

    // При создании запоминает запасное название.
    public TelegramHtml(string fallbackName = "Чат Telegram") => this.fallbackName = fallbackName;

    // Добавляет страницу из потока, получая путь для разрешения вложений и сигнал, по которому можно отменить
    // работу.
    public async Task AddPageAsync(Stream stream, string exportPath, CancellationToken cancellationToken = default)
    {
        // Читает поток как UTF-8 и строит дерево. leaveOpen оставляет закрытие исходного потока вызывающему
        // коду.
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        var root = Parse(await reader.ReadToEndAsync(cancellationToken));
        // Ищет контейнер истории. Останавливает импорт страницы, если его нет.
        if (root.Find("history") is not { } history)
            throw new InvalidDataException("В HTML нет истории чата Telegram.");

        // Берёт название из заголовка, если название ещё не было найдено.
        name ??= root.Find("page_header")?.Find("text")?.Text().Trim();

        // Перебирает непосредственных детей истории с классом message.
        foreach (var node in history.Nodes.Where(node => node.HasClass("message")))
        {
            // Проверяет ID формата message123, читает число после префикса и пропускает повторы.
            var rawId = node.Attr("id");
            if (rawId is null || !rawId.StartsWith("message", StringComparison.Ordinal) ||
                !long.TryParse(rawId.AsSpan(7), CultureInfo.InvariantCulture, out var id) ||
                !messageIds.Add(id))
                continue;

            // Распознаёт служебную строку. Синтетические разделители дат с отрицательным ID не добавляет в
            // историю.
            var service = node.HasClass("service");
            // Telegram emits date separators as synthetic service rows with negative IDs.
            if (service && id < 0)
                continue;

            // Находит тело сообщения. У обычных сообщений запоминает новое имя автора и использует
            // предыдущего для записей без повторённого имени. Служебным записям ставит автора Telegram.
            var body = node.Find("body") ?? node;
            var author = body.Find("from_name")?.DirectText().Trim();
            if (!service && !string.IsNullOrEmpty(author))
                lastAuthor = author;
            author = service ? "Telegram" : lastAuthor ?? "Неизвестный автор";
            // Берёт дату из атрибута title. Разбирает её вместе с GMT-смещением и сохраняет локальную часть
            // времени из экспорта.
            var date = body.Find("date")?.Attr("title");
            var messageDate = DateTimeOffset.TryParseExact(date, "dd.MM.yyyy HH:mm:ss 'GMT'zzz",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate) ? parsedDate.DateTime : (DateTime?)null;

            // Находит ссылку ответа и извлекает ID исходного сообщения. При отсутствии правильного ID ставит
            // null.
            var replyLink = body.Find("reply_to")?.Descendants().FirstOrDefault(child => child.Tag == "a");
            var replyId = ReplyPattern().Match(replyLink?.Attr("href") ?? "").Groups[1].Value;
            var reply = long.TryParse(replyId, CultureInfo.InvariantCulture, out var target)
                ? target : (long?)null;

            // Для события берёт весь текст тела. Для обычной записи разбирает только её блок text и сохраняет
            // части оформления.
            var parts = service ? [new TextPart(body.Text().Trim())]
                : body.Nodes.FirstOrDefault(child => child.HasClass("text")) is { } content
                    ? Parts(content).ToArray() : Array.Empty<TextPart>();
            // Получает имя, указанное в блоке пересылки.
            var forwarded = body.Find("forwarded")?.Find("from_name")?.DirectText().Trim();
            // Перебирает реакции. Берёт эмодзи и указанное количество, а при его отсутствии считает
            // показанных участников. Нижняя граница — 1.
            var reactions = body.Find("reactions")?.Descendants().Where(child => child.HasClass("reaction"))
                .Select(child => new Reaction(child.Find("emoji")?.Text().Trim() ?? "✦",
                    int.TryParse(child.Find("count")?.Text(), out var count) && count > 0
                        ? count : Math.Max(1, child.Descendants().Count(user => user.HasClass("initials")))))
                .ToArray() ?? [];

            // Добавляет готовую запись, включая сведения о редактировании, пересылке, вложениях и реакциях.
            // Для HTML поле ID автора заполнено его именем.
            messages.Add(new Message(id, author, author, messageDate, parts, reply, service,
                date?.Contains("edited", StringComparison.OrdinalIgnoreCase) == true,
                forwarded, ReadAttachments(body, exportPath).ToArray(), reactions));
        }
    }

    // Собирает чат. При пустом названии использует запасное, а сообщения копирует в массив.
    public Chat Build() => new(string.IsNullOrWhiteSpace(name) ? fallbackName : name, messages.ToArray());

    // Описывает извлечение вложений как перечисление.
    private static IEnumerable<Attachment> ReadAttachments(Node body, string exportPath)
    {
        // Выбирает дочерние блоки media_wrap.
        foreach (var media in body.Nodes.Where(node => node.HasClass("media_wrap")))
        {
            // Находит ссылку, изображение и медиатег внутри обёртки.
            var link = media.Descendants().FirstOrDefault(node => node.Tag == "a");
            var image = media.Descendants().FirstOrDefault(node => node.Tag == "img");
            var player = media.Descendants().FirstOrDefault(node => node.Tag is "video" or "audio" or "source");
            // Выбирает адрес оригинала и миниатюры, учитывая запасные атрибуты медиатега.
            var original = link?.Attr("href") ?? player?.Attr("src");
            var thumbnail = image?.Attr("src") ?? player?.Attr("poster");
            // Берёт классы ссылки или самого контейнера.
            var classes = (link ?? media).Attr("class") ?? "";
            // Определяет вид вложения по классу и тегу. Последний запасной вариант — обычный файл.
            var kind = classes.Contains("sticker") ? "sticker"
                : classes.Contains("video") || player?.Tag == "video" ? "video_file"
                : classes.Contains("voice") ? "voice_message"
                : classes.Contains("audio") || player?.Tag == "audio" ? "audio_file"
                : classes.Contains("photo") || image is not null ? "photo" : "file";

            // Берёт подпись, приводит оба пути к единому виду и заменяет коды вроде %20 на обычные символы и
            // возвращает вложение через общую фабрику.
            var title = media.Find("title")?.Text().Trim();
            yield return ExportFiles.CreateAttachment(kind, string.IsNullOrEmpty(title) ? null : title,
                ExportFiles.ResolvePath(exportPath, original, decode: true),
                ExportFiles.ResolvePath(exportPath, thumbnail, decode: true));
        }
    }

    // Собирает текстовые части узла. Параметры передают унаследованный стиль и ссылку.
    private static IEnumerable<TextPart> Parts(Node node, string style = "plain", string? link = null)
    {
        // Пропускает поддеревья script и style при извлечении текста.
        if (node.Tag is "script" or "style")
            yield break;

        // Текстовый узел даёт свой текст, br даёт перенос строки. После этого обработка листа завершена.
        if (node.Tag is "#text" or "br")
        {
            yield return new TextPart(node.Tag == "br" ? "\n" : node.Value, style, link);
            yield break;
        }

        // Выбирает стиль, который будет действовать для дочернего текста.
        style = node.Tag switch
        {
            // Сопоставляет теги с жирным текстом, курсивом, подчёркиванием, кодом и другими стилями. Для
            // неизвестных тегов сохраняет стиль родителя или распознаёт спойлер.
            "b" or "strong" => "bold",
            "i" or "em" => "italic",
            "u" => "underline",
            "s" or "del" or "strike" => "strikethrough",
            "code" => "code",
            "pre" => "pre",
            "blockquote" => "blockquote",
            _ => node.HasClass("spoiler") ? "spoiler" : style
        };
        // Внутри тега a берёт проверенный href. В других тегах передаёт ссылку родителя.
        link = node.Tag == "a" ? ExportFiles.WebLink(node.Attr("href")) : link;
        // Рекурсивно извлекает части из всех дочерних узлов в их исходном порядке.
        foreach (var part in node.Nodes.SelectMany(child => Parts(child, style, link)))
            yield return part;
    }

    // Генерирует регулярное выражение, которое берёт числовой ID из ссылки на сообщение.
    [GeneratedRegex(@"(?:go_to_message|#message)(-?\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex ReplyPattern();

    // Объясняет, что разбирается ограниченная разметка экспорта. Шаблон выделяет комментарии, объявления,
    // теги и текст. Именованные группы хранят тег и хвост с атрибутами.
    // The export uses explicit closing tags and a small set of void tags.
    // Parse it as data so scripts and markup from an archive never reach the page.
    [GeneratedRegex("""<!--[\s\S]*?-->|<![^>]*>|</?(?<tag>[a-zA-Z][\w:-]*)(?<attrs>(?:"[^"]*"|'[^']*'|[^'"><])*)>|[^<]+|<""")]
    private static partial Regex TokenPattern();

    // Генерирует шаблон для имени и значения атрибута. Значение может быть в двойных или одинарных кавычках
    // либо без кавычек.
    [GeneratedRegex("""(?<key>[a-zA-Z_][\w:-]*)\s*=\s*(?:"(?<value>[^"]*)"|'(?<value>[^']*)'|(?<value>[^\s>]+))""")]
    private static partial Regex AttributePattern();

    // Начинает построение простого дерева из текста HTML.
    private static Node Parse(string source)
    {
        // Создаёт общую запись для всей страницы. В стеке хранятся ещё не закрытые теги. Последний открытый
        // тег будет закрываться первым. Затем цикл перебирает найденные теги и куски текста.
        var root = new Node("");
        var stack = new List<Node> { root };
        foreach (Match token in TokenPattern().Matches(source))
        {
            // Берёт очередной фрагмент HTML. Если он начинается с <!, этот фрагмент пропускается, например
            // HTML-комментарий.
            var value = token.Value;
            if (value.StartsWith("<!", StringComparison.Ordinal))
                continue;

            // Нормализует регистр имени тега. Если имени нет, декодирует строку как текст и добавляет её к
            // верхнему узлу стека.
            var tag = token.Groups["tag"].Value.ToLowerInvariant();
            if (tag.Length == 0)
            {
                stack[^1].Nodes.Add(new Node("#text", WebUtility.HtmlDecode(value)));
                continue;
            }

            // При закрывающем теге находит последнее открытие с таким именем. Убирает его и все расположенные
            // выше элементы стека, сохраняя само дерево.
            if (value.StartsWith("</", StringComparison.Ordinal))
            {
                var open = stack.FindLastIndex(node => node.Tag == tag);
                if (open > 0)
                    stack.RemoveRange(open, stack.Count - open);
                continue;
            }

            // Создаёт узел открывающего тега, восстанавливает обычный текст в его атрибутах и добавляет узел
            // к текущему родителю.
            var node = new Node(tag);
            foreach (Match attr in AttributePattern().Matches(token.Groups["attrs"].Value))
                node.Attributes[attr.Groups["key"].Value] = WebUtility.HtmlDecode(attr.Groups["value"].Value);
            stack[^1].Nodes.Add(node);
            // Для одиночных тегов вроде br и img и для тегов с /> стек не меняется.
            if (tag is not ("br" or "img" or "link" or "meta" or "hr" or "input" or "source" or "wbr") &&
                !value.EndsWith("/>", StringComparison.Ordinal))
            {
                // Ограничивает глубину и добавляет обычный открытый узел в стек.
                if (stack.Count == 128)
                    throw new InvalidDataException("HTML-файл содержит слишком много вложенных элементов.");
                stack.Add(node);
            }
        }
        // Возвращает корень дерева для поиска истории.
        return root;
    }

    // Объявляет внутренний тип узла с именем тега и необязательным текстом.
    private sealed class Node(string tag, string value = "")
    {
        // Хранит имя, текст, дочерние узлы и атрибуты. Имена атрибутов сравниваются без учёта регистра.
        public string Tag { get; } = tag;
        public string Value { get; } = value;
        public List<Node> Nodes { get; } = [];
        public Dictionary<string, string> Attributes { get; } = new(StringComparer.OrdinalIgnoreCase);
        // Получает значение атрибута или null.
        public string? Attr(string key) => Attributes.GetValueOrDefault(key);
        // Делит значение class по пробелам и ищет нужный класс целиком.
        public bool HasClass(string name) =>
            Attr("class")?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(name) == true;
        // Возвращает первого потомка с нужным классом.
        public Node? Find(string name) => Descendants().FirstOrDefault(node => node.HasClass(name));
        // Объявляет перечисление потомков узла.
        public IEnumerable<Node> Descendants()
        {
            // Обходит дерево в глубину. Выдаёт ребёнка и затем всех его потомков.
            foreach (var child in Nodes)
            {
                yield return child;
                foreach (var node in child.Descendants())
                    yield return node;
            }
        }
        // Склеивает только текст непосредственных детей, без вложенных тегов.
        public string DirectText() => string.Concat(Nodes.Where(node => node.Tag == "#text").Select(node => node.Value));
        // Склеивает весь текст поддерева по правилам Parts.
        public string Text() => string.Concat(Parts(this).Select(part => part.Text));
    }
}
