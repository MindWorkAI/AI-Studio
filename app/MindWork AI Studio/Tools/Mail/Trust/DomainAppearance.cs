using System.Text;

using MimeKit.Utils;

namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// What a reader sees in a domain, as opposed to what it is.
/// </summary>
/// <remarks>
/// Only the registered part counts, e.g., "example.org" of "mail.example.org": whoever owns a domain names the servers below
/// it as they like.
/// </remarks>
public sealed class DomainAppearance
{
    /// <summary>
    /// From how many characters on one different character is worth a hint.
    /// </summary>
    /// <remarks>
    /// Short names differ in one character all the time, and their owners have nothing to do with each other.
    /// </remarks>
    private const int MIN_LENGTH_FOR_SIMILARITY = 6;

    private readonly string reduced;
    private readonly string reducedAsWritten;

    private DomainAppearance(string domain, string reduced, string reducedAsWritten, bool imitatesLatin)
    {
        this.Domain = domain;
        this.reduced = reduced;
        this.reducedAsWritten = reducedAsWritten;
        this.ImitatesLatin = imitatesLatin;
    }

    /// <summary>
    /// The registered domain, in Unicode and in lower case.
    /// </summary>
    public string Domain { get; }

    /// <summary>
    /// Whether the domain mixes letters of several scripts so that it reads like plain Latin.
    /// </summary>
    /// <remarks>
    /// Mixing alone is fine: Japanese names mix three scripts and often contain Latin letters as well. Nobody mixes scripts
    /// for a name which reads as if it had only Latin letters, except to deceive.
    /// </remarks>
    public bool ImitatesLatin { get; }

    /// <summary>
    /// Whether the domain has letters beyond the basic Latin ones.
    /// </summary>
    public bool HasForeignLetters => !Ascii.IsValid(this.Domain);

    /// <summary>
    /// Looks at a domain.
    /// </summary>
    /// <param name="domain">The domain as it was written, with or without the names of servers in front.</param>
    /// <param name="characters">The characters which look alike.</param>
    /// <returns>What a reader sees in it.</returns>
    public static DomainAppearance Of(string domain, ConfusableCharacters characters)
    {
        var asWritten = MailDomains.OrganizationOf(MailDomains.Decode(domain)).Normalize(NormalizationForm.FormC);
        var normalized = asWritten.ToLowerInvariant();
        var imitatesLatin = normalized.Split('.').Any(label => !Ascii.IsValid(label) && Ascii.IsValid(characters.Reduce(label)) && IsMixture(label));
        return new(normalized, characters.Reduce(normalized), characters.Reduce(asWritten), imitatesLatin);
    }

    /// <summary>
    /// Whether this domain looks the same as another one, although it is a different one.
    /// </summary>
    /// <remarks>
    /// The domain counts both in lower case and as it was written, because a capital "I" passes for an "l". The other one,
    /// which AI Studio knows, counts only in lower case.
    /// </remarks>
    /// <param name="known">The domain it may imitate.</param>
    public bool LooksLike(DomainAppearance known) => this.Domain.Length > 0
        && !string.Equals(this.Domain, known.Domain, StringComparison.Ordinal)
        && (string.Equals(this.reduced, known.reduced, StringComparison.Ordinal) || string.Equals(this.reducedAsWritten, known.reduced, StringComparison.Ordinal));

    /// <summary>
    /// Whether this domain differs from another one in a single place: one character more, less, or different, or two swapped.
    /// </summary>
    /// <remarks>
    /// This proves nothing, since many owners have similar names.
    /// </remarks>
    /// <param name="known">The domain it may imitate.</param>
    public bool IsSimilarTo(DomainAppearance known) =>
        Math.Min(NameLengthOf(this.Domain), NameLengthOf(known.Domain)) >= MIN_LENGTH_FOR_SIMILARITY && IsOneEditApart(this.Domain, known.Domain);

    /// <summary>
    /// Whether the letters of a label come from scripts which do not belong together, with ASCII counting as Latin.
    /// </summary>
    /// <remarks>
    /// The check expects a whole address. A digit as its name belongs to no script, so that only the label counts. Any reason
    /// to refuse the label counts, e.g., a letter which no domain may contain.
    /// </remarks>
    private static bool IsMixture(string label) => !SmtpUtf8AddressValidator.TryValidate($"1@{label}", SmtpUtf8AddressValidationOptions.AsciiIsLatin, out _);

    private static int NameLengthOf(string domain)
    {
        var dot = domain.IndexOf('.');
        return dot < 0 ? domain.Length : dot;
    }

    private static bool IsOneEditApart(string text, string otherText)
    {
        var (shorter, longer) = text.Length <= otherText.Length ? (text, otherText) : (otherText, text);
        if (longer.Length - shorter.Length > 1)
            return false;

        var start = shorter.AsSpan().CommonPrefixLength(longer);
        if (shorter.Length < longer.Length)
            return shorter.AsSpan(start).SequenceEqual(longer.AsSpan(start + 1));

        if (start == shorter.Length)
            return false;

        if (shorter.AsSpan(start + 1).SequenceEqual(longer.AsSpan(start + 1)))
            return true;

        return start + 1 < shorter.Length
            && shorter[start] == longer[start + 1]
            && shorter[start + 1] == longer[start]
            && shorter.AsSpan(start + 2).SequenceEqual(longer.AsSpan(start + 2));
    }
}