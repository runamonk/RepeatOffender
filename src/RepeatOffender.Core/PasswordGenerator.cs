using System.Security.Cryptography;

namespace RepeatOffender.Core;

public static class PasswordGenerator
{
    // No look-alikes (Il1O0) and no quotes or backslashes that need escaping when pasted somewhere.
    private const string Letters = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Numbers = "23456789";
    private const string Symbols = "!#$%&*+-=?@^_~";

    // Includes at least one of each chosen kind of character.
    public static string Generate(int length, bool numbers = true, bool symbols = true)
    {
        var sets = new List<string> { Letters };
        if (numbers) sets.Add(Numbers);
        if (symbols) sets.Add(Symbols);
        length = Math.Max(length, sets.Count);

        var all = string.Concat(sets);
        var chars = sets.Select(Pick).Concat(Enumerable.Range(0, length - sets.Count).Select(_ => Pick(all))).ToArray();
        RandomNumberGenerator.Shuffle(chars.AsSpan());
        return new string(chars);
    }

    private static char Pick(string set) => set[RandomNumberGenerator.GetInt32(set.Length)];
}
