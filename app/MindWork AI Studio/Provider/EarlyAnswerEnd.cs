using System.Text.Json.Serialization;

using AIStudio.Chat;

namespace AIStudio.Provider;

/// <summary>
/// States that a provider ended an answer before the model was done with it, and why.
/// </summary>
/// <remarks>
/// The answer shows it in a notice of its own instead of in its text, see EarlyAnswerEndNotice. In the text, the
/// notice would go back to the model with the next message, and it would end up in every result which AI Studio
/// reads or stores, such as JSON or the segments of a translated document.
/// </remarks>
public sealed record EarlyAnswerEnd
{
    /// <summary>
    /// How much of the explanation of a provider is kept. A provider explains itself in a sentence or two.
    /// </summary>
    private const int MAX_EXPLANATION_CHARACTERS = 500;

    /// <summary>
    /// How much of the name of a reason is kept, which some gateways make up themselves.
    /// </summary>
    private const int MAX_PROVIDER_REASON_CHARACTERS = 100;

    /// <summary>
    /// Why the answer ended.
    /// </summary>
    public EarlyAnswerEndReason Reason { get; set; }

    /// <summary>
    /// How the provider explains it to the user, in its own words and its own language; empty when it does not.
    /// </summary>
    /// <remarks>
    /// Written by somebody else, so it is shown as plain text, and it goes into no request.
    /// </remarks>
    public string Explanation { get; set; } = string.Empty;

    /// <summary>
    /// Whether the model asked for tools at the end of the answer, which did not run.
    /// </summary>
    public bool LeftOutToolCalls { get; set; }

    /// <summary>
    /// What the provider calls the reason, such as "max_tokens", for the log.
    /// </summary>
    [JsonIgnore]
    public string ProviderReason { get; set; } = string.Empty;

    /// <summary>
    /// Whether the text of the answer has to go away instead of staying as far as it got.
    /// </summary>
    /// <remarks>
    /// Anthropic asks for it, see "Answers Which End Early" in documentation/Tools.md. A text which ended for any
    /// other reason is fine as far as it goes.
    /// </remarks>
    [JsonIgnore]
    public bool TakesBackText => this.Reason is EarlyAnswerEndReason.REFUSAL;

    /// <summary>
    /// States why a provider ended an answer.
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <param name="providerReason">What the provider calls it.</param>
    /// <param name="explanation">How the provider explains it to the user, when it does.</param>
    public static EarlyAnswerEnd Of(EarlyAnswerEndReason reason, string providerReason, string? explanation = null) => new()
    {
        Reason = reason,
        ProviderReason = providerReason.Shorten(MAX_PROVIDER_REASON_CHARACTERS),
        Explanation = explanation?.Trim().Shorten(MAX_EXPLANATION_CHARACTERS) ?? string.Empty,
    };
}