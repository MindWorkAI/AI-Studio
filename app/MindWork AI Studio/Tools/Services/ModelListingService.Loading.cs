using System.Collections.Concurrent;

using AIStudio.Models.Live;
using AIStudio.Provider;

namespace AIStudio.Tools.Services;

/// <summary>
/// Loads model lists in the background, so that the context windows they state are known before anybody sends a message.
/// </summary>
/// <remarks>
/// Before every chat round, AI Studio loads the model list anyway, and that load states the windows. Until then,
/// nothing is known about a model nobody used since the windows were kept, see the other part of this class. The
/// list of a provider therefore loads ahead of time once somebody selects it, see ProviderSelection: in the chat,
/// in the writer, or in an assistant, whether picked or preselected.
///
/// Only a provider whose list may state a window at all (LLMProviders.StatesContextWindows) is asked, only when
/// that list stated nothing yet about the configured model, and one provider instance at most once within
/// RETRY_AFTER: a provider which states no window for this model would otherwise be asked with every selection. A
/// provider which does not answer stays quiet towards the user, see BaseProvider.LoadsModelsQuietly; nobody asked
/// for this load.
///
/// The providers of a configuration plugin are not loaded at startup on purpose. Selecting one loads its list as
/// well, and loading all of them at every start would ask providers nobody uses, on every computer of an
/// organization.
/// </remarks>
public sealed partial class ModelListingService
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
    /// Ends the loads which are still running once the app stops.
    /// </summary>
    private readonly CancellationTokenSource stopping = new();

    /// <summary>
    /// Loads the model list of an LLM provider in the background, unless its window is known already.
    /// </summary>
    /// <param name="provider">The configured provider, e.g., the one somebody just selected.</param>
    public void LoadIfUnknown(AIStudio.Settings.Provider provider)
    {
        if (!this.ShouldAsk(provider.UsedLLMProvider, provider.Id, provider.Model.Id))
            return;

        _ = this.LoadQuietlyAsync(provider.InstanceName, provider.CreateProvider, (instance, token) => instance.GetTextModels(token: token));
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

    private async Task LoadQuietlyAsync(string instanceName, Func<IProvider> createProvider, Func<IProvider, CancellationToken, Task<ModelLoadResult>> loadModels)
    {
        try
        {
            var instance = createProvider();
            if (!instance.HasModelLoadingCapability)
                return;

            if (instance is BaseProvider baseProvider)
                baseProvider.LoadsModelsQuietly = true;

            var result = await loadModels(instance, this.stopping.Token);
            if (!result.Success)
                this.logger.LogInformation("Loading the models of '{ProviderInstanceName}' in the background failed ({FailureReason}). The context window is known once the models load before a chat round.", instanceName, result.FailureReason);
        }
        catch (OperationCanceledException)
        {
            // The app is shutting down.
        }
        catch (Exception exception)
        {
            this.logger.LogWarning(exception, "Loading the models of '{ProviderInstanceName}' in the background failed.", instanceName);
        }
    }
}