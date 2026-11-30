using AIStudio.Tools;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The bar above a code block or a formula, as in other chat apps: the language it is written in,
/// and its buttons, which are always in sight rather than only under the pointer.
/// </summary>
public partial class CodeBlockHeader
{
    /// <summary>
    /// The name of the language, see LabelOf, or null to show none.
    /// </summary>
    [Parameter]
    public string? Label { get; set; }

    /// <summary>
    /// What the copy button copies: the code of the block, or the formula.
    /// </summary>
    [Parameter]
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// The buttons before the copy button, for example one which saves the block as a file.
    /// </summary>
    [Parameter]
    public RenderFragment? Actions { get; set; }

    /// <summary>
    /// The name the header shows for the language of a block.
    /// </summary>
    /// <remarks>
    /// A format AI Studio writes, such as html, shows its name; any other language shows the name
    /// SourceCodeLanguages gives it, for example C# for csharp, and an unknown one the name the
    /// model wrote. A block whose language is neither named nor clear from its code shows none,
    /// since a wrong guess misleads more than no name.
    /// </remarks>
    /// <param name="language">The language behind the opening fence, or the one recognized in the
    /// code, see CodeLanguageDetector.FenceLanguageOf.</param>
    /// <returns>The name, or null when the language is not known.</returns>
    internal static string? LabelOf(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
            return null;

        if (FileExportFormat.TryFromCodeFenceLanguage(language, out var format))
            return format.LanguageName;

        return SourceCodeLanguages.FromCodeFenceLanguage(language).Name;
    }
}