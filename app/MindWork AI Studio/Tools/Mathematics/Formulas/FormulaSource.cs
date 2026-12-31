namespace AIStudio.Tools.Mathematics.Formulas;

/// <summary>
/// A page where a reader can look a formula up, or read more about it.
/// </summary>
/// <remarks>
/// Whoever adds a source has opened the page and found the formula there. The page has to be open to everybody, and
/// its terms must allow an AI to read it, since a model may open the address with Read Web Page.
/// </remarks>
/// <param name="Title">The title of the page and its publisher, in the language of the page.</param>
/// <param name="Address">The address, which starts with https.</param>
public sealed record FormulaSource(string Title, string Address)
{
    /// <summary>
    /// The language of the page, by its English name.
    /// </summary>
    public string Language { get; init; } = ENGLISH;

    public const string ENGLISH = "English";

    public const string GERMAN = "German";
}