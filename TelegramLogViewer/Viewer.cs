// Читай этот файл как набор правил, общих для двух экранов. Он помнит выбранный чат и текущую позицию. Файлы
// открывает через способ, который передаёт экран. Кнопки и внешний вид создаются в других файлах.
//
// ПРИМЕР. ТЫ ОТКРЫЛ ЭКСПОРТ И ИЩЕШЬ СЛОВО «ПРИВЕТ»
//
// 1. Нажимаешь «Открыть файл». Интерфейс показывает окно выбора. После выбора он передаёт файл в общий класс
// Viewer.
// 2. Библиотека проверяет, какой файл получила, JSON или HTML. Затем достаёт из него название чата, имена
// авторов, текст, даты и другие данные. Из них она создаёт объекты Chat и Message. Объект здесь — запись с
// несколькими связанными значениями.
// 3. Viewer сохраняет список чатов в свой файл chats.json. При новом запуске Restore читает этот файл
// обратно. Для вложений сохраняются адреса. Сами фото, видео и другие файлы остаются в папке экспорта.
// 4. Экран просит у Viewer строки для показа. Viewer выдаёт до 60 сообщений за раз. Если нужно, он добавляет
// строку с датой и кнопки перехода к соседним сообщениям.
// 5. Ты вводишь «привет». Поиск проходит по всей истории и запоминает номера подходящих сообщений. Viewer
// открывает нужное место, а экран прокручивается к найденному сообщению. Например, поиск найдёт и «Привет!»,
// и «ПРИВЕТ».
//
// С ЧЕГО ПРОЧИТАТЬ КОД
//
// • Viewer.RestoreAsync(). Как приложение загружает сохранённые чаты.
// • Viewer.SearchAsync() и Viewer.NextMatch(). Как приложение принимает запрос и переходит к совпадению.
// • ChatSearch.Find() в Archive.cs. Как программа решает, подходит ли сообщение под запрос.
// • WindowsViewer.cs или AndroidViewer.cs. Как кнопки и поля вызывают эти методы.
// • Остальные файлы можно открыть в решении TelegramLogViewer.slnx.
//
// КАК ЧИТАТЬ КОМАНДЫ C#
//
// • var name = chat.Name; — создаёт переменную name и кладёт в неё название чата. Переменная хранит значение
// под именем. Слева от = имя, справа — значение.
// • Viewer.Search(query) — вызов метода Search с переданным ему запросом. Метод — это группа команд с именем.
// Знакомое по коду viewer.Search(query.Text) означает «вызови Search у объекта viewer и передай в него текст
// из поля query».
// • if (условие) — выполняет следующую команду или блок { }, если условие верно. == сравнивает значения, !=
// проверяет, что они различаются. && означает «и», || означает «или». return заканчивает метод и может
// вернуть ответ.
// • Индексы в списках начинаются с нуля. messages[0] — первое сообщение. messages.Count — сколько всего
// сообщений. При трёх сообщениях индексы 0, 1, 2.
// • foreach (var message in messages) — берёт по одному сообщению из списка и повторяет команды для каждого.
// for обычно использует счётчик. index++ добавляет единицу, index-- вычитает единицу.
// • null — значения пока нет. string? допускает текст или null. x?.Name берёт имя, если x существует. x ?? ""
// подставляет пустой текст, если x содержит null. В записи FilesDir! знак ! справа подавляет предупреждение
// компилятора. Знак ! слева от условия означает «наоборот», например !busy означает «работа окончена или ещё
// не началась».
// • условие ? A : B — взять A, если условие верно, иначе взять B. Например, folder ? 2 : 1 даёт 2 для папки и
// 1 для файла.
// • path => open(files[path]) — небольшая функция. Она получает имя path, находит по нему адрес в files и
// вызывает open с этим адресом.
// • x is { } y — если x содержит значение, сохранить это значение в y. if (Chat is not { } chat) проверяет,
// что чат отсутствует. Когда он есть, дальше его можно использовать под коротким именем chat.
// • async и await помогают ждать результат, например пока читается файл. Пока асинхронная операция
// выполняется, интерфейс может отвечать на другие события. Task.Run запускает переданную работу в фоновом
// потоке.
// • using var закрывает открытый ресурс, например файл, при выходе из блока. await using также дожидается
// закрытия, если для этого нужна async-операция.
// • yield return отдаёт один элемент и запоминает место в методе. Когда следующий элемент понадобится, метод
// продолжит с того же места. yield break завершает выдачу.
// • Where оставляет элементы, которые прошли проверку. Select берёт из каждого элемента нужное значение. Any
// проверяет, есть ли хотя бы один подходящий элемент. ToList и ToArray собирают результат целиком в список
// или массив.
// • [] может означать пустой список. [.. saved, .. added] собирает в один список всё из saved и всё из added.
// [^1] означает последний элемент.
// • public разрешает пользоваться классом или методом извне. private оставляет его внутри класса. static
// позволяет вызвать метод по имени класса. new создаёт объект. readonly у поля ограничивает его
// переназначение после создания объекта.
// • #if WINDOWS и #if ANDROID указывают, какие части кода включить при сборке.
//
// СЛОВА, КОТОРЫЕ ВСТРЕТЯТСЯ В РАЗБОРЕ
//
// • Поток чтения (Stream) — объект, через который программа читает содержимое файла. Поток выполнения —
// отдельное понятие. Это последовательность команд, выполняемых программой. У интерфейса есть свой поток
// выполнения.
// • Карта (Dictionary) хранит пары «ключ → значение». Например, по ключу photos/cat.jpg можно найти полный
// адрес картинки. Ключ здесь — короткое имя.
// • JSON хранит данные в виде полей и списков. Например, {"text":"Привет"} — запись с полем text. HTML
// описывает страницу с помощью тегов, например <b>Привет</b>. У тега могут быть дополнительные сведения. В <a
// href="photo.jpg"> имя такого сведения (атрибута) — href, а значение — photo.jpg.
// • Парсер — код, который распознаёт поля или теги и достаёт из них нужные данные. Регулярное выражение —
// шаблон для проверки текста. Здесь один из шаблонов узнаёт имена страниц вроде messages2.html.
// • URI на Android — адрес документа, который вернула система, например content://… . С ним приложение
// обращается к источнику файлов через Android. MIME-тип — метка вида файла, например image/png.
// • Исключение — сообщение об ошибке во время работы программы. В try помещают команды, где она может
// возникнуть, в catch — что сделать при такой ошибке. finally выполняется при выходе из try, в том числе
// после ошибки.

// Подключает CultureInfo для вывода дат по-русски.
using System.Globalization;
// Подключает JsonSerializer для чтения и записи локального хранилища.
using System.Text.Json;
// Делает доступными модели и функции собственной библиотеки.
using TelegramLogViewer.Core;
// Явно связывает имя Message с типом сообщения из библиотеки.
using Message = TelegramLogViewer.Core.Message;

// Помещает класс в пространство имён приложения.
namespace TelegramLogViewer;

// Объявляет класс Viewer, который используют Windows и Android. При создании Viewer ему сообщают, по какому
// адресу хранить список чатов. Этот адрес называется storagePath. internal оставляет класс доступным внутри
// приложения, а sealed запрещает создавать класс на его основе.
internal sealed class Viewer(string storagePath)
{
    // Задаёт верхнюю границу числа сообщений на странице.
    private const int PageSize = 30;
    public const int MediaPageSize = 20;
    public static readonly string[] MediaGroups = ["Медиа", "Ссылки", "Файлы", "Аудио"];
    // Один раз загружает русскую культуру для оформления дат.
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
    // Хранит индексы найденных сообщений внутри полного списка чата.
    private List<int> results = [];
    // Хранит позицию внутри списка найденных индексов.
    private int result;
    private int searchVersion;
    // Начальный массив сохранённых чатов пуст.
    private SavedChat[] saved = [];
    // Общий заголовок окна и Android-экрана.
    public const string AppTitle = "Просмотрщик логов Telegram";

    // Выбранный индекс можно читать извне, записывает его только Viewer. Значение −1 означает отсутствие
    // выбора.
    public int SelectedIndex { get; private set; } = -1;
    // Свойство Chat отвечает, какой чат нужно показать. Если SelectedIndex меньше нуля, чата нет. Иначе
    // берётся запись с этим номером из saved и из неё извлекается чат.
    public Chat? Chat => SelectedIndex < 0 ? null : saved[SelectedIndex].Chat;
    // Возвращает число сохранённых чатов.
    public int ChatCount => saved.Length;
    // Берёт название каждого сохранённого чата. Эти названия видны в списке выбора чата.
    public IEnumerable<string> ChatNames => saved.Select(item => item.Chat.Name);
    // Границы текущей порции сообщений. Start включён, End исключён.
    private int Start { get; set; }
    private int End { get; set; }
    // Индекс сообщения, на котором нужно поставить фокус.
    private int Focused { get; set; } = -1;
    // Текущая поисковая строка.
    private string Query { get; set; } = "";
    // Подпись счётчика. Пустой запрос даёт пустую подпись, запрос без результатов даёт ноль совпадений, иначе
    // позиция выводится с единицы.
    public string Matches => Query.Length == 0 ? "" : results.Count == 0 ? "0 совпадений" : $"{result + 1} из {results.Count}";

    // Restore отвечает за продолжение работы после перезапуска. Он читает файл, который SaveAsync записал
    // ранее.
    public async Task RestoreAsync()
    {
        // При первом запуске хранилища ещё может не быть. В этом случае метод сразу завершается.
        if (!File.Exists(storagePath))
            return;

        // Открывает сохранённый файл на чтение. using освободит поток в конце метода.
        var restored = await Task.Run(async () =>
        {
            await using var stream = File.OpenRead(storagePath);
            return await JsonSerializer.DeserializeAsync<SavedChat[]>(stream) ?? [];
        });
        SetLibrary(restored, 0);
    }

    // Принимает карту «имя в экспорте → адрес для платформы», функцию открытия адреса и признак импорта
    // папки.
    public async Task LoadAsync(IReadOnlyDictionary<string, string> files, Func<string, Task<Stream>> open, bool folder)
    {
        // Даёт библиотеке список коротких имён файлов и способ открыть файл по имени. Например, по имени
        // result.json функция находит адрес файла в files и вызывает open. Task.Run отправляет разбор в фон,
        // а await ждёт его окончания.
        // Чтение истории и сбор путей вложений выполняются в фоне.
        var added = await Task.Run(async () =>
        {
            var archive = await ArchiveReader.ReadAsync(files.Keys.ToArray(), path => open(files[path]), folder);
            return archive.Chats.Select(chat =>
            {
                var sources = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var attachment in chat.Messages.SelectMany(message => message.Attachments))
                {
                    if (attachment.Path is { } path && files.TryGetValue(path, out var source))
                        sources[path] = source;
                    if (attachment.Preview is { } preview && files.TryGetValue(preview, out var previewSource))
                        sources[preview] = previewSource;
                }
                return new SavedChat(chat, sources);
            }).ToArray();
        });
        // Склеивает старые записи и импортированные. Старое количество записей становится индексом первого
        // добавленного чата.
        await SaveAsync([.. saved, .. added], saved.Length);
    }

    // Удаляет текущий чат из библиотеки приложения.
    public async Task DeleteChatAsync()
    {
        // Если чат не выбран, завершает метод.
        if (SelectedIndex < 0)
            return;

        // Копирует чаты в новый массив, пропуская выбранный чат. Символ _ означает, что сама запись в
        // проверке не нужна. Проверяется только её номер.
        var next = saved.Where((_, index) => index != SelectedIndex).ToArray();
        // Сохраняет новый массив и выбирает ближайший оставшийся индекс. После удаления последнего чата
        // индекс равен −1.
        await SaveAsync(next, Math.Min(SelectedIndex, next.Length - 1));
    }

    // По имени вложения возвращает сохранённый адрес выбранного чата. При отсутствии пути, чата или ключа
    // вернётся null.
    public string? GetAttachment(string? path) => path is not null && SelectedIndex >= 0
        ? saved[SelectedIndex].Files.GetValueOrDefault(path) : null;

    // Записывает переданный массив на диск и после успеха применяет его в памяти.
    private async Task SaveAsync(SavedChat[] next, int selected)
    {
        await Task.Run(async () =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(storagePath)!);
            var temporary = storagePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await using (var stream = File.Create(temporary))
                    await JsonSerializer.SerializeAsync(stream, next);
                File.Move(temporary, storagePath, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        });
        // Переключает данные в памяти только после прохождения сохранения.
        SetLibrary(next, selected);
    }

    // Применяет загруженную или только что записанную библиотеку.
    private void SetLibrary(SavedChat[] next, int selected)
    {
        // Заменяет массив в памяти.
        saved = next;
        // Снимает выбор для пустого массива, иначе передаёт запрошенный индекс.
        SelectChat(next.Length == 0 ? -1 : selected);
    }

    // Переключает текущий чат и сбрасывает состояние просмотра.
    public void SelectChat(int index)
    {
        // Запоминает новый выбор. Свойство Chat начнёт читать запись по этому индексу.
        SelectedIndex = index;
        // Первая страница содержит последние сообщения.
        End = Chat?.Messages.Count ?? 0;
        Start = Math.Max(0, End - PageSize);
        // Убирает фокус, очищает строку и список результатов последнего поиска.
        Focused = -1;
        Query = "";
        results.Clear();
        searchVersion++;
    }

    // Получает новый поисковый запрос из интерфейса.
    public async Task<bool> SearchAsync(string query)
    {
        // Искать можно только при наличии открытого чата.
        if (Chat is not { } chat)
            return false;
        // Убирает пробелы по краям запроса.
        query = query.Trim();
        var version = ++searchVersion;
        List<int> found = query.Length == 0 ? [] : await Task.Run(() => ChatSearch.Find(chat, query).ToList());
        // Не применяет результаты, если за время поиска открыли другой чат или очистили запрос.
        if (version != searchVersion)
            return false;
        Query = query;
        results = found;
        // Снимает прежнее выделение. Устанавливает позицию перед первым результатом и одним шагом открывает
        // первое совпадение.
        result = -1;
        Focused = -1;
        NextMatch(1);
        return true;
    }

    public Task<MediaItem[]> FindMediaAsync(int group, string query)
    {
        var chat = Chat;
        query = query.Trim();
        return Task.Run(() => chat is null ? Array.Empty<MediaItem>() : MediaItems(chat, group)
            .Where(item => item.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.Detail.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.Message.Author.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToArray());
    }

    private static IEnumerable<MediaItem> MediaItems(Chat chat, int group)
    {
        for (var index = chat.Messages.Count - 1; index >= 0; index--)
        {
            var message = chat.Messages[index];
            if (group == 1)
            {
                foreach (var part in message.Parts)
                    if (part.Link is { } link)
                        yield return new MediaItem(part.Text.Length == 0 ? link : part.Text, link, message, Link: link);
                continue;
            }

            foreach (var file in message.Attachments)
            {
                var extension = Path.GetExtension(file.Path)?.ToLowerInvariant();
                var category = file.Kind is "photo" or "sticker" or "video_file" or "video_message" or "animation" ||
                    IsImage(file.Path) || extension is ".mp4" or ".webm" or ".mov" or ".mkv" ? 0
                    : file.Kind is "voice_message" or "audio_file" ||
                    extension is ".mp3" or ".ogg" or ".opus" or ".wav" or ".m4a" or ".flac" ? 3 : 2;
                if (group == category)
                    yield return new MediaItem(file.Name, file.Path ?? "", message, file);
            }
        }
    }

    public static bool IsImage(string? path) => Path.GetExtension(path)?.ToLowerInvariant() is
        ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" or ".bmp";

    public sealed record MediaItem(string Title, string Detail, Message Message, Attachment? File = null, string? Link = null);

    // Переключает поисковое совпадение. Интерфейс передаёт 1 или −1.
    public bool NextMatch(int direction)
    {
        // Пустой список оставляет состояние без изменений и исключает остаток от деления на ноль.
        if (results.Count == 0)
            return false;
        // Знак % даёт остаток от деления. Он позволяет после последнего совпадения снова открыть первое. Если
        // result равен 2, шаг равен 1, а совпадений 3, то (2 + 1 + 3) % 3 равно 0.
        result = (result + direction + results.Count) % results.Count;
        // Берёт индекс сообщения из списка совпадений и передаёт его для фокуса.
        SelectMessage(results[result]);
        return true;
    }

    // Переходит к сообщению, на которое ответили. Возвращает true при успехе.
    public bool Reply(long id)
    {
        // Берёт историю текущего чата или пустой список.
        var messages = Chat?.Messages ?? [];
        // Перебирает индексы истории с нуля.
        for (var index = 0; index < messages.Count; index++)
        {
            // Сравнивает идентификатор сообщения из экспорта с идентификатором в ссылке ответа.
            if (messages[index].Id == id)
            {
                // При совпадении фокусирует найденное сообщение и завершает поиск.
                SelectMessage(index);
                return true;
            }
        }
        // Сообщает вызывающему интерфейсу, что идентификатор не встретился.
        return false;
    }

    // Переключает видимый блок истории.
    public void ChangePage(int direction)
    {
        // Выходит, если чат отсутствует.
        if (Chat is null)
            return;
        // Переходит к более раннему блоку, если до текущего начала есть сообщения.
        if (direction < 0 && Start > 0)
        {
            // Правая граница раннего блока совпадает с прежним началом. Левая отстоит от неё до 60 сообщений.
            End = Start;
            Start = Math.Max(0, End - PageSize);
        }
        // Обрабатывает шаг вперёд, когда за текущим End есть сообщения.
        else if (direction > 0 && End < Chat.Messages.Count)
        {
            // Новый блок начинается на старом End. Правая граница ограничена длиной истории.
            Start = End;
            End = Math.Min(Start + PageSize, Chat.Messages.Count);
        }
        // При ручном перелистывании снимает выделение сообщения.
        Focused = -1;
    }

    // Подготавливает страницу вокруг указанного индекса и устанавливает фокус.
    private void SelectMessage(int index)
    {
        // Пересчитывает границы только если сообщение вне текущего блока.
        if (index < Start || index >= End)
        {
            // Центрирует страницу по возможности. Clamp удерживает начало между нулём и последним допустимым
            // началом.
            Start = Math.Clamp(index - PageSize / 2, 0, Math.Max(0, Chat!.Messages.Count - PageSize));
            // Считает правую границу, ограничивая её размером истории.
            End = Math.Min(Start + PageSize, Chat.Messages.Count);
        }
        // Помечает выбранный индекс для следующей отрисовки.
        Focused = index;
    }

    // Когда экран просит очередную строку истории, этот метод выдаёт её через yield return. Так он по порядку
    // отдаёт сообщения, даты и кнопки.
    public IEnumerable<HistoryRow> History()
    {
        // Сохраняет текущий чат в локальную переменную chat, если он имеется.
        if (Chat is not { } chat)
        {
            // При отсутствии чата выдаёт подсказку импорта и прекращает перечисление.
            yield return new HistoryRow("Откройте JSON, HTML или папку экспорта Telegram.");
            yield break;
        }

        // Если над текущим блоком есть сообщения, выдаёт строку-кнопку с шагом −1.
        if (Start > 0)
            yield return new HistoryRow("Более ранние сообщения", PageStep: -1);
        // Для чата без сообщений выдаёт подпись пустой истории.
        if (chat.Messages.Count == 0)
            yield return new HistoryRow("История пуста.");

        // Запоминает дату последнего выведенного разделителя в текущей порции.
        DateTime? day = null;
        // Перебирает выбранный диапазон, где начало входит, а конец исключён и извлекает сообщение по
        // индексу.
        for (var index = Start; index < End; index++)
        {
            var message = chat.Messages[index];
            // Выделяет календарную дату из времени сообщения. При смене дня запоминает дату и выдаёт русский
            // заголовок-разделитель.
            if (message.Date?.Date is { } date && day != date)
            {
                day = date;
                yield return new HistoryRow(date.ToString("d MMMM yyyy", Russian), IsDate: true);
            }

            // Собирает видимый текст сообщения.
            var text = Describe(message);
            // Передаёт экрану текст сообщения и ответы на три вопроса. Это сообщение владельца чата? На нём
            // сейчас фокус? Есть ли в его тексте поисковая фраза? Для последней проверки «привет» и «Привет»
            // считаются одинаковыми.
            yield return new HistoryRow(text, Message: message, Outgoing: chat.OwnAuthorId == message.AuthorId,
                Focused: Focused == index, HighlightText: Query.Length > 0 && text.Contains(Query, StringComparison.OrdinalIgnoreCase));
        }

        // Если после блока остались сообщения, выдаёт кнопку перехода с шагом 1.
        if (End < chat.Messages.Count)
            yield return new HistoryRow("Более поздние сообщения", PageStep: 1);
    }

    // Собирает видимые части сообщения через перенос строки.
    private static string Describe(Message message) => string.Join("\n", new[]
    {
        // Для обычного сообщения формирует строку автора и времени, если время есть. Для служебного сообщения
        // пропускает эту часть.
        message.IsService ? "" : message.Author + (message.Date is { } date ? $"  ·  {date:HH:mm}" : ""),
        // Добавляет пометку о пересылке при непустом имени источника.
        message.ForwardedFrom is { Length: > 0 } source ? $"Переслано от {source}" : "",
        // Добавляет основной текст.
        message.Text,
        // Преобразует реакции в пары «эмодзи количество» и соединяет пробелами.
        string.Join("  ", message.Reactions.Select(reaction => $"{reaction.Emoji} {reaction.Count}"))
    // Отбрасывает пустые части, чтобы не оставлять лишние переводы строки.
    }.Where(part => part.Length != 0));

    // Объявляет строку для UI как readonly record struct. Поля по умолчанию позволяют из одной модели
    // получить подсказку, кнопку, дату или сообщение.
    public readonly record struct HistoryRow(string Text, Message? Message = null, int PageStep = 0,
        bool IsDate = false, bool Outgoing = false, bool Focused = false, bool HighlightText = false);

    // Определяет форму записи в chats.json. Одна запись хранит чат и карту адресов его файлов.
    private sealed record SavedChat(Chat Chat, Dictionary<string, string> Files);
}
