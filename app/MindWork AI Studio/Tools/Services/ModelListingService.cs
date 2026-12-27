using System.Collections.Concurrent;

using AIStudio.Models.Live;
using AIStudio.Provider;

namespace AIStudio.Tools.Services;

/// <summary>
/// Loads model lists in the background, so that the context windows they state are known before anybody sends a message.
/// </summary>
/// <remarks>
/// Before every chat round, AI Studio loads the model list anyway, and that load states the windows. Until then,
/// nothing is known about a model whose provider was not asked in this run. The list of a provider therefore loads
/// ahead of time once somebody selects it, see ProviderSelection: in the chat, in the writer, or in an assistant,
/// whether picked or preselected. The chat and the assistants then know the window before the first message, e.g.,
/// to show how full it is or to work out how much material fits.
///
/// Only a provider whose list may state a window at all (LLMProviders.StatesContextWindows) is asked, only when
/// that list stated nothing yet about the configured model, and one provider instance at most once within
/// RETRY_AFTER: a provider which states no window for this model would otherwise be asked with every selection. A
/// provider which does not answer stays quiet towards the user, see BaseProvider.LoadsModelsQuietly; nobody asked
/// for this load.
///
/// Nothing is kept between two runs, see ListedModels. Loading the list once the provider is selected costs one
/// request and states what the machine serves now, while a kept window may be one its operator changed meanwhile.
/// The providers of a configuration plugin are not loaded at startup either: selecting one loads its list as well,
/// and loading all of them at every start would ask providers nobody uses, on every computer of an organization.
/// </remarks>
/// <param name="logger">The logger.</param>
/// <param name="lifetime">The lifetime of the app, whose end stops the loads which are still running.</param>
public sealed class ModelListingService(ILogger<ModelListingService> logger, IHostApplicationLifetime lifetime)
{
    /// <summary>
    /// How long the service waits before it asks the same provider instance again.
    /// </summary>
    private static readonly TimeSpan RETRY_AFTER = TimeSpan.FromMinutes(5);

    /// <summary>
    /// When the service last asked each provider instance, by its ID.
    /// </summary>
    private readonly ConcurrentDictionary<string, DateTimeOffset> lastAsked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Loads the model list of an LLM provider in the background, unless its window is known already.
    /// </summary>
    /// <param name="provider">The configured provider, e.g., the one somebody just selected.</param>
    public void LoadIfUnknown(AIStudio.Settings.Provider provider)
    {
        if (!this.ShouldAsk(provider))
            return;

        _ = this.LoadQuietlyAsync(provider);
    }

    /// <summary>
    /// Whether to ask a configured provider for its models now, and if so, notes that it was asked.
    /// </summary>
    /// <remarks>
    /// A window set in the expert settings, by the person or by a configuration plugin, wins over
    /// whatever the list states, see ProviderExtensions.GetModelProfile. Loading the list ahead of
    /// time would then change nothing anybody sees, so the provider is not asked. The list still
    /// loads before every chat round, as it always does.
    /// </remarks>
    /// <param name="provider">The configured provider.</param>
    /// <returns>Whether nobody set the window, and the other conditions hold, see the overload with the IDs.</returns>
    internal bool ShouldAsk(AIStudio.Settings.Provider provider)
    {
        if (provider.CapabilityOverrides?.ContextWindowTokens is not null)
            return false;

        return this.ShouldAsk(provider.UsedLLMProvider, provider.Id, provider.Model.Id);
    }

    /// <summary>
    /// Whether to ask a provider instance for its models now, and if so, notes that it was asked.
    /// </summary>
    /// <remarks>
    /// A provider whose list never states a window is never asked: the load would teach the app
    /// nothing, and the window of its models comes from the rules or the expert settings anyway.
    /// </remarks>
    /// <param name="providerType">The type of the provider, e.g., LiteLLM.</param>
    /// <param name="configuredProviderId">The ID of the configured provider instance.</param>
    /// <param name="modelId">The model the instance is configured with.</param>
    /// <returns>Whether the list may state a window, nothing is listed for the model yet, and the instance was not asked within RETRY_AFTER.</returns>
    internal bool ShouldAsk(LLMProviders providerType, string configuredProviderId, string modelId)
    {
        if (!providerType.StatesContextWindows || string.IsNullOrWhiteSpace(configuredProviderId) || string.IsNullOrWhiteSpace(modelId))
            return false;

        if (ListedModels.Shared.Of(configuredProviderId, modelId).IsKnown)
            return false;

        var now = DateTimeOffset.UtcNow;
        while (true)
        {
            if (this.lastAsked.TryGetValue(configuredProviderId, out var last))
            {
                if (now - last < RETRY_AFTER)
                    return false;

                if (this.lastAsked.TryUpdate(configuredProviderId, now, last))
                    return true;
            }
            else if (this.lastAsked.TryAdd(configuredProviderId, now))
                return true;
        }
    }

    /// <summary>
    /// Loads the chat models of a provider without anybody waiting for them.
    /// </summary>
    /// <remarks>
    /// The load reports the windows of the whole list by itself, see BaseProvider.LoadModelsResponse;
    /// the models it returns are of no interest here.
    /// </remarks>
    /// <param name="provider">The configured provider.</param>
    private async Task LoadQuietlyAsync(AIStudio.Settings.Provider provider)
    {
        try
        {
            var instance = provider.CreateProvider();
            if (!instance.HasModelLoadingCapability)
                return;

            if (instance is BaseProvider baseProvider)
                baseProvider.LoadsModelsQuietly = true;

            var result = await instance.GetTextModels(token: lifetime.ApplicationStopping);
            if (!result.Success)
                logger.LogInformation("Loading the models of '{ProviderInstanceName}' in the background failed ({FailureReason}). The context window is known once the models load before a chat round.", provider.InstanceName, result.FailureReason);
        }
        catch (OperationCanceledException)
        {
            // The app is shutting down.
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Loading the models of '{ProviderInstanceName}' in the background failed.", provider.InstanceName);
        }
    }
}