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

    private static int SkipSpaces(string text, int position)
    {
        while (position < text.Length && text[position] is ' ' or '\t' or ' ')
            position++;

        return position;
    }
}