using System.Drawing;
using libPasswordCreator;

namespace wfaPasswordCreator;

public sealed class Form1 : Form
{
    private readonly NumericUpDown length = new()
    {
        Minimum = PasswordGenerator.MinimumLength, Maximum = PasswordGenerator.MaximumLength, Value = 16, Width = 70
    };
    private readonly NumericUpDown count = new()
    {
        Minimum = 1, Maximum = PasswordGenerator.MaximumCount, Value = 5, Width = 70
    };
    private readonly CheckBox lowercase = CreateOption("Строчные");
    private readonly CheckBox uppercase = CreateOption("Прописные");
    private readonly CheckBox digits = CreateOption("Цифры");
    private readonly CheckBox symbols = CreateOption("Спецсимволы");
    private readonly CheckBox exclude = CreateOption("Исключить похожие символы (0, O, 1, I, l)");
    private readonly TextBox result = new()
    {
        AccessibleName = "Список паролей", Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
        ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 11)
    };
    private readonly Label status = new() { AutoSize = true, Margin = new Padding(3, 10, 0, 0) };
    private readonly Button copy = new() { AutoSize = true, Text = "Копировать все", Enabled = false };

    public Form1()
    {
        Text = "Генератор паролей";
        Font = new Font("Segoe UI", 10);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(490, 380);
        ClientSize = new Size(660, 490);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 6
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < 4; row++)
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var generate = new Button { AutoSize = true, Text = "Сгенерировать" };
        generate.Click += Generate;
        copy.Click += Copy;
        AcceptButton = generate;
        length.AccessibleName = "Длина";
        count.AccessibleName = "Количество";

        layout.Controls.Add(Flow(new Label { Text = "Длина", AutoSize = true }, length,
            new Label { Text = "Количество", AutoSize = true }, count), 0, 0);
        layout.Controls.Add(Flow(lowercase, uppercase, digits, symbols), 0, 1);
        layout.Controls.Add(exclude, 0, 2);
        layout.Controls.Add(Flow(generate, copy), 0, 3);
        layout.Controls.Add(result, 0, 4);
        layout.Controls.Add(status, 0, 5);
        Controls.Add(layout);
    }

    private static CheckBox CreateOption(string text) => new() { AutoSize = true, Text = text, Checked = true };

    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        flow.Controls.AddRange(controls);
        return flow;
    }

    private void Generate(object? sender, EventArgs e)
    {
        CharacterGroups groups = 0;
        if (lowercase.Checked) groups |= CharacterGroups.Lowercase;
        if (uppercase.Checked) groups |= CharacterGroups.Uppercase;
        if (digits.Checked) groups |= CharacterGroups.Digits;
        if (symbols.Checked) groups |= CharacterGroups.Symbols;
        try
        {
            var passwords = PasswordGenerator.Generate(new PasswordOptions(
                (int)length.Value, (int)count.Value, groups, exclude.Checked));
            result.Text = string.Join(Environment.NewLine, passwords);
            copy.Enabled = true;
            status.Text = $"Сгенерировано паролей: {passwords.Count}";
        }
        catch (ArgumentException error)
        {
            result.Clear();
            copy.Enabled = false;
            status.Text = error.Message;
        }
    }

    private void Copy(object? sender, EventArgs e)
    {
        try
        {
            Clipboard.SetText(result.Text);
            status.Text = "Список скопирован.";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            status.Text = "Буфер обмена занят. Повторите копирование.";
        }
    }
}
