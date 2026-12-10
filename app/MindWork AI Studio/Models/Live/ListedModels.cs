using System.Collections.Concurrent;
using System.Collections.Frozen;

namespace AIStudio.Models.Live;

/// <summary>
/// What the configured providers last said about the models they serve.
/// </summary>
/// <remarks>
/// One snapshot per configured provider instance, and reporting replaces the snapshot rather than
/// adding to it. That is the same reason the registry replaces what the plugins declare: a model an
/// installation no longer serves has to stop answering, and a window somebody halved by restarting
/// their engine must not go on being reported alongside its correction.
///
/// These are statements about a machine as it was running when it was last asked. The app asks
/// again before every chat round, and in the background where nothing is known yet, see
/// ModelListingService. That service also keeps the windows in the data folder, so that they are
/// known right after the app starts instead of only after the first chat round; a fresh report
/// replaces a kept one. An instance somebody deleted keeps its snapshot until the app is closed, and
/// the next start leaves it out.
/// </remarks>
public sealed class ListedModels
{
    /// <summary>
    /// The one the app reports into and asks.
    /// </summary>
    public static ListedModels Shared { get; } = new();

    /// <summary>
    /// Per configured provider instance, what its model list said about each model.
    /// </summary>
    /// <remarks>
    /// Both keys ignore case. The IDs come back from the same list they were stored under, so
    /// ordinal would do -- but a model an organization wrote into a configuration plugin by hand
    /// was typed by a person, and the availability check already treats such a name as the same
    /// model regardless of case. Being stricter here would leave exactly those people without the
    /// numbers.
    /// </remarks>
    private readonly ConcurrentDictionary<string, FrozenDictionary<string, ModelListing>> byProvider = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Raised whenever a report changed what an instance is known to have said.
    /// </summary>
    /// <remarks>
    /// A report which says the same as the one before raises nothing. The model list loads before
    /// every chat round, and keeping the windows would otherwise write a file with every message.
    /// </remarks>
    public event Action? Changed;

    /// <summary>
    /// Takes over what one provider instance said about its models, replacing what it said before.
    /// </summary>
    /// <remarks>
    /// Only ever call this with a whole list in hand. Reporting a filtered part of one would tell
    /// this instance that everything left out has stopped existing.
    /// </remarks>
    /// <param name="configuredProviderId">The instance that was asked. Nothing happens without one.</param>
    /// <param name="listings">What its list stated, with the models it stated nothing about left in or out as convenient.</param>
    public void Report(string configuredProviderId, IEnumerable<ModelListing> listings)
    {
        //
        // A provider instance nobody has configured yet is not a machine we could ask again later,
        // so there is nothing to remember it by. The provider dialog is not such a case: it works
        // on a fully built instance from the moment it opens, ID included.
        //
        if (string.IsNullOrWhiteSpace(configuredProviderId))
            return;

        var stated = new Dictionary<string, ModelListing>(StringComparer.OrdinalIgnoreCase);
        foreach (var listing in listings)
        {
            if (string.IsNullOrWhiteSpace(listing.ModelId) || !listing.IsKnown)
                continue;

            stated[listing.ModelId] = listing;
        }

        var replaced = this.byProvider.TryGetValue(configuredProviderId, out var before) ? before : null;
        this.byProvider[configuredProviderId] = stated.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

        if (!IsSame(replaced, stated))
            this.Changed?.Invoke();
    }

    /// <summary>
    /// Takes over the windows kept from an earlier run, for the instances nothing was reported about yet.
    /// </summary>
    /// <remarks>
    /// An instance which has reported in this run already keeps what it reported: that is the newer
    /// statement. Restoring raises no Changed, since the windows came from where they would be kept.
    /// </remarks>
    /// <param name="stored">The windows kept from an earlier run.</param>
    /// <param name="isConfigured">Whether an ID still names a configured instance; others are left out.</param>
    public void Restore(StoredModelListings stored, Func<string, bool> isConfigured)
    {
        foreach (var (configuredProviderId, windows) in stored.Windows)
        {
            // A file somebody changed by hand may hold null where the types allow none:
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            if (string.IsNullOrWhiteSpace(configuredProviderId) || windows is null || !isConfigured(configuredProviderId))
                continue;

            var listings = new Dictionary<string, ModelListing>(StringComparer.OrdinalIgnoreCase);
            foreach (var (modelId, tokens) in windows)
            {
                var listing = ModelListing.For(modelId, tokens);
                if (listing.IsKnown)
                    listings[modelId] = listing;
            }

            this.byProvider.TryAdd(configuredProviderId, listings.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// The windows known right now, in the form in which they are kept between two runs.
    /// </summary>
    /// <param name="isConfigured">Whether an ID still names a configured instance; others are left out.</param>
    /// <returns>The windows, per instance and then per model.</returns>
    public StoredModelListings Snapshot(Func<string, bool> isConfigured)
    {
        var stored = new StoredModelListings();
        foreach (var (configuredProviderId, listings) in this.byProvider)
        {
            if (listings.Count is 0 || !isConfigured(configuredProviderId))
                continue;

            stored.Windows[configuredProviderId] = listings.Values.ToDictionary(listing => listing.ModelId, listing => listing.Context.DefaultTokens);
        }

        return stored;
    }

    /// <summary>
    /// Whether a new report states exactly what the one before did.
    /// </summary>
    private static bool IsSame(FrozenDictionary<string, ModelListing>? before, Dictionary<string, ModelListing> now)
    {
        if (before is null)
            return now.Count is 0;

        if (before.Count != now.Count)
            return false;

        foreach (var (modelId, listing) in now)
            if (!before.TryGetValue(modelId, out var earlier) || earlier.Context.DefaultTokens != listing.Context.DefaultTokens)
                return false;

        return true;
    }

    /// <summary>
    /// What one provider instance said about one of its models.
    /// </summary>
    /// <param name="configuredProviderId">The instance serving the model.</param>
    /// <param name="modelId">The model, named the way that instance names it.</param>
    /// <returns>What it stated, which is nothing when it was never asked or said nothing.</returns>
    public ModelListing Of(string configuredProviderId, string modelId)
    {
        if (string.IsNullOrWhiteSpace(configuredProviderId) || string.IsNullOrWhiteSpace(modelId))
            return ModelListing.NOTHING;

        if (!this.byProvider.TryGetValue(configuredProviderId, out var stated))
            return ModelListing.NOTHING;

        return stated.TryGetValue(modelId, out var listing) ? listing : ModelListing.NOTHING;
    }
}