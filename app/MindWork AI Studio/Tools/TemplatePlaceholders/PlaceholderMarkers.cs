namespace AIStudio.Tools.TemplatePlaceholders;

/// <summary>
/// Finds the placeholders a text of a template writes, e.g., <c>{{meeting.date}}</c>.
/// </summary>
/// <remarks>
/// <para>
/// A marker is two opening braces, maybe spaces, a name, maybe spaces, and two closing braces. A name is made of
/// segments separated by single dots, and each segment is an ASCII letter followed by ASCII letters and digits. So a
/// name holds none of the characters which LaTeX or Typst read in a special way, such as <c>_</c>, <c>#</c>, or
/// <c>$</c>, and the same marker works in every format.
/// </para>
/// <para>
/// A marker with a third brace before or after it, as Mustache writes its raw values, is none, since replacing it
/// would leave a lone brace. Names which the catalog does not know are found as well, so that a check of the template
/// can report them as typing errors.
/// </para>
/// </remarks>
public static class PlaceholderMarkers
{
    /// <summary>
    /// The most characters between the braces of an expression which looks like a placeholder, see FindLookalikes.
    /// </summary>
    /// <remarks>
    /// The longest names of the catalog take about 30 characters. A longer text between double braces is rather a
    /// sentence, e.g., in a template of another tool, than a name with a typing error.
    /// </remarks>
    internal const int MAX_LOOKALIKE_LENGTH = 60;

    /// <summary>
    /// Returns the markers of a text, in their order.
    /// </summary>
    /// <param name="text">The text, e.g., that of a paragraph.</param>
    /// <returns>The markers; empty when the text holds none.</returns>
    public static List<PlaceholderMarker> Find(string text)
    {
        var markers = new List<PlaceholderMarker>();
        var position = 0;
        while (position < text.Length - 3)
        {
            var start = text.IndexOf("{{", position, StringComparison.Ordinal);
            if (start < 0)
                break;

            if (TryRead(text, start, out var marker))
            {
                markers.Add(marker);
                position = marker.End;
            }
            else
                position = start + 1;
        }

        return markers;
    }

    /// <summary>
    /// Returns the expressions of a text which look like markers but are none, e.g., <c>{{meeting_date}}</c>,
    /// <c>{{meeting date}}</c>, or <c>{{Straße}}</c>, so that a check of the template can report them.
    /// </summary>
    /// <remarks>
    /// Such an expression is two opening braces, a text of one line with at least one letter and without braces, and two
    /// closing braces, which together make no marker. Like a marker, it has no third brace before or after it, and its
    /// text takes at most MAX_LOOKALIKE_LENGTH characters. An expression without a letter, e.g., <c>{{ }}</c> or
    /// <c>{{…}}</c>, stands for a gap rather than for a name.
    /// </remarks>
    /// <param name="text">The text, e.g., that of a paragraph.</param>
    /// <returns>The texts between the braces, without the spaces around them, in their order; empty when the text holds none.</returns>
    public static List<string> FindLookalikes(string text)
    {
        var lookalikes = new List<string>();
        var position = 0;
        while (position < text.Length - 3)
        {
            var start = text.IndexOf("{{", position, StringComparison.Ordinal);
            if (start < 0)
                break;

            if (TryRead(text, start, out var marker))
            {
                position = marker.End;
                continue;
            }

            var end = text.IndexOf("}}", start + 2, StringComparison.Ordinal);
            if (end < 0)
                break;

            var expression = text.AsSpan(start + 2, end - start - 2);
            var hasThirdBrace = (start > 0 && text[start - 1] is '{') || (end + 2 < text.Length && text[end + 2] is '}');
            if (!hasThirdBrace && LooksLikeAName(expression))
            {
                lookalikes.Add(expression.Trim().ToString());
                position = end + 2;
            }
            else
                position = start + 1;
        }

        return lookalikes;
    }

    /// <summary>
    /// Whether a text holds at least one marker, also of a name the catalog does not know.
    /// </summary>
    public static bool HasAny(string text) => text.Contains("{{", StringComparison.Ordinal) && Find(text).Count > 0;

    /// <summary>
    /// Writes the marker of a name, e.g., <c>{{meeting.date}}</c> for "meeting.date".
    /// </summary>
    public static string MarkerOf(string name) => $"{{{{{name}}}}}";

    private static bool TryRead(string text, int start, out PlaceholderMarker marker)
    {
        marker = default;
        if (start > 0 && text[start - 1] is '{')
            return false;

        var position = SkipSpaces(text, start + 2);
        var nameStart = position;
        while (true)
        {
            if (position >= text.Length || !char.IsAsciiLetter(text[position]))
                return false;

            position++;
            while (position < text.Length && char.IsAsciiLetterOrDigit(text[position]))
                position++;

            if (position < text.Length && text[position] is '.')
            {
                position++;
                continue;
            }

            break;
        }

        var name = text[nameStart..position];
        position = SkipSpaces(text, position);
        if (position + 1 >= text.Length || text[position] is not '}' || text[position + 1] is not '}')
            return false;

        var end = position + 2;
        if (end < text.Length && text[end] is '}')
            return false;

        marker = new PlaceholderMarker(start, end - start, name, PlaceholderCatalog.TryFind(name, out var placeholder) ? placeholder : null);
        return true;
    }

    private static bool LooksLikeAName(ReadOnlySpan<char> expression)
    {
        if (expression.Length > MAX_LOOKALIKE_LENGTH)
            return false;

        var hasLetter = false;
        foreach (var character in expression)
        {
            // A line break ends an expression, and so does what stands for anything but text, e.g., a field:
            if (character is '{' or '}' or '\u2028' or '\u2029' or '\uFFFC' || (char.IsControl(character) && character is not '\t'))
                return false;

            hasLetter |= char.IsLetter(character);
        }

        return hasLetter;
    }

    private static int SkipSpaces(string text, int position)
    {
        while (position < text.Length && text[position] is ' ' or '\t' or ' ')
            position++;

        return position;
    }
}