using libPasswordCreator;

namespace mauiPasswordCreator;

public partial class MainPage : ContentPage
{
    public MainPage() => InitializeComponent();

    private void Generate(object? sender, EventArgs e)
    {
        Result.Text = string.Empty;
        CopyButton.IsEnabled = false;
        if (!int.TryParse(LengthInput.Text, out int length) || !int.TryParse(CountInput.Text, out int count))
        {
            Status.Text = "Укажите длину и количество целыми числами.";
            return;
        }

        CharacterGroups groups = 0;
        if (Lowercase.IsChecked) groups |= CharacterGroups.Lowercase;
        if (Uppercase.IsChecked) groups |= CharacterGroups.Uppercase;
        if (Digits.IsChecked) groups |= CharacterGroups.Digits;
        if (Symbols.IsChecked) groups |= CharacterGroups.Symbols;
        try
        {
            var passwords = PasswordGenerator.Generate(new PasswordOptions(length, count, groups, Exclude.IsChecked));
            Result.Text = string.Join(Environment.NewLine, passwords);
            CopyButton.IsEnabled = true;
            Status.Text = $"Сгенерировано паролей: {passwords.Count}";
        }
        catch (ArgumentException error)
        {
            Status.Text = error.Message;
        }
    }

    private async void Copy(object? sender, EventArgs e)
    {
        try
        {
            await Clipboard.Default.SetTextAsync(Result.Text);
            Status.Text = "Список скопирован.";
        }
        catch (Exception)
        {
            Status.Text = "Не удалось записать список в буфер обмена.";
        }
    }
}
