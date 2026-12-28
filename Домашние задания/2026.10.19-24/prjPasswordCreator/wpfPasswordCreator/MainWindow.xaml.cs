using System.Windows;
using libPasswordCreator;

namespace wpfPasswordCreator;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private void Generate(object sender, RoutedEventArgs e)
    {
        Result.Clear();
        CopyButton.IsEnabled = false;
        if (!int.TryParse(LengthInput.Text, out int length) || !int.TryParse(CountInput.Text, out int count))
        {
            Status.Text = "Укажите длину и количество целыми числами.";
            return;
        }

        CharacterGroups groups = 0;
        if (Lowercase.IsChecked == true) groups |= CharacterGroups.Lowercase;
        if (Uppercase.IsChecked == true) groups |= CharacterGroups.Uppercase;
        if (Digits.IsChecked == true) groups |= CharacterGroups.Digits;
        if (Symbols.IsChecked == true) groups |= CharacterGroups.Symbols;
        try
        {
            var passwords = PasswordGenerator.Generate(new PasswordOptions(length, count, groups, Exclude.IsChecked == true));
            Result.Text = string.Join(Environment.NewLine, passwords);
            CopyButton.IsEnabled = true;
            Status.Text = $"Сгенерировано паролей: {passwords.Count}";
        }
        catch (ArgumentException error)
        {
            Status.Text = error.Message;
        }
    }

    private void Copy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(Result.Text);
            Status.Text = "Список скопирован.";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Status.Text = "Буфер обмена занят. Повторите копирование.";
        }
    }
}
