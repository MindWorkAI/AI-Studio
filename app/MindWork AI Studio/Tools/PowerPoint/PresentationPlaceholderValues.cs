using System.Globalization;

using AIStudio.Tools.TemplatePlaceholders;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.PowerPoint;

/// <summary>
/// Checks the values of the placeholders of AI Studio which the model wrote for a slide deck, e.g., for
/// <c>{{project.name}}</c>, and turns them into the texts the slides show.
/// </summary>
/// <remarks>
/// <para>
/// The model writes a date as 2026-12-03 and a time as 09:30, so that AI Studio, not the model, writes them in the
/// language of the presentation, e.g., "3. Dezember 2026" in German. A list comes with one entry per line; how the slides
/// show it, PresentationPlaceholderFilling decides. Every other value appears as the model wrote it, and only a value
/// which may take several lines, e.g., an address, may hold line breaks.
/// </para>
/// <para>
/// A value the check refuses never reaches a slide: its placeholder counts as one without a value. An empty value
/// counts the same, since the source material may give none.
/// </para>
/// </remarks>
internal static class PresentationPlaceholderValues
{
    private const string DATE_FORMAT = "yyyy-MM-dd";

    private static readonly string[] TIME_FORMATS = ["HH:mm", "H:mm"];

    /// <summary>
    /// Checks the values the model wrote against the placeholders it was asked for.
    /// </summary>
    /// <param name="written">The values, by their names as the model wrote them, see SlideDeckSpec.Placeholders.</param>
    /// <param name="asked">The placeholders the model was asked for, see PresentationTemplate.PlaceholdersFor.</param>
    /// <param name="issues">Learns what is wrong, written for the model.</param>
    public static void Validate(IReadOnlyDictionary<string, string> written, IReadOnlyList<TemplatePlaceholder> asked, List<string> issues)
    {
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, value) in written)
        {
            if (!PlaceholderCatalog.TryFind(name, out var placeholder) || asked.All(candidate => candidate.Name != placeholder.Name))
            {
                issues.Add($"\"placeholders\" names \"{name}\", which is no placeholder of PLACEHOLDERS. Leave it out.");
                continue;
            }

            if (!named.Add(placeholder.Name))
            {
                issues.Add($"\"placeholders\" names the placeholder \"{placeholder.Name}\" twice. Name each placeholder once.");
                continue;
            }

            if (value.Length > 0 && !TryShow(placeholder, value, CultureInfo.InvariantCulture, out _))
                issues.Add(IssueOf(placeholder));
        }
    }

    /// <summary>
    /// Returns the texts the slides show for the values the model wrote.
    /// </summary>
    /// <param name="written">The values, by their names as the model wrote them, see SlideDeckSpec.Placeholders.</param>
    /// <param name="culture">The language of the presentation, in which a date and a time are written.</param>
    /// <returns>The texts, by the names of their placeholders as the catalog spells them; without the values the check refuses, and without empty ones.</returns>
    public static Dictionary<string, string> Of(IReadOnlyDictionary<string, string> written, CultureInfo culture)
    {
        var shown = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in written)
        {
            if (value.Length > 0 && PlaceholderCatalog.TryFind(name, out var placeholder) && !shown.ContainsKey(placeholder.Name) && TryShow(placeholder, value, culture, out var text))
                shown[placeholder.Name] = text;
        }

        return shown;
    }

    /// <summary>
    /// The text a value shows in the given language; false when the value does not fit its placeholder.
    /// </summary>
    private static bool TryShow(TemplatePlaceholder placeholder, string value, CultureInfo culture, out string text)
    {
        text = string.Empty;
        switch (placeholder.Kind)
        {
            case TemplatePlaceholderKind.DATE:
                if (!DateOnly.TryParseExact(value, DATE_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                    return false;

                text = WordDates.LongDateOf(date, culture);
                return true;

            case TemplatePlaceholderKind.TIME:
                if (!TimeOnly.TryParseExact(value, TIME_FORMATS, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
                    return false;

                text = time.ToString("t", culture);
                return true;

            case TemplatePlaceholderKind.TEXT or TemplatePlaceholderKind.NUMBER when value.Contains('\n'):
                return false;

            default:
                text = value;
                return true;
        }
    }

    private static string IssueOf(TemplatePlaceholder placeholder) => placeholder.Kind switch
    {
        TemplatePlaceholderKind.DATE => $"The value of the placeholder \"{placeholder.Name}\" is no date. Write a date as YYYY-MM-DD, e.g., 2026-03-14, or \"\" when the source material gives none.",
        TemplatePlaceholderKind.TIME => $"The value of the placeholder \"{placeholder.Name}\" is no time. Write a time as HH:mm, e.g., 09:30, or \"\" when the source material gives none.",

        _ => $"The value of the placeholder \"{placeholder.Name}\" has several lines, but it takes one. Write it in one line.",
    };
}