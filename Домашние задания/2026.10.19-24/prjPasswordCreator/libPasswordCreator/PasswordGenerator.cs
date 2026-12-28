using System.Security.Cryptography;

namespace libPasswordCreator;

[Flags]
public enum CharacterGroups
{
    Lowercase = 1,
    Uppercase = 2,
    Digits = 4,
    Symbols = 8,
    All = Lowercase | Uppercase | Digits | Symbols
}

public sealed record PasswordOptions(
    int Length = 16,
    int Count = 5,
    CharacterGroups Groups = CharacterGroups.All,
    bool ExcludeAmbiguous = true);

public static class PasswordGenerator
{
    public const int MinimumLength = 8;
    public const int MaximumLength = 128;
    public const int MaximumCount = 100;

    private const string Ambiguous = "0O1Il";
    private static readonly (CharacterGroups Group, string Characters)[] Alphabets =
    [
        (CharacterGroups.Lowercase, "abcdefghijklmnopqrstuvwxyz"),
        (CharacterGroups.Uppercase, "ABCDEFGHIJKLMNOPQRSTUVWXYZ"),
        (CharacterGroups.Digits, "0123456789"),
        (CharacterGroups.Symbols, "!@#$%^&*()-_=+[]{};:,.?")
    ];

    public static IReadOnlyList<string> Generate(PasswordOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Length is < MinimumLength or > MaximumLength)
            throw new ArgumentOutOfRangeException(nameof(options.Length),
                $"Длина пароля должна быть от {MinimumLength} до {MaximumLength}.");
        if (options.Count is < 1 or > MaximumCount)
            throw new ArgumentOutOfRangeException(nameof(options.Count),
                $"Количество паролей должно быть от 1 до {MaximumCount}.");
        if (options.Groups == 0 || (options.Groups & ~CharacterGroups.All) != 0)
            throw new ArgumentException("Выберите хотя бы один допустимый набор символов.", nameof(options.Groups));

        var alphabet = Alphabets
            .Where(item => options.Groups.HasFlag(item.Group))
            .SelectMany(item => item.Characters
                .Where(character => !options.ExcludeAmbiguous || !Ambiguous.Contains(character))
                .Select(character => (Character: character, item.Group)))
            .ToArray();

        var passwords = new string[options.Count];
        var buffer = new char[options.Length];
        for (int passwordIndex = 0; passwordIndex < passwords.Length; passwordIndex++)
        {
            CharacterGroups used;
            // Accept only candidates containing every requested group.
            do
            {
                used = 0;
                for (int index = 0; index < buffer.Length; index++)
                {
                    var item = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
                    buffer[index] = item.Character;
                    used |= item.Group;
                }
            } while (used != options.Groups);

            passwords[passwordIndex] = new string(buffer);
        }

        return Array.AsReadOnly(passwords);
    }
}
