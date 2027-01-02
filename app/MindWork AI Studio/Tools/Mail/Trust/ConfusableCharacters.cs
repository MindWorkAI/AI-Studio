using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// Knows which characters look alike, e.g., the Latin "a" and the Cyrillic "а".
/// </summary>
/// <remarks>
/// The knowledge comes from the table confusables.txt, which Unicode publishes for its Technical Standard #39. AI Studio
/// ships it unchanged, together with its license. To update it, replace the file by a newer one from
/// https://www.unicode.org/Public/security/latest/ and check the version which the tests name.
/// </remarks>
public sealed class ConfusableCharacters
{
    internal const string TABLE_PATH = "Tools/Mail/Trust/confusables.txt";

    /// <summary>
    /// What the table does not know, but what reads alike in many fonts when written side by side.
    /// </summary>
    private static readonly (string Written, string ReadAs)[] LOOK_ALIKE_PAIRS = [("vv", "w"), ("cl", "d")];

    private readonly FrozenDictionary<int, string> replacements;

    private ConfusableCharacters(FrozenDictionary<int, string> replacements) => this.replacements = replacements;

    /// <summary>
    /// How many characters the table replaces.
    /// </summary>
    internal int Count => this.replacements.Count;

    /// <summary>
    /// Reads the table which comes with AI Studio.
    /// </summary>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The characters which look alike.</returns>
    /// <exception cref="FileNotFoundException">The app comes without the table. Without it, no imitation would be found, so nobody may take the silence for a good sign.</exception>
    public static async Task<ConfusableCharacters> LoadAsync(CancellationToken token = default)
    {
        var table = await AppResources.ReadTextAsync(TABLE_PATH, token);
        return string.IsNullOrWhiteSpace(table)
            ? throw new FileNotFoundException("AI Studio misses the table of characters which look alike.", TABLE_PATH)
            : Parse(table);
    }

    /// <summary>
    /// Reads a table in the format of Unicode.
    /// </summary>
    /// <param name="table">The table: a character, what it looks like, and a type in each line, all separated by semicolons, with comments behind a number sign.</param>
    /// <returns>The characters which look alike.</returns>
    internal static ConfusableCharacters Parse(string table)
    {
        var replacements = new Dictionary<int, string>();
        Span<Range> fields = stackalloc Range[3];
        foreach (var line in table.AsSpan().EnumerateLines())
        {
            var commentStart = line.IndexOf('#');
            var content = commentStart < 0 ? line : line[..commentStart];
            if (content.Split(fields, ';', StringSplitOptions.TrimEntries) < 2)
                continue;

            if (ReadCharacters(content[fields[0]]) is { Length: > 0 } source && ReadCharacters(content[fields[1]]) is { Length: > 0 } target)
                replacements[char.ConvertToUtf32(source, 0)] = target;
        }

        return new(replacements.ToFrozenDictionary());
    }

    /// <summary>
    /// Reduces a text to what a reader sees in it, so that two texts which look alike become the same one.
    /// </summary>
    /// <remarks>
    /// The result serves only to compare it with another one: it is not meant to be read, since, e.g., every "m" becomes
    /// "rn". The table turns "0" into the capital "O", so the case of the letters goes last. Whoever wants the text to be
    /// compared as it was written passes it that way, because a capital "I" looks like an "l", while an "i" does not.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <returns>The reduced text.</returns>
    public string Reduce(string text)
    {
        var reduced = new StringBuilder(text.Length);
        foreach (var rune in text.Normalize(NormalizationForm.FormD).EnumerateRunes())
            reduced.Append(this.replacements.GetValueOrDefault(rune.Value) ?? rune.ToString());

        var result = reduced.ToString().Normalize(NormalizationForm.FormD).ToLowerInvariant();
        foreach (var (written, readAs) in LOOK_ALIKE_PAIRS)
            result = result.Replace(written, readAs, StringComparison.Ordinal);

        return result;
    }

    /// <summary>
    /// Reads characters which are written as their numbers, e.g., "0072 006E" for "rn".
    /// </summary>
    private static string ReadCharacters(ReadOnlySpan<char> numbers)
    {
        var characters = new StringBuilder();
        foreach (var range in numbers.Split(' '))
            if (int.TryParse(numbers[range], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number) && Rune.TryCreate(number, out var rune))
                characters.Append(rune.ToString());

        return characters.ToString();
    }
}