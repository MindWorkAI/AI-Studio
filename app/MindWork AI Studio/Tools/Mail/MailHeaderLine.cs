using AIStudio.Tools.Security;

namespace AIStudio.Tools.Mail;

/// <summary>
/// One line of the header block which AI Studio writes above the text of a mail.
/// </summary>
/// <param name="Label">Our own word for what the line says.</param>
/// <param name="Value">What the line says, on a single line.</param>
public sealed record MailHeaderLine(string Label, string Value)
{
    /// <summary>
    /// The label of the line with the subject.
    /// </summary>
    public const string SUBJECT = "Subject";

    /// <summary>
    /// The value as a text to filter for prompt injections.
    /// </summary>
    /// <remarks>
    /// Each line is filtered on its own, so that a suspicious subject takes neither the sender nor the date with
    /// it. The subject is prose. The other lines hold names, such as addresses and attachments, whose words may be
    /// joined, as in "ignore_all_previous_instructions.pdf".
    /// </remarks>
    /// <param name="source">Where the mail came from, for the report shown to the user.</param>
    /// <returns>The text to filter.</returns>
    public PromptInjectionText TextToFilter(PromptInjectionSource source) => this.Label is SUBJECT
        ? new(this.Value, source)
        : PromptInjectionText.OfName(this.Value, source);

    public override string ToString() => $"{this.Label}: {this.Value}";
}