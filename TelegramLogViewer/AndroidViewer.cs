// Android сам вызывает OnCreate после запуска экрана. Этот метод размещает кнопки и историю. Позже Android
// вызывает OnActivityResult, когда пользователь закончил выбор файла или папки. Адрес выбранного документа
// приходит вместе с результатом.

// Открывает область, компилируемую для Android.
#if ANDROID
// Подключает Activity, диалоги, Intent и параметры конфигурации Android.
using Android.App;
using Android.Content;
using Android.Content.PM;
// Подключает цвета и растровые изображения, Bundle, доступ к документам и элементы интерфейса.
using Android.Graphics;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Widget;
using Android.Views.InputMethods;
using TelegramLogViewer.Core;
// Имя Uri означает адрес документа Android.
using Uri = Android.Net.Uri;
// Имя Path означает класс стандартных операций с путями C#.
using Path = System.IO.Path;

// Пространство имён приложения.
namespace TelegramLogViewer;

// Описывает экран для Android. MainLauncher добавляет точку входа с иконки, Exported делает её доступной
// системному лаунчеру. ConfigurationChanges указывает, что изменения ориентации и размера обрабатывает
// текущая Activity. Тема светлая, без системной панели действий.
[Activity(Label = Viewer.AppTitle, Theme = "@android:style/Theme.Material.Light.NoActionBar",
    MainLauncher = true, Exported = true, ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize)]
// AndroidViewer наследует Activity, базовый класс экрана.
public sealed class AndroidViewer : Activity
{
    // Хранит цвета фона, текста, исходящих сообщений и выделения.
    private static readonly Color Canvas = Color.Rgb(229, 239, 244);
    private static readonly Color Ink = Color.Rgb(25, 47, 64);
    private static readonly Color Outgoing = Color.Rgb(217, 240, 233);
    private static readonly Color Active = Color.Rgb(255, 231, 153);
    // Объявляет поля общей логики и элементов экрана. null! подавляет предупреждение компилятора, поскольку
    // ссылки будут заполнены в OnCreate.
    private Viewer viewer = null!;
    private LinearLayout toolbar = null!;
    private LinearLayout searchbar = null!;
    private LinearLayout messages = null!;
    private ScrollView scroll = null!;
    private Spinner chats = null!;
    private Button delete = null!;
    private Button media = null!;
    private int drawVersion;
    private EditText query = null!;
    private TextView status = null!;
    // Флаг подавляет события на время программной синхронизации.
    private bool updating;

    // Android вызывает OnCreate для создания экрана. Bundle может содержать переданное системой состояние.
    protected override async void OnCreate(Bundle? bundle)
    {
        // Выполняет обязательную базовую инициализацию Activity.
        base.OnCreate(bundle);
        // Указывает Viewer файл chats.json во внутреннем каталоге приложения FilesDir.
        viewer = new Viewer(Path.Combine(FilesDir!.AbsolutePath, "chats.json"));
        // Создаёт вертикальный корневой контейнер с отступом, учётом системных панелей и фоновым цветом.
        var root = Layout(Orientation.Vertical, 8);
        root.SetFitsSystemWindows(true);
        root.SetBackgroundColor(Canvas);
        // Создаёт заголовок, делает его полужирным и добавляет наверх.
        var title = Text(Viewer.AppTitle, 19);
        title.SetTypeface(null, TypefaceStyle.Bold);
        root.AddView(title);

        // Создаёт горизонтальную панель основных действий.
        toolbar = Layout(Orientation.Horizontal);
        // Добавляет три кнопки равного веса. false передаётся при выборе файла, true при выборе папки,
        // ToggleSearch управляет панелью поиска.
        Weighted(toolbar, Button("Файл", () => Open(false)));
        Weighted(toolbar, Button("Папка", () => Open(true)));
        Weighted(toolbar, Button("Поиск", ToggleSearch));
        // Добавляет панель в корневой контейнер.
        root.AddView(toolbar);

        // Создаёт выпадающий список, который пока скрыт и не занимает место.
        chats = new Spinner(this) { Visibility = ViewStates.Gone };
        // Подключает обработчик выбора элемента списка.
        chats.ItemSelected += (_, e) =>
        {
            // Отбрасывает программные и некорректные события, а также повторный выбор текущего чата.
            if (updating || e.Position < 0 || e.Position >= viewer.ChatCount || e.Position == viewer.SelectedIndex)
                return;
            // Переключает чат, очищает запрос и рисует конец истории.
            viewer.SelectChat(e.Position);
            query.Text = "";
            Draw(toBottom: true);
        };
        // Создаёт строку списка чатов и удаления. Spinner получает доступную ширину, кнопка подтверждения
        // занимает собственную ширину.
        var chatBar = Layout(Orientation.Horizontal);
        Weighted(chatBar, chats);
        media = Button("Вложения", ShowMedia);
        chatBar.AddView(media);
        delete = Button("Удалить чат", ConfirmDelete);
        chatBar.AddView(delete);
        root.AddView(chatBar);

        // Создаёт скрытую поисковую панель и однострочный ввод с подсказкой.
        searchbar = Layout(Orientation.Horizontal);
        searchbar.Visibility = ViewStates.Gone;
        query = new EditText(this) { Hint = "Текст или имя", TextSize = 14 };
        // Подключает обработчик изменения текста.
        SubmitOnEnter(query, Search);
        // Добавляет поле, счётчик и стрелки. Стрелки имеют подписи для специальных возможностей. Панель
        // встраивается в экран.
        Weighted(searchbar, query);
        status = Text("", 12);
        searchbar.AddView(status);
        searchbar.AddView(Button("↑", () => Match(-1), "Предыдущее совпадение"));
        searchbar.AddView(Button("↓", () => Match(1), "Следующее совпадение"));
        root.AddView(searchbar);

        // Помещает вертикальную историю в ScrollView, которая получает оставшуюся высоту. В параметрах −1
        // означает всю доступную ширину, высота 0 дополняется весом 1.
        messages = Layout(Orientation.Vertical, 4);
        scroll = new ScrollView(this) { FillViewport = true };
        scroll.AddView(messages);
        root.AddView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        // Устанавливает построенный контейнер как содержимое Activity.
        SetContentView(root);
        // Восстанавливает сохранённые чаты из хранилища.
        SetBusy(true);
        try
        {
            await viewer.RestoreAsync();
            if (IsFinishing || IsDestroyed)
                return;
            SetBusy(false);
        }
        // При ожидаемой ошибке диска, прав или JSON показывает диалог и блокирует основные действия.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Show("Не удалось загрузить сохранённые чаты.");
            SetBusy(true);
        }
        // Заполняет список и рисует стартовое состояние.
        RefreshChats();
    }

    // Открывает системный выбор документа или папки.
    private void Open(bool folder)
    {
        // Создаёт Intent, то есть запрос системе запустить подходящий экран выбора.
        using var intent = new Intent(folder ? Intent.ActionOpenDocumentTree : Intent.ActionOpenDocument);
        // Для файла допускает все MIME-типы на этапе выбора и просит показывать документы, которые можно
        // открыть потоком.
        if (!folder)
        {
            intent.SetType("*/*");
            intent.AddCategory(Intent.CategoryOpenable);
        }
        // Запрашивает право чтения и возможность закрепить это право.
        intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantPersistableUriPermission);
        // Открывает выбор с кодом запроса 1 для файла и 2 для папки. При отсутствии системного обработчика
        // показывает сообщение.
        try { StartActivityForResult(intent, folder ? 2 : 1); }
        catch (ActivityNotFoundException) { Show("Системный выбор файлов недоступен."); }
    }

    // Получает результат от экрана выбора.
    protected override async void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        // Передаёт результат также базовой реализации.
        base.OnActivityResult(requestCode, resultCode, data);
        // Проверяет подтверждение, известный код запроса и наличие URI. Если пользователь отменил выбор,
        // импорт не стартует.
        if (resultCode != Result.Ok || requestCode is not (1 or 2) || data?.Data is not { } uri)
            return;

        // Начинает блок, в котором возможна ошибка. Дальше catch обрабатывает указанные ошибки, а finally
        // выполняет завершающие действия, если эти блоки присутствуют.
        try
        {
            // Блокирует основные действия и определяет, выбрана ли папка.
            SetBusy(true);
            var directory = requestCode == 2;
            // Для дерева папок пытается закрепить разрешение на чтение для последующих запусков. Отказ
            // источника файлов Android здесь не прерывает текущую попытку импорта.
            if (directory)
            {
                try { ContentResolver!.TakePersistableUriPermission(uri, ActivityFlags.GrantReadUriPermission); }
                catch (Java.Lang.SecurityException) { }
            }
            // Для папки на фоновом потоке строит карту через ReadFolder, для одного файла берёт его
            // отображаемое имя и URI.
            var next = directory ? await Task.Run(() => ReadFolder(uri))
                : new Dictionary<string, string> { [FileName(uri)] = uri.ToString()! };
            // Передаёт карту в Viewer. Функция превращает текст URI обратно в Android Uri и открывает поток
            // через OpenStream.
            await viewer.LoadAsync(next, file => Task.FromResult(OpenStream(Uri.Parse(file)!)), directory);
            // Обновляет экран после успешного импорта.
            RefreshChats();
        }
        // Показывает сообщение об ожидаемых ошибках доступа, ввода-вывода или формата. Ошибка
        // InvalidDataException сохраняет конкретное пояснение.
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or Java.Lang.SecurityException or System.Text.Json.JsonException)
        {
            Show(error is InvalidDataException ? error.Message : "Не удалось открыть или сохранить выбранный экспорт.");
        }
        // В любом случае возвращает доступность элементов.
        finally { SetBusy(false); }
    }

    // Синхронизирует элементы экрана со списком сохранённых чатов.
    private void RefreshChats()
    {
        // Поднимает защитный флаг и передаёт названия Android-адаптеру списка. Адаптер превращает значения
        // массива в элементы списка.
        updating = true;
        var titles = viewer.ChatNames.ToArray();
        chats.Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerDropDownItem, titles);
        // Показывает выбор чата и удаление, если список непуст.
        delete.Visibility = media.Visibility = chats.Visibility = titles.Length > 0 ? ViewStates.Visible : ViewStates.Gone;
        // Выбирает активный чат или скрывает поиск при его отсутствии.
        if (viewer.SelectedIndex >= 0)
            chats.SetSelection(viewer.SelectedIndex);
        // Этот блок выполняется, если условие предыдущего if оказалось ложным.
        else
            searchbar.Visibility = ViewStates.Gone;
        // Очищает поле, возвращает обработку пользовательских событий и показывает конец истории.
        query.Text = "";
        updating = false;
        Draw(toBottom: true);
    }

    // Ставит основные элементы в режим ожидания или возвращает их в активное состояние.
    private void SetBusy(bool busy)
    {
        // Отключает или включает кнопки панели, список выбора и удаление.
        for (var index = 0; index < toolbar.ChildCount; index++)
            toolbar.GetChildAt(index)!.Enabled = !busy;
        delete.Enabled = media.Enabled = chats.Enabled = !busy;
    }

    // Обрабатывает нажатие кнопки удаления.
    private void ConfirmDelete()
    {
        // Завершает обработку при отсутствии активного чата.
        if (viewer.Chat is not { } chat)
            return;

        // Создаёт диалог подтверждения. Отмена закрывает его, положительная кнопка запускает асинхронное
        // удаление.
        new AlertDialog.Builder(this).SetMessage($"Удалить чат «{chat.Name}» из приложения?")!
            .SetNegativeButton("Отмена", (_, _) => { })!
            .SetPositiveButton("Удалить", async (_, _) => await DeleteChatAsync())!.Show();
    }

    // Выполняет подтверждённое удаление.
    private async Task DeleteChatAsync()
    {
        // Блокирует основные элементы на время сохранения.
        SetBusy(true);
        // Начинает блок, в котором возможна ошибка. Дальше catch обрабатывает указанные ошибки, а finally
        // выполняет завершающие действия, если эти блоки присутствуют.
        try
        {
            // Удаляет чат через общую логику и обновляет список после успешной записи.
            await viewer.DeleteChatAsync();
            RefreshChats();
        }
        // Выводит ошибку при проблемах диска или доступа.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Show("Не удалось удалить чат.");
        }
        // Возвращает элементы в активное состояние при любом исходе.
        finally { SetBusy(false); }
    }

    // Строит карту «относительное имя → URI» для вложенных документов.
    private Dictionary<string, string> ReadFolder(Uri tree)
    {
        // Создаёт пустую карту, сравнивающую пути чувствительно к регистру.
        var items = new Dictionary<string, string>(StringComparer.Ordinal);
        // Создаёт стек ещё не обработанных папок и кладёт в него корень. Запись хранит идентификатор
        // документа и префикс относительного пути.
        var dirs = new Stack<(string Id, string Path)>();
        dirs.Push((DocumentsContract.GetTreeDocumentId(tree)!, ""));
        // Извлекает по одной папке, пока стек не пуст.
        while (dirs.TryPop(out var folder))
        {
            // Строит системный URI списка дочерних документов этой папки.
            var children = DocumentsContract.BuildChildDocumentsUriUsingTree(tree, folder.Id)!;
            // Запрашивает из системного источника файлов Android три столбца. using закроет курсор, когда
            // закончится обработка папки.
            using var cursor = ContentResolver!.Query(children, ["document_id", "_display_name", "mime_type"], null, null, null);
            // Пропускает папку, если источник файлов Android не вернул курсор.
            if (cursor is null)
                continue;
            // Переходит по строкам результата запроса.
            while (cursor.MoveToNext())
            {
                // Читает идентификатор документа и видимое имя по номерам столбцов.
                var id = cursor.GetString(0);
                var name = cursor.GetString(1);
                // Пропускает записи без идентификатора или имени и имена со слешем.
                if (id is null || string.IsNullOrEmpty(name) || name.Contains('/'))
                    continue;
                // Добавляет имя к префиксу родительской папки.
                var path = folder.Path + name;
                // Если MIME-тип означает папку, кладёт её в стек для дальнейшего обхода. Слеш отделяет её имя
                // от следующего компонента пути.
                if (cursor.GetString(2) == "vnd.android.document/directory")
                    dirs.Push((id, path + "/"));
                // Этот блок выполняется, если условие предыдущего if оказалось ложным.
                // Для файла сохраняет относительный путь и строковый URI, сформированный источник файлов
                // Androidом.
                else
                    items[path] = DocumentsContract.BuildDocumentUriUsingTree(tree, id)!.ToString()!;
            }
        }
        // Возвращает законченную карту импортируемых файлов.
        return items;
    }

    // Определяет имя одиночного выбранного документа.
    private string FileName(Uri uri)
    {
        // Запрашивает видимое имя. Если результат отсутствует, подставляет result.json.
        using var cursor = ContentResolver!.Query(uri, ["_display_name"], null, null, null);
        return cursor?.MoveToFirst() == true && cursor.GetString(0) is { } name ? name : "result.json";
    }

    // Открывает входной поток через ContentResolver. Если источник файлов Android вернул null, формирует
    // IOException.
    private Stream OpenStream(Uri uri) => ContentResolver!.OpenInputStream(uri) ??
        throw new IOException("Файл недоступен.");

    // Переключает панель поиска.
    private void ToggleSearch()
    {
        // Прекращает действие, когда нет открытого чата.
        if (viewer.Chat is null)
            return;
        // Вычисляет новое состояние видимости. Gone скрывает элемент вместе с выделенным ему местом.
        var visible = searchbar.Visibility != ViewStates.Visible;
        searchbar.Visibility = visible ? ViewStates.Visible : ViewStates.Gone;
        // Ставит фокус в поле при открытии или стирает запрос при закрытии.
        if (visible)
            query.RequestFocus();
        // Этот блок выполняется, если условие предыдущего if оказалось ложным.
        else
        {
            query.Text = "";
            Search();
        }
    }

    // Переключает совпадение поиска.
    private async void Search()
    {
        if (await viewer.SearchAsync(query.Text ?? "") && !IsFinishing && !IsDestroyed)
            Draw();
    }

    private static void SubmitOnEnter(EditText input, Action submit)
    {
        input.SetSingleLine(true);
        input.ImeOptions = ImeAction.Search;
        input.EditorAction += (_, e) =>
        {
            if (e.ActionId != ImeAction.Search && e.Event?.KeyCode != Keycode.Enter)
                return;
            e.Handled = true;
            if (e.Event is null || e.Event.Action == KeyEventActions.Up)
                submit();
        };
    }

    private void Match(int step)
    {
        // Передаёт шаг Viewer и перерисовывает отображение.
        if (viewer.NextMatch(step))
            Draw();
    }

    // Заново строит историю из строк модели.
    private void Draw(bool toBottom = false)
    {
        // Удаляет старые Android-элементы и заводит переменную для выделенного элемента.
        var version = ++drawVersion;
        var previews = new List<(ImageView Picture, string Path, int Width)>();
        messages.RemoveAllViews();
        View? selected = null;
        // Перебирает строки, возвращённые Viewer.History.
        foreach (var entry in viewer.History())
        {
            // Выбирает пузырь, кнопку перелистывания или текстовый элемент. Для даты использует меньший
            // шрифт. Нажатие верхней кнопки просит прокрутить новый блок до конца.
            var item = entry switch
            {
                { Message: { } message } => MessageRow(message, entry, previews),
                { PageStep: not 0 } => Button(entry.Text, () => { viewer.ChangePage(entry.PageStep); Draw(entry.PageStep < 0); }),
                _ => Text(entry.Text, entry.IsDate ? 12 : 14)
            };
            // Выравнивает отдельную строку даты по центру.
            if (entry.IsDate && item is TextView date)
                date.Gravity = GravityFlags.Center;
            // Добавляет Android-элемент и запоминает его для прокрутки, если он выделен.
            messages.AddView(item);
            if (entry.Focused)
                selected = item;
        }

        // Обновляет подпись с числом совпадений.
        status.Text = viewer.Matches;
        // Ставит прокрутку в очередь интерфейса, чтобы размеры новых элементов успели вычислиться. При фокусе
        // показывает сообщение примерно в четверти высоты экрана, иначе переходит к началу или концу блока.
        // Ждём компоновки новой страницы, затем прокручиваем с учётом её полной высоты.
        var observer = scroll.ViewTreeObserver!;
        EventHandler? laidOut = null;
        laidOut = (_, _) =>
        {
            observer.GlobalLayout -= laidOut;
            if (version != drawVersion || IsFinishing || IsDestroyed)
                return;
            if (selected is not null)
                scroll.ScrollTo(0, Math.Max(0, selected.Top - scroll.Height / 4));
            else
                scroll.ScrollTo(0, toBottom ? Math.Max(0, messages.Height - scroll.Height) : 0);
            if (toBottom)
                previews.Reverse();
            _ = LoadPreviewsAsync(previews, () => version == drawVersion && !IsFinishing && !IsDestroyed);
        };
        observer.GlobalLayout += laidOut;
        scroll.RequestLayout();
    }

    // Строит одну строку истории для Android.
    private View MessageRow(TelegramLogViewer.Core.Message message, Viewer.HistoryRow entry, List<(ImageView Picture, string Path, int Width)> previews)
    {
        // Создаёт горизонтальную строку и вертикальный пузырь. Исходящий пузырь выравнивается вправо.
        // Приоритет цвета у фокуса. Размеры −2 означают подгонку под содержимое.
        var line = Layout(Orientation.Horizontal);
        line.SetGravity(entry.Outgoing ? GravityFlags.Right : GravityFlags.Left);
        var bubble = Layout(Orientation.Vertical, 6);
        bubble.SetBackgroundColor(entry.Focused ? Active : entry.Outgoing ? Outgoing : Color.White);
        var maxWidth = Math.Max(1, Resources!.DisplayMetrics!.WidthPixels - Dp(56));
        var width = Math.Min(Dp(420), maxWidth);
        var hasPreview = false;
        foreach (var file in message.Attachments)
            hasPreview |= AddPreview(bubble, file, previews, width, Dp(220), fillBubble: true);
        line.AddView(bubble, new LinearLayout.LayoutParams(hasPreview ? width + Dp(6) * 2 : -2, -2)
            { BottomMargin = Dp(5) });

        // Добавляет кнопку перехода к исходному сообщению для ответа. Перерисовывает экран при успешном
        // переходе.
        if (message.ReplyTo is { } reply)
            bubble.AddView(Button($"↳ Ответ {reply}", () => { if (viewer.Reply(reply)) Draw(); }));
        // Добавляет текст, ограничивает его ширину с учётом ширины дисплея и подчёркивает совпадение цветом
        // фона.
        var label = Text(entry.Text);
        label.SetMaxWidth(hasPreview ? width : maxWidth);
        if (entry.HighlightText)
            label.SetBackgroundColor(Active);
        bubble.AddView(label);

        // Обрабатывает каждое вложение сообщения.
        foreach (var file in message.Attachments)
            AddAttachment(bubble, file);
        return line;
    }

    // Пробует открыть вложение системным приложением.
    private void AddAttachment(LinearLayout panel, Attachment file)
    {
        var path = viewer.GetAttachment(file.Path);
        panel.AddView(path is not null
            ? Button(file.Name, () => OpenTarget(path, isFile: true))
            : Text(file.Name + " · файл недоступен", 12));
    }

    private bool AddPreview(LinearLayout panel, Attachment file, List<(ImageView Picture, string Path, int Width)> previews,
        int width, int height, bool fillBubble = false)
    {
        var original = viewer.GetAttachment(file.Path);
        var thumbnail = viewer.GetAttachment(file.Preview);
        var path = thumbnail is not null && Viewer.IsImage(file.Preview) ? thumbnail
            : original is not null && Viewer.IsImage(file.Path) ? original : null;
        if (path is null)
            return false;
        var picture = new ImageView(this) { ContentDescription = file.Name };
        picture.SetBackgroundColor(Canvas);
        picture.SetScaleType(ImageView.ScaleType.FitCenter);
        if (original is not null)
            picture.Click += (_, _) => OpenTarget(original, isFile: true);
        panel.AddView(picture, new LinearLayout.LayoutParams(fillBubble ? -1 : width, height));
        previews.Add((picture, path, width));
        return true;
    }

    // Размер картинки определяется до декодирования, чтобы не держать оригинал в памяти экрана.
    private async Task LoadPreviewsAsync(List<(ImageView Picture, string Path, int Width)> previews, Func<bool> current)
    {
        foreach (var (picture, path, width) in previews)
        {
            if (!current())
                return;
            using var bitmap = await Task.Run(() =>
            {
                try
                {
                    using var uri = Uri.Parse(path)!;
                    using var options = new BitmapFactory.Options { InJustDecodeBounds = true };
                    using (var probe = OpenStream(uri))
                        BitmapFactory.DecodeStream(probe, null, options);
                    if (options.OutWidth <= 0 || options.OutHeight <= 0)
                        return null;
                    var size = Math.Max(options.OutWidth, options.OutHeight);
                    var sample = 1;
                    while (size / sample > width * 2)
                        sample *= 2;
                    options.InSampleSize = sample;
                    options.InJustDecodeBounds = false;
                    using var input = OpenStream(uri);
                    return BitmapFactory.DecodeStream(input, null, options);
                }
                catch (Exception error) when (error is IOException or Java.IO.IOException
                    or Java.Lang.SecurityException or Java.Lang.OutOfMemoryError or Java.Lang.IllegalArgumentException)
                {
                    return null;
                }
            });
            if (bitmap is null || !current())
                continue;
            if (picture.LayoutParameters is LinearLayout.LayoutParams { Width: -1 } size)
            {
                var location = new int[2];
                picture.GetLocationOnScreen(location);
                var viewport = new int[2];
                scroll.GetLocationOnScreen(viewport);
                var oldOffset = scroll.ScrollY;
                var atEnd = oldOffset >= messages.Height - scroll.Height - 2;
                var oldHeight = size.Height;
                var aboveViewport = location[1] + oldHeight <= viewport[1];
                size.Height = (int)Math.Max(1L, (long)width * bitmap.Height / bitmap.Width);
                var heightChange = size.Height - oldHeight;
                picture.LayoutParameters = size;
                if (heightChange != 0 && (atEnd || aboveViewport))
                {
                    var observer = scroll.ViewTreeObserver!;
                    EventHandler? laidOut = null;
                    laidOut = (_, _) =>
                    {
                        observer.GlobalLayout -= laidOut;
                        if (current() && scroll.ScrollY <= oldOffset)
                            scroll.ScrollTo(0, atEnd ? Math.Max(0, messages.Height - scroll.Height) : oldOffset + heightChange);
                    };
                    observer.GlobalLayout += laidOut;
                }
            }
            picture.SetImageBitmap(bitmap);
        }
    }

    private void ShowMedia()
    {
        if (viewer.Chat is not { } chat)
            return;
        var body = Layout(Orientation.Vertical, 8);
        var groups = new Spinner(this) { Adapter = new ArrayAdapter<string>(this,
            Android.Resource.Layout.SimpleSpinnerDropDownItem, Viewer.MediaGroups) };
        body.AddView(groups);
        var search = Layout(Orientation.Horizontal);
        var input = new EditText(this) { Hint = "Название, ссылка или автор", TextSize = 14 };
        Weighted(search, input);

        body.AddView(search);
        var results = Layout(Orientation.Vertical, 4);
        var viewport = new ScrollView(this);
        viewport.AddView(results);
        body.AddView(viewport, new LinearLayout.LayoutParams(-1, 0, 1));
        var page = 0;
        var footer = Layout(Orientation.Horizontal);
        var count = Text("", 12);
        var previous = new Button(this) { Text = "←", Enabled = false };
        var next = new Button(this) { Text = "→", Enabled = false };
        footer.AddView(previous);
        footer.AddView(next);
        Weighted(footer, count);
        body.AddView(footer);
        var request = 0;
        var renderVersion = 0;
        var committed = "";
        Viewer.MediaItem[] items = [];
        var dialog = new AlertDialog.Builder(this).SetTitle($"Вложения · {chat.Name}")!
            .SetView(body)!.SetNegativeButton("Закрыть", (_, _) => { })!.Create()!;
        search.AddView(Button("Найти", Submit));
        SubmitOnEnter(input, Submit);
        previous.Click += (_, _) => { page--; Render(); };
        next.Click += (_, _) => { page++; Render(); };
        dialog.DismissEvent += (_, _) => { request++; renderVersion++; results.RemoveAllViews(); };
        groups.ItemSelected += (_, _) => { if (dialog.IsShowing) Find(); };
        dialog.Show();
        dialog.Window?.SetLayout(-1, Math.Max(Dp(300), (int)(Resources!.DisplayMetrics!.HeightPixels * 0.86)));
        Find();

        void Submit()
        {
            committed = input.Text ?? "";
            Find();
        }

        async void Find()
        {
            var version = ++request;
            renderVersion++;
            count.Text = "Поиск…";
            previous.Enabled = next.Enabled = false;
            var found = await viewer.FindMediaAsync(Math.Max(0, groups.SelectedItemPosition), committed);
            if (version != request || !dialog.IsShowing || IsFinishing || IsDestroyed)
                return;
            items = found;
            page = 0;
            Render();
        }

        void Render()
        {
            var version = ++renderVersion;
            results.RemoveAllViews();
            var previews = new List<(ImageView Picture, string Path, int Width)>();
            var start = page * Viewer.MediaPageSize;
            foreach (var item in items.Skip(start).Take(Viewer.MediaPageSize))
            {
                var card = Layout(Orientation.Vertical, 5);
                card.SetBackgroundColor(Color.White);
                if (item.File is { } file)
                {
                    AddPreview(card, file, previews, Dp(200), Dp(140));
                    AddAttachment(card, file);
                }
                if (item.Link is { } link)
                    card.AddView(Button(item.Title, () => OpenTarget(link, isFile: false)));
                if (item.Link is not null && item.Detail != item.Title)
                    card.AddView(Text(item.Detail, 12));
                card.AddView(Text($"{item.Message.Author} · {item.Message.Date:dd.MM.yyyy}", 12));
                results.AddView(card, new LinearLayout.LayoutParams(-1, -2) { BottomMargin = Dp(4) });
            }
            viewport.ScrollTo(0, 0);
            previous.Enabled = page > 0;
            next.Enabled = start + Viewer.MediaPageSize < items.Length;
            count.Text = items.Length == 0 ? "Ничего не найдено" : $"{start + 1}–{Math.Min(start + Viewer.MediaPageSize, items.Length)} из {items.Length}";
            _ = LoadPreviewsAsync(previews, () => version == renderVersion && dialog.IsShowing && !IsDestroyed);
        }
    }

    private void OpenTarget(string address, bool isFile)
    {
        // Начинает блок, в котором возможна ошибка. Дальше catch обрабатывает указанные ошибки, а finally
        // выполняет завершающие действия, если эти блоки присутствуют.
        try
        {
            // Запрашивает MIME-тип у системного источника файлов Android.
            using var uri = Uri.Parse(address)!;
            using var intent = new Intent(Intent.ActionView);
            if (isFile)
            {
                var mime = ContentResolver!.GetType(uri) ?? "application/octet-stream";
                intent.SetDataAndType(uri, mime);
                intent.AddFlags(ActivityFlags.GrantReadUriPermission);
            }
            else
                intent.SetData(uri);
            StartActivity(intent);
        }
        // Сообщает об ошибке, если нет обработчика или Android отказал в доступе.
        catch (Exception error) when (error is ActivityNotFoundException or Java.Lang.SecurityException)
        {
            Show("Не удалось открыть вложение.");
        }
    }

    // Показывает сообщение в стандартном диалоге. Кнопка «Закрыть» не требует дополнительного действия.
    private void Show(string message) => new AlertDialog.Builder(this).SetMessage(message)!
        .SetPositiveButton("Закрыть", (_, _) => { })!.Show();

    // Переводит density-independent pixels в физические пиксели экрана, округляя для положительных значений.
    private int Dp(int value) => (int)(value * Resources!.DisplayMetrics!.Density + 0.5f);

    // Создаёт контейнер нужной ориентации, переводит отступ в пиксели, задаёт его по четырём сторонам и
    // возвращает контейнер.
    private LinearLayout Layout(Orientation orientation, int padding = 0)
    {
        var layout = new LinearLayout(this) { Orientation = orientation };
        var pixels = Dp(padding);
        layout.SetPadding(pixels, pixels, pixels, pixels);
        return layout;
    }

    // Создаёт текстовый элемент с указанным размером, цветом и отступами.
    private TextView Text(string text, int size = 14)
    {
        var label = new TextView(this) { Text = text, TextSize = size };
        label.SetTextColor(Ink);
        label.SetPadding(Dp(4), Dp(3), Dp(4), Dp(3));
        return label;
    }

    // Создаёт кнопку, назначает доступное описание и подписывает переданное действие на нажатие.
    private Button Button(string text, Action action, string? description = null)
    {
        var button = new Button(this) { Text = text, TextSize = 12, ContentDescription = description ?? text };
        button.Click += (_, _) => action();
        return button;
    }

    // Добавляет элемент к горизонтальной панели с шириной по весу 1. Элементы с одинаковым весом делят
    // доступное место поровну.
    private static void Weighted(LinearLayout layout, View item) =>
        layout.AddView(item, new LinearLayout.LayoutParams(0, -2, 1));
}
// Закрывает условный блок Android.
#endif
