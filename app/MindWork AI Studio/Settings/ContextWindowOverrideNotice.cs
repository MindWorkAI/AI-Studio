using System.Collections.Concurrent;

using AIStudio.Models.Live;

namespace AIStudio.Settings;

/// <summary>
/// Logs once when the expert settings of a provider set another context window than its model list states.
/// </summary>
/// <remarks>
/// The expert settings win, see ProviderExtensions.GetModelProfile: they are the explicit statement of a person,
/// or of their organization through a configuration plugin, about their own installation. A different number from
/// the provider is still worth knowing. A larger window than the provider states lets a conversation grow beyond
/// what the provider accepts, so its requests fail once it is full; often, nobody updated the setting after the
/// operator lowered the window. A smaller window is usually on purpose, e.g., to keep requests cheap or fast.
///
/// The profile is asked for with every render, so each disagreement is logged once per run: per provider
/// instance, model, and pair of numbers. A number which changes makes a new disagreement, which is logged again.
/// </remarks>
public static class ContextWindowOverrideNotice
{
    private static readonly ILogger LOGGER = Program.LOGGER_FACTORY.CreateLogger(nameof(ContextWindowOverrideNotice));

    /// <summary>
    /// The disagreements logged in this run.
    /// </summary>
    private static readonly ConcurrentDictionary<Disagreement, bool> LOGGED = new();

    /// <summary>
    /// Logs the disagreement between the expert settings and the model list of a provider, unless there is none or it was logged before.
    /// </summary>
    /// <param name="provider">The configured provider, with its expert settings.</param>
    /// <param name="listed">What its model list stated about the configured model.</param>
    /// <returns>The level the disagreement was logged with, or null when nothing was logged.</returns>
    public static LogLevel? LogOnceIfDifferent(Provider provider, ModelListing listed)
    {
        if (provider.CapabilityOverrides?.ContextWindowTokens is not { } overrideTokens || overrideTokens <= 0 || !listed.IsKnown)
            return null;

        var statedTokens = listed.Context.DefaultTokens;
        if (overrideTokens == statedTokens || !LOGGED.TryAdd(new(provider.Id, provider.Model.Id, statedTokens, overrideTokens), true))
            return null;

        var source = provider.IsEnterpriseConfiguration ? "a configuration plugin" : "the user";
        if (overrideTokens > statedTokens)
        {
            LOGGER.LogWarning("The expert settings of the provider '{ProviderInstanceName}', set by {Source}, give the model '{ModelId}' a context window of {OverrideTokens} tokens, but the provider states only {StatedTokens} tokens in its model list. AI Studio uses the larger window of the expert settings, so requests may fail once a conversation outgrows the window of the provider.", provider.InstanceName, source, provider.Model.Id, overrideTokens, statedTokens);
            return LogLevel.Warning;
        }

        LOGGER.LogInformation("The expert settings of the provider '{ProviderInstanceName}', set by {Source}, give the model '{ModelId}' a context window of {OverrideTokens} tokens, while the provider states {StatedTokens} tokens in its model list. AI Studio uses the smaller window of the expert settings.", provider.InstanceName, source, provider.Model.Id, overrideTokens, statedTokens);
        return LogLevel.Information;
    }

    /// <summary>
    /// One disagreement between the expert settings and the model list of a provider.
    /// </summary>
    /// <param name="ConfiguredProviderId">The provider instance.</param>
    /// <param name="ModelId">The model it is configured with.</param>
    /// <param name="StatedTokens">The window its model list states.</param>
    /// <param name="OverrideTokens">The window its expert settings set.</param>
    private readonly record struct Disagreement(string ConfiguredProviderId, string ModelId, int StatedTokens, int OverrideTokens);
}