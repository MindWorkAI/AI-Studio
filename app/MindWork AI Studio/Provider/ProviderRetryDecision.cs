namespace AIStudio.Provider;

/// <summary>
/// What happens after a provider could not answer a request, see ProviderRetryPolicy.
/// </summary>
/// <param name="Wait">How long to wait before the request goes out again; null when AI Studio gives up.</param>
/// <param name="AvailableIn">When the provider accepts requests again, in case it named a time too far ahead to wait for; null otherwise.</param>
internal readonly record struct ProviderRetryDecision(TimeSpan? Wait, TimeSpan? AvailableIn = null)
{
    /// <summary>
    /// The request fails right away, and nobody knows when another one would succeed.
    /// </summary>
    public static readonly ProviderRetryDecision GIVE_UP = new(null);
}