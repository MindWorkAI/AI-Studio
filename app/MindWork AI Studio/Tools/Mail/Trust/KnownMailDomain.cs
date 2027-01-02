namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// A domain the user knows, which somebody may imitate.
/// </summary>
/// <param name="Appearance">What a reader sees in the domain.</param>
/// <param name="IsOwn">Whether the user has an address there.</param>
/// <param name="WasWrittenTo">Whether the user wrote to somebody there.</param>
/// <param name="Mails">How many mails went there or came from there.</param>
public sealed record KnownMailDomain(DomainAppearance Appearance, bool IsOwn, bool WasWrittenTo, long Mails);