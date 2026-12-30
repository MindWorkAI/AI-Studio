namespace AIStudio.Tools.Web;

/// <summary>
/// A formula of a web page.
/// </summary>
/// <param name="Latex">Its LaTeX, without the signs around it.</param>
/// <param name="IsDisplay">Whether it stands on a line of its own.</param>
internal sealed record WebPageFormula(string Latex, bool IsDisplay)
{
    /// <summary>
    /// What stands around a formula which a script of the page typesets in the browser. The longer sign comes first,
    /// since $$ begins with $ as well.
    /// </summary>
    private static readonly Delimiter[] DELIMITERS =
    [
        new("$$", "$$", IsDisplay: true),
        new(@"\[", @"\]", IsDisplay: true),
        new(@"\(", @"\)", IsDisplay: false),
        new("$", "$", IsDisplay: false),
    ];

    /// <summary>
    /// Reads a text which stands between the signs of a formula as a whole, such as $x^2$.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The formula, or null when the text is anything else.</returns>
    public static WebPageFormula? FromDelimited(string text)
    {
        var trimmedText = text.Trim();
        foreach (var delimiter in DELIMITERS)
        {
            if (trimmedText.Length <= delimiter.Open.Length + delimiter.Close.Length ||
                !trimmedText.StartsWith(delimiter.Open, StringComparison.Ordinal) ||
                !trimmedText.EndsWith(delimiter.Close, StringComparison.Ordinal))
                continue;

            // Two formulas with words between them begin and end with the same signs, too:
            var latex = trimmedText[delimiter.Open.Length..^delimiter.Close.Length];
            return latex.Contains(delimiter.Close, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(latex) ? null : new(latex.Trim(), delimiter.IsDisplay);
        }

        return null;
    }

    /// <summary>
    /// The signs in front of a formula and behind it.
    /// </summary>
    private sealed record Delimiter(string Open, string Close, bool IsDisplay);
}