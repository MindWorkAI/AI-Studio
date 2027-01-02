namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// What a model thought about the warning signs of a mail.
/// </summary>
/// <remarks>
/// This is not yet the level of the mail: MailTrustLimits decides how far it counts.
/// </remarks>
/// <param name="Level">The level the model chose.</param>
/// <param name="Reasons">Why it did so, one sentence each, as plain text which passed the filter for prompt injections.</param>
/// <param name="ProviderName">The name of the provider which rated the mail, as the user knew it then.</param>
/// <param name="ModelName">The model which rated the mail.</param>
/// <param name="RatedAtUtc">When the model rated the mail.</param>
public sealed record MailTrustRating(MailTrustLevel Level, IReadOnlyList<string> Reasons, string ProviderName, string ModelName, DateTimeOffset RatedAtUtc);