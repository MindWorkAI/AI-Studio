using System.Net;

namespace AIStudio.Provider;

/// <summary>
/// Why a request to a model failed.
/// </summary>
/// <remarks>
/// For whoever decides what happens next, such as whether trying again later may help. The user heard about the failure
/// already, so this brings no text to show.
/// </remarks>
/// <param name="Kind">What kept the request from getting a whole answer.</param>
/// <param name="StatusCode">The status the provider answered with, or null when it gave none.</param>
/// <param name="Reason">What AI Studio made of the error of the provider, NONE when it recognized nothing.</param>
public sealed record ModelRequestFailure(ModelRequestFailureKind Kind, HttpStatusCode? StatusCode = null, ProviderRequestFailureReason Reason = ProviderRequestFailureReason.NONE)
{
    /// <summary>
    /// A failure nobody said anything about.
    /// </summary>
    public static readonly ModelRequestFailure UNKNOWN = new(ModelRequestFailureKind.UNKNOWN);

    /// <summary>
    /// Reads the failure off the exception which ended the request.
    /// </summary>
    /// <param name="exception">The exception.</param>
    public static ModelRequestFailure Of(Exception exception) => exception is ProviderRequestException providerException
        ? new(ModelRequestFailureKind.PROVIDER_ERROR, providerException.StatusCode, providerException.FailureReason)
        : UNKNOWN;
}