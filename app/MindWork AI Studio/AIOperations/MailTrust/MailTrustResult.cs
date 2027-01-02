using AIStudio.Tools.Mail.Trust;

namespace AIStudio.AIOperations.MailTrust;

/// <summary>
/// The result of rating a mail by its warning signs.
/// </summary>
/// <param name="IsAnswered">Whether the model gave a usable answer.</param>
/// <param name="Issue">Why there is no usable answer; empty when there is one.</param>
/// <param name="Level">The level the model chose, or the best one which the signs it found allow when that one is worse; null unless IsAnswered is true.</param>
/// <param name="Reasons">Why it chose the level, one sentence each. They come from the model, which read the mail, so filter them before they reach another model.</param>
public sealed record MailTrustResult(bool IsAnswered, string Issue, MailTrustLevel? Level, IReadOnlyList<string> Reasons)
{
    /// <summary>
    /// A result with a level.
    /// </summary>
    /// <param name="level">The level, see Level.</param>
    /// <param name="reasons">Why it did so.</param>
    /// <returns>The result, with IsAnswered being true.</returns>
    public static MailTrustResult Answered(MailTrustLevel level, IReadOnlyList<string> reasons) => new(true, string.Empty, level, reasons);

    /// <summary>
    /// A result without a usable answer, e.g., because the model gave none or its JSON was not what the prompt asks for.
    /// </summary>
    /// <param name="issue">Why there is no usable answer.</param>
    /// <returns>The result, with IsAnswered being false.</returns>
    public static MailTrustResult NotAnswered(string issue) => new(false, issue, null, []);
}