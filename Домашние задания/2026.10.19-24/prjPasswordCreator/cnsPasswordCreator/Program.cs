using System.Text;
using libPasswordCreator;

Console.OutputEncoding = Encoding.UTF8;
const string usage = "Использование: cnsPasswordCreator [длина] [количество] [наборы: luds] [--allow-ambiguous]\n"
    + "l — строчные, u — прописные, d — цифры, s — спецсимволы.";

if (args is ["--help"] or ["-h"])
{
    Console.WriteLine(usage);
    return 0;
}

try
{
    var defaults = new PasswordOptions();
    if (args.Length > 4 || (args.Length == 4 && args[3] != "--allow-ambiguous"))
        throw new ArgumentException("Неизвестный параметр.");

    int length = args.Length > 0 ? ParseNumber(args[0], "длина") : defaults.Length;
    int count = args.Length > 1 ? ParseNumber(args[1], "количество") : defaults.Count;
    var groups = args.Length > 2 ? ParseGroups(args[2]) : defaults.Groups;
    var options = new PasswordOptions(length, count, groups, ExcludeAmbiguous: args.Length < 4);

    foreach (string password in PasswordGenerator.Generate(options))
        Console.WriteLine(password);
    return 0;
}
catch (ArgumentException error)
{
    Console.Error.WriteLine(error.Message);
    Console.Error.WriteLine(usage);
    return 1;
}

static int ParseNumber(string text, string name) =>
    int.TryParse(text, out int value) ? value : throw new ArgumentException($"Параметр «{name}» должен быть целым числом.");

static CharacterGroups ParseGroups(string text)
{
    CharacterGroups groups = 0;
    foreach (char character in text.ToLowerInvariant())
    {
        groups |= character switch
        {
            'l' => CharacterGroups.Lowercase,
            'u' => CharacterGroups.Uppercase,
            'd' => CharacterGroups.Digits,
            's' => CharacterGroups.Symbols,
            _ => throw new ArgumentException($"Неизвестный набор символов «{character}».")
        };
    }
    return groups;
}
