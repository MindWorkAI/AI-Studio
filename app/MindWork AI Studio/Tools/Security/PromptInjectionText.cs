using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Security;

/// <summary>
/// One piece of external content to filter, together with where it came from.
/// </summary>
/// <remarks>
/// Several texts may share one source: a web page contributes its content, title, description,
/// and authors, and the user cares about the page, not about which of its fields carried the
/// injection. Filtering groups its report by source accordingly.
/// </remarks>
/// <param name="Text">The content to filter.</param>
/// <param name="Source">Where the content came from, for the report shown to the user.</param>
public readonly record struct PromptInjectionText(string Text, PromptInjectionSource Source)
{
    /// <summary>
    /// What the text consists of, which decides how the runtime reads it, see PromptInjectionSourceKind.TextKind.
    /// </summary>
    public PromptInjectionTextKind TextKind { get; private init; } = Source.Kind.TextKind;

    /// <summary>
    /// A name which belongs to other content, such as an attachment of a mail or the path of a passage found.
    /// </summary>
    /// <remarks>
    /// The runtime reads it as a name, while the user hears about it together with the content it belongs to.
    /// </remarks>
    /// <param name="name">The name to filter.</param>
    /// <param name="source">Where the content came from, for the report shown to the user.</param>
    /// <returns>The name as a text to filter.</returns>
    public static PromptInjectionText OfName(string name, PromptInjectionSource source) => new(name, source) { TextKind = PromptInjectionTextKind.NAMES };
}