// Представь один фрагмент экспорта {"id":15,"text":"Привет"}. Файл ниже читает 15 и «Привет» и помещает их в
// запись Message. Тем же способом он собирает автора, дату, ссылки на вложения и другие поля, когда они есть.

// Подключает разбор дат и стандартный разбор JSON.
using System.Globalization;
using System.Text.Json;

// Задаёт пространство имён библиотеки.
namespace TelegramLogViewer.Core;

// Статический класс парсера JSON.
public static class TelegramJson
{
    // Принимает поток, имя файла для вычисления путей и необязательную отмену. Возвращает задачу с архивом
    // чатов.
    public static async Task<ChatArchive> ReadAsync(Stream stream, string exportPath = "result.json",
        CancellationToken cancellationToken = default)
    {
        // Загружает JSON в JsonDocument. using освобождает его после преобразования в свои модели.
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        // Получает корневой JSON-элемент.
        var root = document.RootElement;
        // Массив messages в корне означает экспорт одного чата. Читает его без заранее известного ID
        // владельца.
        if (root.Get("messages").ValueKind == JsonValueKind.Array)
            return new ChatArchive([ReadChat(root, exportPath, null)]);

        // Для полного экспорта берёт ID владельца из personal_information, добавляя префикс user.
        var userId = root.Get("personal_information").Get("user_id").AsString();
        var ownAuthor = userId is null ? null : $"user{userId}";
        // Объединяет обычные и покинутые чаты, оставляет записи с массивом сообщений, преобразует их и
        // собирает массив.
        var chats = root.Get("chats").Get("list").Items()
            .Concat(root.Get("left_chats").Get("list").Items())
            .Where(item => item.Get("messages").ValueKind == JsonValueKind.Array)
            .Select(item => ReadChat(item, exportPath, ownAuthor))
            .ToArray();

        // Сообщает о неверном или неподдерживаемом экспорте, если список чатов пуст.
        if (chats.Length == 0)
            throw new InvalidDataException("В JSON нет истории чатов Telegram.");

        // Возвращает архив готовых чатов.
        return new ChatArchive(chats);
    }

    // Читает данные одного чата.
    private static Chat ReadChat(JsonElement chat, string exportPath, string? ownAuthor)
    {
        // Перебирает сообщения, один раз извлекает числовой ID, отбрасывает записи без ID и вызывает
        // ReadMessage.
        var messages = chat.Get("messages").Items()
            .Select(item => (Item: item, Id: item.Get("id").AsNumber()))
            .Where(entry => entry.Id.HasValue)
            .Select(entry => ReadMessage(entry.Item, entry.Id.GetValueOrDefault(), exportPath))
            .ToArray();

        // При неизвестном владельце делает дополнительную проверку только для личного чата с известным ID
        // собеседника.
        if (ownAuthor is null && chat.Get("type").AsString() == "personal_chat" &&
            chat.Get("id").AsString() is { } peer)
        {
            // Собирает уникальные ID пользователей, пропустив служебные события и авторов без префикса user.
            var authors = messages.Where(message => !message.IsService).Select(message => message.AuthorId)
                .Where(id => id.StartsWith("user", StringComparison.Ordinal)).Distinct().ToArray();
            // Если авторов ровно двое и один совпадает с собеседником, второй считается владельцем.
            if (authors.Length == 2 && authors.Contains($"user{peer}"))
                ownAuthor = authors.First(id => id != $"user{peer}");
        }

        // Формирует чат из имени, истории и владельца. Подставляет запасное имя при отсутствии названия.
        return new Chat(chat.Get("name").AsString() ?? "Чат Telegram", messages, ownAuthor);
    }

    // Преобразует одну JSON-запись сообщения. ID уже проверен вызывающим кодом.
    private static Message ReadMessage(JsonElement item, long id, string exportPath)
    {
        // Берёт отправителя или участника служебного события. Имя используется как последний запасной вариант
        // для ID.
        var author = item.Get("from").AsString() ?? item.Get("actor").AsString() ?? "Неизвестный автор";
        var authorId = item.Get("from_id").AsString() ?? item.Get("actor_id").AsString() ?? author;
        // Отмечает служебный тип записи.
        var service = item.Get("type").AsString() == "service";
        // Читает поле text для запаса. Сначала пробует извлечь фрагменты из text_entities.
        var text = item.Get("text");
        var parts = item.Get("text_entities").Items().Select(ReadPart).ToArray();
        // Когда готовых сущностей нет, читает text как одну строку или как массив фрагментов. Для остальных
        // типов Items даёт пустой результат.
        if (parts.Length == 0)
            parts = text.ValueKind == JsonValueKind.String ? [ReadPart(text)] : text.Items().Select(ReadPart).ToArray();
        // Для служебного события с пустым текстом создаёт подпись из кода действия, автора и заголовка.
        if (service && parts.All(part => string.IsNullOrWhiteSpace(part.Text)))
            parts = [new TextPart(ServiceText(item.Get("action").AsString(), author, item.Get("title").AsString()))];

        // Создаёт список вложений сообщения.
        var attachments = new List<Attachment>();
        // При наличии photo добавляет фото с путём, приведённым к единому виду и запасной подписью.
        if (item.Get("photo").AsString() is { } photo)
            attachments.Add(ExportFiles.CreateAttachment("photo", null, ExportFiles.ResolvePath(exportPath, photo), null));

        // При наличии file добавляет файл, его тип, имя и возможную миниатюру. Пути вычисляются относительно
        // страницы экспорта.
        if (item.Get("file").AsString() is { } file)
            attachments.Add(ExportFiles.CreateAttachment(item.Get("media_type").AsString() ?? "file",
                item.Get("file_name").AsString(), ExportFiles.ResolvePath(exportPath, file),
                ExportFiles.ResolvePath(exportPath, item.Get("thumbnail").AsString())));

        // Читает реакции и ограничивает количество допустимым диапазоном int. Для пропусков выбирает
        // символ-заполнитель и значение 1.
        var reactions = item.Get("reactions").Items()
            .Select(value => new Reaction(value.Get("emoji").AsString() ?? "✦",
                (int)Math.Clamp(value.Get("count").AsNumber() ?? 1, 1, int.MaxValue)))
            .ToArray();

        // Возвращает полную модель, включая дату, ID исходного сообщения, отметку редактирования и пересылку.
        return new Message(id, authorId, author, ReadDate(item), parts,
            item.Get("reply_to_message_id").AsNumber(), service, item.Get("edited").AsString() is not null,
            item.Get("forwarded_from").AsString(), attachments, reactions);
    }

    // Читает одну текстовую часть.
    private static TextPart ReadPart(JsonElement entity)
    {
        // Обычная строка становится фрагментом со стандартным стилем.
        if (entity.ValueKind == JsonValueKind.String)
            return new TextPart(entity.GetString()!);

        // Для объекта читает его текст и тип оформления, подставляя значения по умолчанию.
        var text = entity.Get("text").AsString() ?? "";
        var style = entity.Get("type").AsString() ?? "plain";
        // Определяет адрес, если тип части обозначает ссылку.
        var href = style switch
        {
            // У link адрес находится в тексте, у text_link — в href. Email превращается в mailto. Остальные
            // части не получают адрес.
            "link" => text,
            "text_link" => entity.Get("href").AsString(),
            "email" => $"mailto:{text}",
            _ => null
        };
        // Создаёт часть текста и проверяет допустимость адреса через WebLink.
        return new TextPart(text, style, ExportFiles.WebLink(href));
    }

    // Разбирает дату сообщения.
    private static DateTime? ReadDate(JsonElement item)
    {
        // Если строка имеет не менее 19 символов, пытается прочитать её начало как дату и время Telegram,
        // независимо от языка устройства.
        var raw = item.Get("date").AsString();
        if (raw is { Length: >= 19 } && DateTime.TryParseExact(raw[..19], "yyyy-MM-dd'T'HH:mm:ss",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date;
        // Если текстовая дата не подошла, читает Unix-время в проверенном диапазоне и переводит его в UTC.
        // Иначе дата отсутствует.
        var unix = item.Get("date_unixtime").AsNumber();
        return unix is >= -62135596800 and <= 253402300799
            ? DateTimeOffset.FromUnixTimeSeconds(unix.Value).UtcDateTime : null;
    }

    // Составляет подпись события. Перед названием действия добавляет автора.
    private static string ServiceText(string? action, string author, string? title) => author + " · " + (action switch
    {
        // Сопоставляет коды Telegram с русскими подписями. В двух действиях вставляет название группы.
        // Последняя ветка покрывает неизвестные действия.
        "create_group" => $"создание группы «{title}»",
        "edit_group_title" => $"новое название «{title}»",
        "invite_members" => "приглашение участников",
        "remove_members" => "удаление участников",
        "join_group_by_link" => "вход по ссылке",
        "pin_message" => "закрепление сообщения",
        "phone_call" => "звонок",
        _ => "событие чата"
    // Заканчивает выражение выбора текста для служебного сообщения.
    });

    // Добавляет удобный вызов element.Get(name). Для отсутствующего поля возвращает пустой JsonElement.
    private static JsonElement Get(this JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    // Даёт последовательность элементов JSON-массива. Для другого типа возвращает пустую коллекцию.
    private static IEnumerable<JsonElement> Items(this JsonElement element) =>
        element.ValueKind == JsonValueKind.Array ? element.EnumerateArray() : [];

    // Начинает преобразование JSON-значения в строку.
    private static string? AsString(this JsonElement element) => element.ValueKind switch
    {
        // Возвращает строку как есть, число — как его исходный текст. Для объекта, массива и других типов
        // возвращает null.
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.GetRawText(),
        _ => null
    };

    // Пытается интерпретировать строковое или числовое значение как целое число long. При неудаче возвращает
    // null.
    private static long? AsNumber(this JsonElement element) =>
        long.TryParse(element.AsString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
}
