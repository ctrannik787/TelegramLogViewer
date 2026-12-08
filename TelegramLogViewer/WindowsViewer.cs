// Main открывает форму Windows. Конструктор размещает кнопки и подписывает их на действия. Подписка означает
// «когда пользователь нажмёт кнопку, вызови эту команду». Draw создаёт видимые строки из того, что подготовил
// Viewer.

// Компилирует этот файл только для Windows. Парная директива закрывает блок в конце файла.
#if WINDOWS
// Подключает Process для открытия вложений через Windows.
using System.Diagnostics;
// Подключает типы собственной библиотеки, в том числе Attachment.
using TelegramLogViewer.Core;
// Задаёт псевдоним Message, чтобы компилятор выбрал модель сообщения библиотеки.
using Message = TelegramLogViewer.Core.Message;

// Пространство имён приложения.
namespace TelegramLogViewer;

// Класс окна наследует стандартный WinForms Form.
internal sealed class WindowsViewer : Form
{
    // Задаёт цвета текста, входящего и исходящего сообщения, выделения и фона истории.
    private static readonly Color Ink = Color.FromArgb(25, 47, 64);
    private static readonly Color Incoming = Color.White;
    private static readonly Color Outgoing = Color.FromArgb(217, 240, 233);
    private static readonly Color Active = Color.FromArgb(255, 231, 153);
    private static readonly Color Canvas = Color.FromArgb(229, 239, 244);
    // Хранит расширения файлов, которые разрешено открывать по нажатию. Сравнение без учёта регистра.
    private static readonly HashSet<string> Viewable = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".mp4", ".webm", ".mp3", ".ogg", ".opus", ".wav", ".pdf", ".txt" };

    // Создаёт общий Viewer с путём в локальных данных пользователя Windows. Path.Combine соединяет части пути
    // по правилам системы.
    private readonly Viewer viewer = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TelegramLogViewer", "chats.json"));
    // Создаёт верхнюю панель, которая подбирает высоту по содержимому.
    private readonly FlowLayoutPanel toolbar = new() { AutoSize = true, Dock = DockStyle.Top, Padding = new(8) };
    // Задаёт вторую верхнюю панель для поиска, первоначально скрытую.
    private readonly FlowLayoutPanel searchbar = new() { AutoSize = true, Dock = DockStyle.Top, Padding = new(8, 0, 8, 6), Visible = false };
    // Задаёт прокручиваемую панель истории. Она занимает свободное место и укладывает строки сверху вниз без
    // переноса в новые колонки.
    private readonly FlowLayoutPanel messages = new()
    {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
        Padding = new(10), BackColor = Canvas
    };
    // Создаёт список чатов без ручного ввода, скрытый до первого импорта.
    private readonly ComboBox chats = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 235, Visible = false };
    // Создаёт поле поиска и текст-подсказку.
    private readonly TextBox query = new() { Width = 230, PlaceholderText = "Текст или имя отправителя" };
    // Создаёт подпись счётчика совпадений, размер определяется содержимым.
    private readonly Label status = new() { AutoSize = true, Padding = new(4, 7, 0, 0) };
    // Объявляет поле кнопки удаления, значение задаётся в конструкторе.
    private readonly Button delete;
    private readonly Button media;
    private int drawVersion;
    // Флаг подавляет обработку событий при программном заполнении списков и очистке поля.
    private bool updating;

    // Выбирает однопоточный режим STA для главного потока, требуемый некоторыми функциями WinForms, в том
    // числе диалогами.
    [STAThread]
    // Точка входа Windows-приложения.
    private static void Main()
    {
        // Инициализирует стандартную конфигурацию WinForms.
        ApplicationConfiguration.Initialize();
        // Создаёт окно и запускает цикл обработки событий. После закрытия окна Run завершается.
        Application.Run(new WindowsViewer());
    }

    // Конструктор строит окно и связывает действия пользователя с обработчиками.
    private WindowsViewer()
    {
        // Устанавливает заголовок, шрифт, цвета, положение на экране, минимальный и стартовый размеры окна.
        Text = Viewer.AppTitle;
        Font = new Font("Segoe UI", 10);
        ForeColor = Ink;
        BackColor = Color.FromArgb(247, 250, 252);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(480, 380);
        Size = new Size(920, 680);

        // Создаёт кнопку поиска с обработчиком в виде лямбды.
        var searchButton = Button("Поиск", () =>
        {
            // Открывать поиск имеет смысл при выбранном чате.
            if (viewer.Chat is null)
                return;
            // Меняет видимость панели на противоположную.
            searchbar.Visible = !searchbar.Visible;
            // Переводит фокус в поле на открытии и очищает запрос на закрытии.
            if (searchbar.Visible)
                query.Focus();
            // Этот блок выполняется, если условие предыдущего if оказалось ложным.
            else
            {
                query.Clear();
                Search();
            }
        });
        // Связывает кнопку удаления с методом DeleteChat.
        media = Button("Вложения", ShowMedia);
        delete = Button("Удалить чат", DeleteChat);
        // Заполняет верхнюю панель кнопками и списком чатов. false означает выбор файла, true означает выбор
        // папки.
        toolbar.Controls.AddRange([Button("Открыть файл", () => Open(false)), Button("Открыть папку", () => Open(true)), chats, searchButton, media, delete]);
        // Добавляет поле, кнопки переходов и счётчик на панель поиска.
        searchbar.Controls.AddRange([query, Button("↑", () => Match(-1)), Button("↓", () => Match(1)), status]);
        // Добавляет три панели в окно. Dock определяет, где они займут место.
        Controls.Add(messages);
        Controls.Add(searchbar);
        Controls.Add(toolbar);
        // Пересчитывает ширину строк при изменении размера области сообщений.
        messages.Resize += (_, _) => ResizeRows();
        // Запрос выполняется после Enter.
        query.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;
            e.SuppressKeyPress = true;
            Search();
        };
        // Слушает переключение чата в списке.
        chats.SelectedIndexChanged += (_, _) =>
        {
            // При действительном выборе пользователя переключает чат, очищает поиск и прокручивает
            // отображение к концу.
            if (!updating && chats.SelectedIndex >= 0)
            {
                viewer.SelectChat(chats.SelectedIndex);
                query.Clear();
                Draw(toBottom: true);
            }
        };
        Shown += async (_, _) =>
        {
            toolbar.Enabled = false;
            try
            {
                await viewer.RestoreAsync();
                if (IsDisposed)
                    return;
                RefreshChats();
                toolbar.Enabled = true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                if (!IsDisposed)
                    MessageBox.Show(this, "Не удалось загрузить сохранённые чаты.", Text);
            }
        };
    }

    // Обработчик открытия экспорта. async void здесь используется для действия кнопки.
    private async void Open(bool folder)
    {
        // Начинает блок, в котором возможна ошибка. Дальше catch обрабатывает указанные ошибки, а finally
        // выполняет завершающие действия, если эти блоки присутствуют.
        try
        {
            // Выбирает стандартный диалог папки или файла. Фильтр показывает JSON, HTML и HTM.
            using CommonDialog dialog = folder
                ? new FolderBrowserDialog { Description = "Папка экспорта Telegram", UseDescriptionForTitle = true }
                : new OpenFileDialog { Filter = "Экспорт Telegram (*.json;*.html;*.htm)|*.json;*.html;*.htm" };
            // Останавливает импорт, если диалог закрыли без подтверждения.
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            // Отключает верхнюю панель на время работы и показывает курсор ожидания.
            toolbar.Enabled = false;
            UseWaitCursor = true;
            // Извлекает выбранный путь с учётом типа диалога.
            var source = dialog is FolderBrowserDialog directory ? directory.SelectedPath : ((OpenFileDialog)dialog).FileName;
            // Для папки на фоновом потоке перечисляет доступные файлы во вложенных папках, пропуская точки
            // повторной обработки Windows. Строит ключи относительно выбранной папки, заменяя обратный слеш
            // прямым. Для файла создаёт одну пару «имя → полный путь».
            var next = folder
                ? await Task.Run(() => Directory.EnumerateFiles(source, "*", new EnumerationOptions
                    { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
                    .ToDictionary(file => Path.GetRelativePath(source, file).Replace('\\', '/'), StringComparer.Ordinal))
                : new Dictionary<string, string> { [Path.GetFileName(source)] = source };
            // Передаёт карту в Viewer. Функция открытия читает файл по пути, Task.FromResult упаковывает
            // поток для ожидаемой сигнатуры.
            await viewer.LoadAsync(next, file => Task.FromResult<Stream>(File.OpenRead(file)), folder);
            // Обновляет список и историю после успешного импорта.
            RefreshChats();
        }
        // Для ошибки формата выводит пояснение библиотеки. Для ошибок ввода-вывода, доступа и JSON выводит
        // общее сообщение.
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            MessageBox.Show(this, error is InvalidDataException ? error.Message : "Не удалось открыть или сохранить выбранный экспорт.", Text);
        }
        // Открывает действия, которые выполняются при выходе из try, в том числе при исключении.
        // Всегда возвращает панели активность и выключает курсор ожидания.
        finally
        {
            toolbar.Enabled = true;
            UseWaitCursor = false;
        }
    }

    // Переносит текущее состояние библиотеки в элементы формы.
    private void RefreshChats()
    {
        // Включает защиту от событий при программном обновлении.
        updating = true;
        // Заменяет названия в списке и выставляет выбранный индекс.
        chats.Items.Clear();
        chats.Items.AddRange(viewer.ChatNames.Cast<object>().ToArray());
        chats.SelectedIndex = viewer.SelectedIndex;
        // Показывает список и кнопку удаления, только если выбран чат.
        delete.Visible = media.Visible = chats.Visible = viewer.Chat is not null;
        // Скрывает панель поиска при пустой библиотеке.
        if (viewer.Chat is null)
            searchbar.Visible = false;
        // Очищает поле без повторного запуска обработчика, снимает флаг и показывает конец истории.
        query.Clear();
        updating = false;
        Draw(toBottom: true);
    }

    // Запускает удаление по нажатию кнопки.
    private async void DeleteChat()
    {
        // Проверяет выбранный чат и запрашивает подтверждение. Кнопка «Нет» выбрана по умолчанию.
        if (viewer.Chat is not { } chat || MessageBox.Show(this, $"Удалить чат «{chat.Name}» из приложения?",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;

        // На время удаления отключает панель.
        toolbar.Enabled = false;
        // Начинает блок, в котором возможна ошибка. Дальше catch обрабатывает указанные ошибки, а finally
        // выполняет завершающие действия, если эти блоки присутствуют.
        try
        {
            // Просит Viewer сохранить список без выбранного чата и затем обновляет окно.
            await viewer.DeleteChatAsync();
            RefreshChats();
        }
        // Показывает сообщение при ошибке диска или прав доступа.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "Не удалось удалить чат.", Text);
        }
        // Включает панель после завершения или ошибки.
        finally { toolbar.Enabled = true; }
    }

    // Вызывается стрелками или Enter при поиске.
    private async void Search()
    {
        if (await viewer.SearchAsync(query.Text) && !IsDisposed)
            Draw();
    }

    private void Match(int step)
    {
        // Переключает совпадение и перерисовывает страницу с учётом фокуса.
        if (!viewer.NextMatch(step))
            return;
        Draw();
    }

    // Рисует историю из текущего состояния Viewer. По умолчанию явная прокрутка к концу выключена.
    private void Draw(bool toBottom = false)
    {
        var version = ++drawVersion;
        var previews = new List<(PictureBox Picture, string Path)>();
        messages.SuspendLayout();
        while (messages.Controls.Count > 0)
            messages.Controls[0].Dispose();

        Control? selected = null;
        foreach (var entry in viewer.History())
        {
            Control row = entry switch
            {
                { Message: { } message } => MessageRow(message, entry, previews),
                { PageStep: not 0 } => Button(entry.Text, () => { viewer.ChangePage(entry.PageStep); Draw(entry.PageStep < 0); }),
                _ => Label(entry.Text)
            };
            messages.Controls.Add(row);
            if (entry.Focused)
                selected = row;
        }

        status.Text = viewer.Matches;
        messages.ResumeLayout();
        ResizeRows();
        messages.PerformLayout();
        BeginInvoke(() =>
        {
            if (version != drawVersion)
                return;
            if (selected is not null)
                messages.ScrollControlIntoView(selected);
            else
                messages.AutoScrollPosition = new Point(0, toBottom ? messages.DisplayRectangle.Height : 0);
            if (toBottom)
                previews.Reverse();
            _ = LoadPreviewsAsync(previews, () => version == drawVersion && !IsDisposed);
        });
    }

    // Создаёт одну строку истории с пузырём сообщения.
    private Panel MessageRow(Message message, Viewer.HistoryRow entry, List<(PictureBox Picture, string Path)> previews)
    {
        // Создаёт вертикальную панель с внутренними отступами и размером по содержимому. Приоритет цветов у
        // фокуса, затем исходящего сообщения, затем входящего.
        var bubble = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Padding = new(10, 5, 10, 5), Margin = new(0),
            BackColor = entry.Focused ? Active : entry.Outgoing ? Outgoing : Incoming
        };
        foreach (var file in message.Attachments)
            AddPreview(bubble, file, previews, new Size(310, 220), fillBubble: true);

        // Для сообщения с ReplyTo добавляет ссылку на ID. Успешный переход в Viewer запускает перерисовку.
        if (message.ReplyTo is { } reply)
        {
            var link = new LinkLabel { AutoSize = true, Text = $"↳ Ответ на сообщение {reply}" };
            link.LinkClicked += (_, _) => { if (viewer.Reply(reply)) Draw(); };
            bubble.Controls.Add(link);
        }

        // Добавляет текст сообщения и цвет подсветки при совпадении.
        var text = Label(entry.Text);
        if (entry.HighlightText)
            text.BackColor = Active;
        bubble.Controls.Add(text);
        // Добавляет элементы каждого вложения.
        foreach (var attachment in message.Attachments)
            AddAttachment(bubble, attachment);

        // Оборачивает пузырь в строку и сохраняет признак исходящего сообщения в Tag для будущего
        // выравнивания.
        var row = new Panel { Tag = entry.Outgoing, Margin = new(0, 2, 0, 2) };
        row.Controls.Add(bubble);
        return row;
    }

    // Добавляет к пузырю предпросмотр и ссылку на вложение, если они доступны.
    private void AddAttachment(Panel bubble, Attachment attachment)
    {
        var original = viewer.GetAttachment(attachment.Path);
        bubble.Controls.Add(original is not null && CanOpen(original)
            ? Link(attachment.Name, () => OpenTarget(original))
            : Label(attachment.Name + (original is null ? " · файл недоступен" : "")));
    }

    private static bool CanOpen(string path) => Viewable.Contains(Path.GetExtension(path)) ||
        Path.GetExtension(path)?.ToLowerInvariant() is ".docx" or ".xlsx" or ".pptx" or ".csv"
            or ".mov" or ".mkv" or ".m4a" or ".flac" or ".zip" or ".7z" or ".rar";

    private void AddPreview(Panel panel, Attachment file, List<(PictureBox Picture, string Path)> previews, Size size,
        bool fillBubble = false)
    {
        var original = viewer.GetAttachment(file.Path);
        var preview = viewer.GetAttachment(file.Preview);
        var path = Viewer.IsImage(preview) ? preview : Viewer.IsImage(original) ? original : null;
        if (path is null)
            return;
        var picture = new PictureBox { Size = size, SizeMode = PictureBoxSizeMode.Zoom,
            Margin = new Padding(3), Tag = fillBubble,
            BackColor = Canvas, AccessibleName = file.Name };
        picture.Disposed += (_, _) => picture.Image?.Dispose();
        if (original is not null && CanOpen(original))
        {
            picture.Cursor = Cursors.Hand;
            picture.Click += (_, _) => OpenTarget(original);
        }
        panel.Controls.Add(picture);
        previews.Add((picture, path));
    }

    // Декодируем по одному файлу в фоне и сохраняем для экрана уменьшенную копию.
    private async Task LoadPreviewsAsync(List<(PictureBox Picture, string Path)> previews, Func<bool> current)
    {
        foreach (var (picture, path) in previews)
        {
            if (!current())
                return;
            var bitmap = await Task.Run(() =>
            {
                try
                {
                    using var source = Image.FromFile(path);
                    var scale = Math.Min(1d, 720d / Math.Max(source.Width, source.Height));
                    return new Bitmap(source, Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
                }
                catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException
                    or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
                {
                    return null;
                }
            });
            if (!current() || picture.IsDisposed)
                bitmap?.Dispose();
            else if (bitmap is not null)
            {
                picture.Image = bitmap;
                if (picture.Tag is true)
                    ResizePreviewAndKeepScroll(picture);
            }
        }
    }

    // Учитываем высоту изображения при компоновке и сохраняем видимое место в истории.
    private void ResizePreviewAndKeepScroll(PictureBox picture)
    {
        if (picture.Parent?.Parent is not Panel row)
            return;
        var offset = -messages.AutoScrollPosition.Y;
        var atEnd = offset >= messages.DisplayRectangle.Height - messages.ClientSize.Height - 2;
        var aboveViewport = messages.PointToClient(picture.PointToScreen(new Point(0, picture.Height))).Y <= 0;
        var oldHeight = row.Height;
        ResizeRow(row, Math.Max(220, messages.ClientSize.Width - 40));
        messages.PerformLayout();
        if (atEnd || aboveViewport)
            messages.AutoScrollPosition = new Point(0, atEnd ? messages.DisplayRectangle.Height : offset + row.Height - oldHeight);
    }

    private void OpenTarget(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { MessageBox.Show(this, "Не удалось открыть выбранный объект.", Text); }
    }

    private static LinkLabel Link(string text, Action action)
    {
        var link = new LinkLabel { AutoSize = true, Text = text, UseMnemonic = false };
        link.LinkClicked += (_, _) => action();
        return link;
    }

    private void ShowMedia()
    {
        if (viewer.Chat is not { } chat)
            return;
        using var window = new Form { Text = $"Вложения · {chat.Name}", StartPosition = FormStartPosition.CenterParent,
            Size = new Size(780, 600), MinimumSize = new Size(480, 350), Font = Font, BackColor = Canvas };
        var tabs = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 108 };
        tabs.Items.AddRange(Viewer.MediaGroups);
        tabs.SelectedIndex = 0;
        var input = new TextBox { Width = 240, PlaceholderText = "Название, ссылка или автор" };
        var count = Label("");
        var content = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new(8) };
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new(8) };
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new(8) };
        var page = 0;
        var request = 0;
        var renderVersion = 0;
        var committed = "";
        Viewer.MediaItem[] items = [];
        var previous = new Button { Text = "←", AutoSize = true, Enabled = false };
        var next = new Button { Text = "→", AutoSize = true, Enabled = false };
        previous.Click += (_, _) => { page--; Render(); };
        next.Click += (_, _) => { page++; Render(); };
        header.Controls.AddRange([tabs, input, Button("Найти", Submit)]);
        footer.Controls.AddRange([previous, next, count]);
        window.Controls.AddRange([content, footer, header]);
        window.FormClosed += (_, _) => { request++; renderVersion++; };
        window.Shown += (_, _) => Find();
        tabs.SelectedIndexChanged += (_, _) => Find();
        input.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;
            e.SuppressKeyPress = true;
            Submit();
        };
        window.ShowDialog(this);

        void Submit()
        {
            committed = input.Text;
            Find();
        }

        async void Find()
        {
            var version = ++request;
            renderVersion++;
            count.Text = "Поиск…";
            previous.Enabled = next.Enabled = false;
            var found = await viewer.FindMediaAsync(tabs.SelectedIndex, committed);
            if (version != request || window.IsDisposed)
                return;
            items = found;
            page = 0;
            Render();
        }

        void Render()
        {
            var version = ++renderVersion;
            var previews = new List<(PictureBox Picture, string Path)>();
            content.SuspendLayout();
            while (content.Controls.Count > 0)
                content.Controls[0].Dispose();
            var start = page * Viewer.MediaPageSize;
            foreach (var item in items.Skip(start).Take(Viewer.MediaPageSize))
            {
                var card = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false,
                    Width = 216, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(8), BackColor = Incoming };
                if (item.File is { } file)
                {
                    AddPreview(card, file, previews, new Size(192, 130));
                    AddAttachment(card, file);
                }
                if (item.Link is { } link)
                    card.Controls.Add(Link(item.Title, () => OpenTarget(link)));
                if (item.Link is not null && item.Detail != item.Title)
                    card.Controls.Add(Label(item.Detail));
                card.Controls.Add(Label($"{item.Message.Author} · {item.Message.Date:dd.MM.yyyy}"));
                foreach (var label in card.Controls.OfType<Label>())
                    label.MaximumSize = new Size(192, 0);
                content.Controls.Add(card);
            }
            content.ResumeLayout();
            content.AutoScrollPosition = Point.Empty;
            previous.Enabled = page > 0;
            next.Enabled = start + Viewer.MediaPageSize < items.Length;
            count.Text = items.Length == 0 ? "Ничего не найдено" : $"{start + 1}–{Math.Min(start + Viewer.MediaPageSize, items.Length)} из {items.Length}";
            _ = LoadPreviewsAsync(previews, () => version == renderVersion && !window.IsDisposed);
        }
    }

    // Пересчитывает геометрию строк и пузырей.
    private void ResizeRows()
    {
        // Берёт ширину области сообщений с запасом под отступы и ставит нижний предел. Временно откладывает
        // пересчёт компоновки.
        var width = Math.Max(220, messages.ClientSize.Width - 40);
        messages.SuspendLayout();
        // Перебирает панели истории и обрабатывает только те, чьим первым элементом является пузырь.
        foreach (var row in messages.Controls.OfType<Panel>())
            ResizeRow(row, width);
        // Возобновляет компоновку после массовых изменений.
        messages.ResumeLayout();
    }

    private static void ResizeRow(Panel row, int width)
    {
        if (row.Controls.Count == 0 || row.Controls[0] is not FlowLayoutPanel bubble)
            return;
        // Картинка и текст используют одну внутреннюю ширину пузыря.
        var contentWidth = Math.Clamp(width - 58, 160, 530);
        bubble.SuspendLayout();
        foreach (var label in bubble.Controls.OfType<Label>())
            label.MaximumSize = new Size(contentWidth, 0);
        foreach (var picture in bubble.Controls.OfType<PictureBox>())
        {
            var height = picture.Image is { } image
                ? (int)Math.Max(1L, (long)contentWidth * image.Height / image.Width) : 220;
            picture.Size = new Size(contentWidth, height);
        }
        bubble.ResumeLayout(true);
        row.Width = width;
        row.Height = bubble.Height + 2;
        bubble.Left = row.Tag is true ? Math.Max(0, width - bubble.Width) : 0;
    }

    // Создаёт подпись с автоматическим размером. UseMnemonic = false отображает амперсанд как символ текста.
    private static Label Label(string text) => new() { AutoSize = true, Text = text, UseMnemonic = false };

    // Общая фабрика кнопок с готовым действием.
    private static Button Button(string text, Action action)
    {
        // Задаёт текст, автоматический размер и отступы кнопки.
        var button = new Button { AutoSize = true, Text = text, Padding = new(4, 1, 4, 1), UseMnemonic = false };
        // Говорит кнопке, что делать при нажатии. action — команда, которую передал код, создавший кнопку.
        // Значки _ показывают, что дополнительные данные о клике здесь не нужны.
        button.Click += (_, _) => action();
        // Возвращает готовую кнопку.
        return button;
    }
}
// Завершает условный блок Windows.
#endif
