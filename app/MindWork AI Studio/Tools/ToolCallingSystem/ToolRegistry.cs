using System.Collections.Frozen;
using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem.Harness;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;

namespace AIStudio.Tools.ToolCallingSystem;


/// <summary>
/// Holds the tools AI Studio knows and decides which of them a request may use.
/// </summary>
/// <remarks>
/// Tools arrive through tool sources — the app's own tools from code, later the ones plugin
/// authors write. Every tool passes the same validation regardless of where it came from, which
/// matters most for the ones AI Studio does not control. What the sources supplied is kept as one
/// snapshot, which Rebuild replaces as a whole whenever a source changes.<br/><br/>
/// Every tool belongs to exactly one collection, see ToolCollectionDefinition: a declared one, or
/// one of its own under its own ID. Whether a tool is switched off and which confidence it needs
/// are questions about its collection, so they are answered here, where the collections are known.
/// </remarks>
public sealed class ToolRegistry
{
    private static readonly IReadOnlyDictionary<string, string> NO_USER_CHOICES = FrozenDictionary<string, string>.Empty;

    private readonly ILogger<ToolRegistry> logger;
    private readonly SettingsManager settingsManager;
    private readonly ToolSettingsService toolSettingsService;
    private readonly IReadOnlyList<IToolSource> sources;
    private readonly Lock rebuildLock = new();

    /// <summary>
    /// What the sources supplied at the last rebuild.
    /// </summary>
    /// <remarks>
    /// Every public method reads it exactly once and passes it on, see ToolRegistrySnapshot. It is
    /// volatile, so whoever reads it after a rebuild finds the new snapshot complete.
    /// </remarks>
    private volatile ToolRegistrySnapshot currentSnapshot = ToolRegistrySnapshot.EMPTY;

    /// <summary>
    /// What the checks of a single tool found.
    /// </summary>
    /// <param name="BlockReason">What keeps the tool from being offered, or none.</param>
    /// <param name="Implementation">The tool's implementation, once it was found.</param>
    /// <param name="MinimumConfidence">The confidence the tool requires and where that requirement came from, once it was read.</param>
    private readonly record struct ToolCheck(ToolOfferBlockReason BlockReason, IToolImplementation? Implementation, SettingsManager.ToolMinimumProviderConfidenceResolution? MinimumConfidence);

    /// <summary>
    /// The tools and collections registered so far while a snapshot is being built.
    /// </summary>
    private sealed class PendingSnapshot
    {
        public Dictionary<string, ToolDefinition> DefinitionsById { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, IToolImplementation> ImplementationsByKey { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, RegisteredCollection> CollectionsById { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> CollectionIdsByToolId { get; } = new(StringComparer.Ordinal);

        public ToolRegistrySnapshot ToSnapshot() => new(this.DefinitionsById.ToFrozenDictionary(StringComparer.Ordinal), this.ImplementationsByKey.ToFrozenDictionary(StringComparer.Ordinal), this.CollectionsById.ToFrozenDictionary(StringComparer.Ordinal), this.CollectionIdsByToolId.ToFrozenDictionary(StringComparer.Ordinal));
    }

    /// <summary>
    /// What one source supplied while a snapshot is being built, and which of it was registered.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="contribution">What the source supplied.</param>
    private sealed class SourceRegistration(IToolSource source, ToolSourceContribution contribution)
    {
        public IToolSource Source => source;

        public ToolSourceContribution Contribution => contribution;

        /// <summary>
        /// The implementation keys registered for this source, which its definitions may name.
        /// </summary>
        public HashSet<string> ImplementationKeys { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// The IDs of the tools registered for this source, which its collections may gather.
        /// </summary>
        public HashSet<string> ToolIds { get; } = new(StringComparer.Ordinal);
    }

    public ToolRegistry(IEnumerable<IToolSource> sources, SettingsManager settingsManager, ToolSettingsService toolSettingsService, ILogger<ToolRegistry> logger)
    {
        this.logger = logger;
        this.settingsManager = settingsManager;
        this.toolSettingsService = toolSettingsService;

        //
        // The tools of the app win every conflict, whatever order the sources were registered in:
        //
        this.sources = sources.OrderBy(source => source is CodeToolSource ? 0 : 1).ToList();
        this.Rebuild();
    }

    /// <summary>
    /// Asks all sources again and replaces what the registry knows, e.g., after plugins were loaded or removed.
    /// </summary>
    /// <remarks>
    /// Whoever asks the registry meanwhile gets the previous state, whole, until the new one is
    /// complete. Two rebuilds at the same time run one after the other, so the last one holds
    /// what the sources know last.<br/><br/>
    /// A rebuild cleans nothing up. A stored selection, the defaults of a component, or a list of
    /// switched-off tools keeps the ID of a tool which is gone, so the tool works as before as soon
    /// as it comes back.
    /// </remarks>
    public void Rebuild()
    {
        lock (this.rebuildLock)
            this.currentSnapshot = this.BuildSnapshot();
    }

    /// <summary>
    /// Asks every source for its tools and registers those which pass the checks.
    /// </summary>
    /// <remarks>
    /// The sources are asked in order, the code first, and whatever comes first wins a conflict:
    /// an implementation key, the ID of a tool or a collection, a function name, or a settings
    /// owner taken already.
    /// A conflict is logged, never thrown, so one faulty source cannot take the tools of the others
    /// down with it; a source which throws is left out as a whole.<br/><br/>
    /// The implementations of all sources come first, then the definitions, then the collections,
    /// since a definition needs its implementation and a collection can only gather tools which
    /// are registered. Both stay within their source, see ToolSourceContribution.
    /// </remarks>
    private ToolRegistrySnapshot BuildSnapshot()
    {
        var pending = new PendingSnapshot();
        var registrations = new List<SourceRegistration>(this.sources.Count);
        foreach (var source in this.sources)
        {
            try
            {
                registrations.Add(new(source, source.GetContribution()));
            }
            catch (Exception exception)
            {
                this.logger.LogError(exception, "Skipping all tools of source '{SourceName}' because it could not say which tools it has.", source.SourceName);
            }
        }

        foreach (var registration in registrations)
        {
            foreach (var implementation in registration.Contribution.Implementations)
            {
                if (string.IsNullOrWhiteSpace(implementation.ImplementationKey))
                {
                    this.logger.LogWarning("Skipping a tool implementation with an empty implementation key from source '{SourceName}'.", registration.Source.SourceName);
                    continue;
                }

                if (pending.ImplementationsByKey.TryAdd(implementation.ImplementationKey, implementation))
                    registration.ImplementationKeys.Add(implementation.ImplementationKey);
                else
                    this.logger.LogWarning("Skipping duplicate tool implementation key '{ImplementationKey}' from source '{SourceName}'.", implementation.ImplementationKey, registration.Source.SourceName);
            }
        }

        //
        // Function names are checked across all sources together: two tools offering the same
        // name would be indistinguishable to a model, no matter who defined them. So are settings
        // owners, each of which belongs to the source which named it first: a tool which named the
        // owner of a tool from another source would read that tool's settings, its API key included.
        //
        var functionNames = new HashSet<string>(StringComparer.Ordinal);
        var settingsOwners = new Dictionary<string, SourceRegistration>(StringComparer.Ordinal);
        foreach (var registration in registrations)
        {
            var sourceName = registration.Source.SourceName;
            foreach (var definition in registration.Contribution.Definitions)
            {
                if (!TryValidateDefinition(definition, out var validationIssue))
                {
                    this.logger.LogWarning("Skipping tool definition '{ToolId}' from source '{SourceName}': {ValidationIssue}", definition.Id, sourceName, validationIssue);
                    continue;
                }

                if (!pending.ImplementationsByKey.ContainsKey(definition.ImplementationKey))
                {
                    this.logger.LogWarning("Skipping tool definition '{ToolId}' because implementation key '{ImplementationKey}' is not registered.", definition.Id, definition.ImplementationKey);
                    continue;
                }

                if (!registration.ImplementationKeys.Contains(definition.ImplementationKey))
                {
                    this.logger.LogWarning("Skipping tool definition '{ToolId}' from source '{SourceName}' because implementation key '{ImplementationKey}' belongs to another source.", definition.Id, sourceName, definition.ImplementationKey);
                    continue;
                }

                //
                // Which collection a tool belongs to is the registry's to say, see RegisterCollection,
                // so whatever a source wrote there is dropped:
                //
                var registeredDefinition = definition.CollectionPrompt is null ? definition : definition with { CollectionPrompt = null };
                if (!pending.DefinitionsById.TryAdd(definition.Id, registeredDefinition))
                {
                    this.logger.LogWarning("Skipping duplicate tool definition ID '{ToolId}' from source '{SourceName}'.", definition.Id, sourceName);
                    continue;
                }

                var settingsOwnerId = ToolSettingsService.GetSettingsOwnerId(definition);
                if (settingsOwners.TryGetValue(settingsOwnerId, out var ownerRegistration) && !ReferenceEquals(ownerRegistration, registration))
                {
                    this.logger.LogWarning("Skipping tool definition '{ToolId}' from source '{SourceName}' because settings owner '{SettingsOwnerId}' belongs to another source.", definition.Id, sourceName, settingsOwnerId);
                    pending.DefinitionsById.Remove(definition.Id);
                    continue;
                }

                if (!functionNames.Add(definition.Function.Name))
                {
                    this.logger.LogWarning("Skipping tool definition '{ToolId}' because function name '{FunctionName}' is already registered.", definition.Id, definition.Function.Name);
                    pending.DefinitionsById.Remove(definition.Id);
                    continue;
                }

                registration.ToolIds.Add(definition.Id);
                settingsOwners.TryAdd(settingsOwnerId, registration);
            }
        }

        // After the tools, since a collection can only gather tools which are registered:
        foreach (var registration in registrations)
        {
            foreach (var collection in registration.Contribution.Collections)
                this.RegisterCollection(pending, registration, collection);
        }

        var built = pending.ToSnapshot();
        this.logger.LogInformation("Built the tool registry from {SourceCount} source(s): {ToolCount} tool(s), {CollectionCount} declared collection(s).", registrations.Count, built.DefinitionsById.Count, built.CollectionsById.Count);
        return built;
    }

    /// <summary>
    /// Registers a declared tool collection, with those of its tools which are registered.
    /// </summary>
    /// <remarks>
    /// A tool belongs to one collection at most, or switching one collection off would take a tool
    /// of another one along. A collection may not take the ID of a tool either, since a tool which
    /// belongs to no collection forms one under its own ID. A tool which nobody selects stays out,
    /// such as one which offers itself from the context of a chat, see ToolActivation.<br/><br/>
    /// A tool the collection names but which is not registered is left out with a warning, so the
    /// others still work as one. So is a tool of another source, see ToolSourceContribution. A
    /// collection left without any tool is skipped.<br/><br/>
    /// A collection with instructions for the system prompt hands them to each of its tools, see
    /// ToolCollectionPrompt.
    /// </remarks>
    /// <param name="pending">The tools and collections registered so far.</param>
    /// <param name="registration">The source of the collection, with the tools registered for it.</param>
    /// <param name="collection">The collection to register.</param>
    private void RegisterCollection(PendingSnapshot pending, SourceRegistration registration, IToolCollection collection)
    {
        var definition = collection.GetDefinition();
        if (string.IsNullOrWhiteSpace(definition.Id))
        {
            this.logger.LogWarning("Skipping a tool collection with an empty ID from source '{SourceName}'.", registration.Source.SourceName);
            return;
        }

        if (pending.DefinitionsById.ContainsKey(definition.Id))
        {
            this.logger.LogWarning("Skipping tool collection '{CollectionId}' because a tool has the same ID.", definition.Id);
            return;
        }

        if (pending.CollectionsById.ContainsKey(definition.Id))
        {
            this.logger.LogWarning("Skipping duplicate tool collection ID '{CollectionId}' from source '{SourceName}'.", definition.Id, registration.Source.SourceName);
            return;
        }

        var toolIds = new List<string>(definition.ToolIds.Count);
        foreach (var toolId in definition.ToolIds.Distinct(StringComparer.Ordinal))
        {
            if (pending.DefinitionsById.GetValueOrDefault(toolId) is not { } toolDefinition)
                this.logger.LogWarning("Leaving tool '{ToolId}' out of tool collection '{CollectionId}' because the tool is not registered.", toolId, definition.Id);
            else if (!registration.ToolIds.Contains(toolId))
                this.logger.LogWarning("Leaving tool '{ToolId}' out of tool collection '{CollectionId}' because the tool comes from another source.", toolId, definition.Id);
            else if (toolDefinition.Activation is not ToolActivation.SELECTION)
                this.logger.LogWarning("Leaving tool '{ToolId}' out of tool collection '{CollectionId}' because nobody selects the tool.", toolId, definition.Id);
            else if (pending.CollectionIdsByToolId.TryGetValue(toolId, out var otherCollectionId))
                this.logger.LogWarning("Leaving tool '{ToolId}' out of tool collection '{CollectionId}' because it belongs to tool collection '{OtherCollectionId}' already.", toolId, definition.Id, otherCollectionId);
            else
                toolIds.Add(toolId);
        }

        if (toolIds.Count == 0)
        {
            this.logger.LogWarning("Skipping tool collection '{CollectionId}' because none of its tools is registered.", definition.Id);
            return;
        }

        pending.CollectionsById[definition.Id] = new(definition with { ToolIds = toolIds }, collection);

        //
        // The instructions of the collection travel with each of its tools: the system prompt is
        // written from the definitions a request offers, and the token count from the registered ones.
        //
        var collectionPrompt = string.IsNullOrWhiteSpace(definition.SystemPromptInstructions) ? null : new ToolCollectionPrompt(definition.Id, definition.SystemPromptInstructions, toolIds);
        foreach (var toolId in toolIds)
        {
            pending.CollectionIdsByToolId[toolId] = definition.Id;
            if (collectionPrompt is not null)
                pending.DefinitionsById[toolId] = pending.DefinitionsById[toolId] with { CollectionPrompt = collectionPrompt };
        }
    }

    /// <summary>
    /// Whether a tool definition is complete enough to register.
    /// </summary>
    /// <remarks>
    /// What a definition cannot be is null in its parts: definitions are C# objects whose members
    /// are non-nullable and initialized, so only their content is checked here. Should definitions
    /// one day arrive from outside as data — a tool plugin, say — that assumption ends at the point
    /// where the data becomes a definition, and it is there that null has to be caught.
    /// </remarks>
    private static bool TryValidateDefinition(ToolDefinition definition, out string issue)
    {
        issue = string.Empty;
        if (definition.SchemaVersion != 1)
        {
            issue = $"unsupported schema version '{definition.SchemaVersion}'";
            return false;
        }

        if (string.IsNullOrWhiteSpace(definition.Id))
        {
            issue = "the definition ID is empty";
            return false;
        }

        if (string.IsNullOrWhiteSpace(definition.ImplementationKey))
        {
            issue = "the implementation key is empty";
            return false;
        }

        if (!ToolExecutor.IsValidFunctionName(definition.Function.Name))
        {
            issue = "the function name must contain 1-64 ASCII letters, digits, underscores, or hyphens";
            return false;
        }

        // Without an owner of its own, the ID of the tool is the owner, see ToolSettingsService.IsValidSettingsOwnerId:
        if (!ToolSettingsService.IsValidSettingsOwnerId(ToolSettingsService.GetSettingsOwnerId(definition)))
        {
            issue = "the settings owner, or the tool ID when there is none, must contain 1-64 ASCII letters, digits, underscores, or hyphens";
            return false;
        }

        if (definition.Function.Parameters.ValueKind is not JsonValueKind.Object)
        {
            issue = "the function parameters schema must be a JSON object";
            return false;
        }

        if (definition.VisibleIn.AllowedComponents.Any(component => !Enum.IsDefined(component)) ||
            definition.VisibleIn.DeniedComponents.Any(component => !Enum.IsDefined(component)))
        {
            issue = "the visibility definition must contain valid component lists";
            return false;
        }

        if (!string.Equals(definition.SettingsSchema.Type, "object", StringComparison.OrdinalIgnoreCase))
        {
            issue = "the settings schema must have type 'object'";
            return false;
        }

        if (definition.SettingsSchema.Properties.Any(x =>
                string.IsNullOrWhiteSpace(x.Key) ||
                !string.Equals(x.Value.Type, "string", StringComparison.OrdinalIgnoreCase)))
        {
            issue = "settings properties must be named string fields";
            return false;
        }

        //
        // An empty group is how a field says it belongs to no group. Whitespace looks the
        // same in the settings file but is a different string, so it would open a second,
        // nameless group next to the ungrouped fields:
        //
        var fieldsWithBlankGroup = definition.SettingsSchema.Properties
            .Where(x => x.Value.Group.Length > 0 && string.IsNullOrWhiteSpace(x.Value.Group))
            .Select(x => x.Key)
            .ToList();
        if (fieldsWithBlankGroup.Count > 0)
        {
            issue = $"these settings declare a blank group name: {string.Join(", ", fieldsWithBlankGroup)}";
            return false;
        }

        var fieldsWithBothOptionKinds = definition.SettingsSchema.Properties
            .Where(x => !string.IsNullOrWhiteSpace(x.Value.OptionSource) && x.Value.EnumValues.Count > 0)
            .Select(x => x.Key)
            .ToList();
        if (fieldsWithBothOptionKinds.Count > 0)
        {
            issue = $"these settings declare both an option source and an enum list: {string.Join(", ", fieldsWithBothOptionKinds)}";
            return false;
        }

        var fieldsWithUnknownOptionSource = definition.SettingsSchema.Properties
            .Where(x => !string.IsNullOrWhiteSpace(x.Value.OptionSource) && !ToolSettingsOptionSources.IsKnown(x.Value.OptionSource))
            .Select(x => $"{x.Key} ('{x.Value.OptionSource}')")
            .ToList();
        if (fieldsWithUnknownOptionSource.Count > 0)
        {
            issue = $"these settings reference an unknown option source: {string.Join(", ", fieldsWithUnknownOptionSource)}";
            return false;
        }

        if (definition.SettingsSchema.Required.Any(string.IsNullOrWhiteSpace))
        {
            issue = "required setting names cannot be empty";
            return false;
        }

        var missingRequiredProperties = definition.SettingsSchema.Required
            .Where(x => !definition.SettingsSchema.Properties.ContainsKey(x))
            .ToList();
        if (missingRequiredProperties.Count > 0)
        {
            issue = $"required settings are missing definitions: {string.Join(", ", missingRequiredProperties)}";
            return false;
        }

        return true;
    }

    public IReadOnlyList<ToolDefinition> GetDefinitionsForComponent(Components component) => GetDefinitionsForComponent(this.currentSnapshot, component);

    // A tool which only a harness offers belongs to no component: the harness asks for it by its ID, see ToolActivation.HARNESS.
    private static List<ToolDefinition> GetDefinitionsForComponent(ToolRegistrySnapshot snapshot, Components component) => SortByDisplayName(snapshot, snapshot.DefinitionsById.Values
        .Where(x => x.Activation is not ToolActivation.HARNESS && x.VisibleIn.IsVisibleIn(component) && !snapshot.IsUnavailable(x)));

    /// <summary>
    /// Every tool people can know about, whether somebody selects it or it offers itself.
    /// </summary>
    /// <remarks>
    /// The tool list of the app settings starts from here. A tool which only a harness offers is left
    /// out: there is nothing to configure or to switch off about it, see ToolActivation.HARNESS.
    /// </remarks>
    public IReadOnlyList<ToolDefinition> GetAllDefinitions()
    {
        var snapshot = this.currentSnapshot;
        return SortByDisplayName(snapshot, snapshot.DefinitionsById.Values.Where(x => x.Activation is not ToolActivation.HARNESS && !snapshot.IsUnavailable(x)));
    }

    /// <summary>
    /// Orders definitions by the name people see, and by ID where two names are the same.
    /// </summary>
    /// <remarks>
    /// A snapshot keeps its tools in no particular order, so without the ID two tools of the same
    /// name could swap places from one build to the next.
    /// </remarks>
    private static List<ToolDefinition> SortByDisplayName(ToolRegistrySnapshot snapshot, IEnumerable<ToolDefinition> definitions) => definitions
        .OrderBy(x => snapshot.GetImplementation(x)?.GetDisplayName(), StringComparer.OrdinalIgnoreCase)
        .ThenBy(x => x.Id, StringComparer.Ordinal)
        .ToList();

    public ToolDefinition? GetDefinition(string toolId) => this.currentSnapshot.GetDefinition(toolId);

    public IToolImplementation? GetImplementation(string implementationKey) => this.currentSnapshot.ImplementationsByKey.GetValueOrDefault(implementationKey);

    /// <summary>
    /// The ID of the collection a tool belongs to.
    /// </summary>
    /// <remarks>
    /// A tool which belongs to no declared collection forms one of its own, so this is its own ID
    /// then. The ID of a collection stays as it is, and so does an ID the registry does not know,
    /// such as one of a tool from another installation.
    /// </remarks>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    /// <returns>The ID of the collection.</returns>
    public string GetCollectionId(string toolOrCollectionId) => this.currentSnapshot.GetCollectionId(toolOrCollectionId);

    /// <summary>
    /// The name under which people select the collection of a tool.
    /// </summary>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    /// <returns>The name in the language of AI Studio; the ID when the registry does not know it.</returns>
    public string GetCollectionDisplayName(string toolOrCollectionId)
    {
        var snapshot = this.currentSnapshot;
        var collectionId = snapshot.GetCollectionId(toolOrCollectionId);
        if (snapshot.CollectionsById.TryGetValue(collectionId, out var collection))
            return collection.Collection.GetDisplayName();

        return snapshot.GetDefinition(collectionId) is { } definition && snapshot.GetImplementation(definition) is { } implementation
            ? implementation.GetDisplayName()
            : collectionId;
    }

    /// <summary>
    /// Whether a tool may be used at all: tools are switched on, and neither the organization nor the user switched its collection off.
    /// </summary>
    /// <remarks>
    /// The one gate for both lists of switched-off collections. Every list, the preparation of a
    /// request, and the token count ask here, so a collection the user switched off is left out
    /// everywhere without a check of its own.<br/><br/>
    /// A collection is switched off by its ID or by the ID of any of its tools. A single tool of a
    /// collection cannot be switched off: the others would stop making sense, and an administrator
    /// who names one tool would rather lose the collection than keep the tool. An organization also
    /// switches a collection off with another one, see ToolSelectionRules.COLLECTIONS_PROTECTED_ALONG.
    /// </remarks>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    /// <returns>True when the tool may be used.</returns>
    public bool IsToolActive(string toolOrCollectionId) => this.GetSwitchOffReason(this.currentSnapshot, toolOrCollectionId) is ToolOfferBlockReason.NONE;

    /// <summary>
    /// Whether the user switched the collection of a tool off in the tool settings.
    /// </summary>
    /// <remarks>
    /// Answers for the user alone, whatever the organization decided: what the user switched off
    /// stays off once the organization lets go of the collection again.
    /// </remarks>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    public bool IsSwitchedOffByUser(string toolOrCollectionId) => this.IsSwitchedOffByUser(this.currentSnapshot, toolOrCollectionId);

    private bool IsSwitchedOffByUser(ToolRegistrySnapshot snapshot, string toolOrCollectionId)
    {
        var userDisabledIds = this.settingsManager.ConfigurationData.Tools.UserDisabledToolIds;
        return snapshot.GetSettingsIds(snapshot.GetCollectionId(toolOrCollectionId)).Any(userDisabledIds.Contains);
    }

    /// <summary>
    /// Switches the collection of a tool off or on again, as the user chose it in the tool settings.
    /// </summary>
    /// <remarks>
    /// Whatever tool of a collection the user chose this for, it is stored for the collection.
    /// Switching it on removes the entries of its tools as well, since any of them would keep the
    /// collection switched off.
    /// </remarks>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    /// <param name="isSwitchedOff">True to switch the collection off, false to switch it on again.</param>
    public void SetSwitchedOffByUser(string toolOrCollectionId, bool isSwitchedOff)
    {
        var snapshot = this.currentSnapshot;
        var userDisabledIds = this.settingsManager.ConfigurationData.Tools.UserDisabledToolIds;
        var collectionId = snapshot.GetCollectionId(toolOrCollectionId);
        userDisabledIds.ExceptWith(snapshot.GetSettingsIds(collectionId));
        if (isSwitchedOff)
            userDisabledIds.Add(collectionId);
    }

    /// <summary>
    /// Who switched the collection of a tool off, if anybody.
    /// </summary>
    /// <remarks>
    /// The organization comes before the user: the user cannot switch on what their organization
    /// switched off, so that is the reason which counts while both apply.
    /// </remarks>
    /// <param name="snapshot">The state of the registry which finds the collection of the tool.</param>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    /// <returns>TOOLS_SWITCHED_OFF, TOOL_SWITCHED_OFF, TOOL_SWITCHED_OFF_BY_USER, or NONE.</returns>
    private ToolOfferBlockReason GetSwitchOffReason(ToolRegistrySnapshot snapshot, string toolOrCollectionId)
    {
        if (!this.settingsManager.AreToolsEnabled())
            return ToolOfferBlockReason.TOOLS_SWITCHED_OFF;

        if (this.IsSwitchedOffByOrganization(snapshot, snapshot.GetCollectionId(toolOrCollectionId)))
            return ToolOfferBlockReason.TOOL_SWITCHED_OFF;

        return this.IsSwitchedOffByUser(snapshot, toolOrCollectionId) ? ToolOfferBlockReason.TOOL_SWITCHED_OFF_BY_USER : ToolOfferBlockReason.NONE;
    }

    /// <summary>
    /// Whether the organization switched a collection off, by naming it or the one it goes along with.
    /// </summary>
    /// <remarks>
    /// Only the organization switches a collection off along with another one. The user switches off what they never
    /// need, each collection with its own switch in the tool settings.
    /// </remarks>
    /// <param name="snapshot">The state of the registry which knows the tools of the collections.</param>
    /// <param name="collectionId">The ID of the collection.</param>
    /// <returns>True when nobody may use the collection.</returns>
    private bool IsSwitchedOffByOrganization(ToolRegistrySnapshot snapshot, string collectionId)
    {
        var disabledIds = this.settingsManager.ConfigurationData.Tools.DisabledToolIds;
        if (snapshot.GetSettingsIds(collectionId).Any(disabledIds.Contains))
            return true;

        return ToolSelectionRules.COLLECTIONS_PROTECTED_ALONG.TryGetValue(collectionId, out var otherCollectionId) && this.IsSwitchedOffByOrganization(snapshot, otherCollectionId);
    }

    /// <summary>
    /// The provider confidence a tool needs: the minimum of its collection, unless the user or an
    /// administrator raised or lowered it. A collection which is protected along with another one needs what that one
    /// needs, see ToolSelectionRules.COLLECTIONS_PROTECTED_ALONG.
    /// </summary>
    /// <remarks>
    /// This is the place that knows both halves — the collection's own minimum and the stored
    /// overrides — so callers holding only a tool ID come here instead of to the settings.
    /// </remarks>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    public ConfidenceLevel GetMinimumProviderConfidence(string toolOrCollectionId) => this.GetMinimumProviderConfidenceResolution(this.currentSnapshot, toolOrCollectionId).ConfidenceLevel;

    public ConfidenceLevel GetMinimumProviderConfidence(ToolDefinition definition) => this.GetMinimumProviderConfidence(definition.Id);

    /// <summary>
    /// Stores which provider confidence the collection of a tool needs, as the user chose it.
    /// </summary>
    /// <remarks>
    /// Whatever tool of a collection the level is chosen for, it is stored for the collection, so
    /// all of its tools need the same level afterward. The same goes for a collection which is protected
    /// along with another one: the level is stored for that one, and both need it.
    /// </remarks>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    /// <param name="confidenceLevel">The level the user chose. Choosing the collection's own minimum removes the override.</param>
    public void SetMinimumProviderConfidence(string toolOrCollectionId, ConfidenceLevel confidenceLevel)
    {
        var snapshot = this.currentSnapshot;
        var collectionId = GetConfidenceCollectionId(snapshot, toolOrCollectionId);
        this.settingsManager.SetMinimumProviderConfidence(snapshot.GetSettingsIds(collectionId), confidenceLevel, snapshot.GetDefaultMinimumProviderConfidence(collectionId));
    }

    private SettingsManager.ToolMinimumProviderConfidenceResolution GetMinimumProviderConfidenceResolution(ToolRegistrySnapshot snapshot, string toolOrCollectionId)
    {
        var collectionId = GetConfidenceCollectionId(snapshot, toolOrCollectionId);
        return this.settingsManager.GetMinimumProviderConfidenceResolution(snapshot.GetSettingsIds(collectionId), snapshot.GetDefaultMinimumProviderConfidence(collectionId));
    }

    /// <summary>
    /// The collection whose provider confidence a tool needs: its own, or the one which that is protected along with.
    /// </summary>
    /// <param name="snapshot">The state of the registry which knows the tools of the collections.</param>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    /// <returns>The ID of the collection, see ToolSelectionRules.COLLECTIONS_PROTECTED_ALONG.</returns>
    private static string GetConfidenceCollectionId(ToolRegistrySnapshot snapshot, string toolOrCollectionId)
    {
        var collectionId = snapshot.GetCollectionId(toolOrCollectionId);
        return ToolSelectionRules.COLLECTIONS_PROTECTED_ALONG.GetValueOrDefault(collectionId, collectionId);
    }

    /// <summary>
    /// Whether the calls of the collection of a tool require confirmation, and who decided it.
    /// </summary>
    /// <remarks>
    /// Counts while DataTools.ToolApprovalMode asks for the tools which require confirmation, see ToolApprovalRules.
    /// A tool which asks whatever the settings say, see IToolImplementation.ApprovalRequirement, asks also when this
    /// says NOT_REQUIRED.
    /// </remarks>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    public ToolApprovalNeedResolution GetApprovalNeedResolution(string toolOrCollectionId)
    {
        var snapshot = this.currentSnapshot;
        return this.ResolveApprovalNeed(snapshot, snapshot.GetCollectionId(toolOrCollectionId), this.settingsManager.ConfigurationData.Tools.UserToolApprovalByToolId);
    }

    /// <summary>
    /// Stores whether the calls of the collection of a tool require confirmation, as the user chose it.
    /// </summary>
    /// <remarks>
    /// Whatever tool of a collection the user chose this for, it is stored for the collection. Changes nothing when
    /// the organization fixed the collection, since the user cannot change what it decided.
    /// </remarks>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    /// <param name="need">What the user chose.</param>
    public void SetApprovalNeed(string toolOrCollectionId, ToolApprovalNeed need)
    {
        var snapshot = this.currentSnapshot;
        var collectionId = snapshot.GetCollectionId(toolOrCollectionId);
        var withoutUserChoice = this.ResolveApprovalNeed(snapshot, collectionId, NO_USER_CHOICES);
        if (withoutUserChoice.IsLocked)
            return;

        ToolApprovalNeeds.Store(snapshot.GetSettingsIds(collectionId), need, withoutUserChoice.Need, this.settingsManager.ConfigurationData.Tools.UserToolApprovalByToolId);
    }

    /// <summary>
    /// The collections whose need for confirmation somebody decided, by their IDs.
    /// </summary>
    /// <remarks>
    /// The other collections follow the kind of outbound data of each of their tools, which ToolApprovalRules asks
    /// for each call, see ToolApprovalPolicy.NeedByCollectionId.
    /// </remarks>
    public IReadOnlyDictionary<string, ToolApprovalNeed> GetDecidedApprovalNeeds() => this.GetDecidedApprovalNeeds(this.currentSnapshot);

    /// <summary>
    /// What the settings say about confirming tool calls, for one request, from one state of the registry.
    /// </summary>
    /// <remarks>
    /// The policy finds the collections of the tools in the snapshot it was read from, not in the registry: it travels
    /// with a request through all of its rounds, and a rebuild meanwhile must neither move a tool into another
    /// collection nor make an allowance for the chat hold for a collection the request never offered. See
    /// ToolApprovalPolicy.From.
    /// </remarks>
    /// <returns>The policy for one request.</returns>
    public ToolApprovalPolicy GetApprovalPolicy() => this.GetApprovalPolicy(this.currentSnapshot);

    private ToolApprovalPolicy GetApprovalPolicy(ToolRegistrySnapshot snapshot) => ToolApprovalPolicy.Create(this.settingsManager, snapshot.GetCollectionId, this.GetDecidedApprovalNeeds(snapshot), snapshot.HarnessToolIds);

    private IReadOnlyDictionary<string, ToolApprovalNeed> GetDecidedApprovalNeeds(ToolRegistrySnapshot snapshot)
    {
        var needs = new Dictionary<string, ToolApprovalNeed>(StringComparer.Ordinal);
        var userTable = this.settingsManager.ConfigurationData.Tools.UserToolApprovalByToolId;
        foreach (var collectionId in snapshot.DefinitionsById.Keys.Select(snapshot.GetCollectionId).Distinct(StringComparer.Ordinal))
        {
            var resolution = this.ResolveApprovalNeed(snapshot, collectionId, userTable);
            if (resolution.Source is not ToolApprovalNeedSource.DEFAULT)
                needs[collectionId] = resolution.Need;
        }

        return needs;
    }

    private ToolApprovalNeedResolution ResolveApprovalNeed(ToolRegistrySnapshot snapshot, string collectionId, IReadOnlyDictionary<string, string> userTable)
    {
        // Asked first, since it also brings back a locked table which somebody changed meanwhile:
        var isOrganizationTableLocked = ManagedConfiguration.TryGet(x => x.Tools, x => x.ToolApprovalByToolId, out var configMeta) && configMeta.IsLocked;
        return ToolApprovalNeeds.Resolve(snapshot.GetSettingsIds(collectionId), this.settingsManager.ConfigurationData.Tools.ToolApprovalByToolId, isOrganizationTableLocked, userTable, GetDefaultApprovalNeed(snapshot, collectionId));
    }

    /// <summary>
    /// Whether a collection requires confirmation when nobody decided: when one of its tools sends its arguments
    /// beyond AI Studio and the services configured in it, see ToolApprovalRules.RequiresApprovalByDefault.
    /// </summary>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    public ToolApprovalNeed GetDefaultApprovalNeed(string toolOrCollectionId) => GetDefaultApprovalNeed(this.currentSnapshot, toolOrCollectionId);

    private static ToolApprovalNeed GetDefaultApprovalNeed(ToolRegistrySnapshot snapshot, string toolOrCollectionId) => snapshot.GetToolIdsOfCollection(snapshot.GetCollectionId(toolOrCollectionId))
        .Select(snapshot.GetDefinition)
        .OfType<ToolDefinition>()
        .Select(snapshot.GetImplementation)
        .OfType<IToolImplementation>()
        .Any(implementation => ToolApprovalRules.RequiresApprovalByDefault(implementation.OutboundData))
        ? ToolApprovalNeed.REQUIRED
        : ToolApprovalNeed.NOT_REQUIRED;

    /// <summary>
    /// Whether this installation knows a tool or a tool collection by this ID.
    /// </summary>
    /// <param name="toolOrCollectionId">The ID of a tool, or of a collection.</param>
    public bool IsKnown(string toolOrCollectionId) => this.currentSnapshot.IsKnown(toolOrCollectionId);

    /// <summary>
    /// Turns a selection into the collections which actually run.
    /// </summary>
    /// <remarks>
    /// Every ID turns into the ID of its collection: a selection which names one tool of a
    /// collection, such as one stored before the tool joined it, selects the whole collection.
    /// Duplicates go, and so do the tools nobody selects, see ToolActivation. Semantic Search, for
    /// instance, offers itself whenever the data sources of a chat call for it; kept in a selection, it would
    /// appear on the security card of a plugin and in its audit without the selection having any
    /// say in whether it runs. An ID this installation does not know stays, because the tool may
    /// arrive with a plugin installed later.<br/><br/>
    /// It also adds what a collection depends on, see ToolSelectionRules.COMPANION_TOOL_IDS: Search
    /// Confluence only finds pages, so it brings Read Web Page along to open them, and Create Table
    /// brings the Mathematics tools along. An added collection keeps its own rules. It is still
    /// dropped when it is switched off or the provider's confidence is too low, and Read Web Page
    /// reaches a wiki on a private or VPN address only when its host is allowed there.<br/><br/>
    /// Every place which shows or stores a selection normalizes it, the tool selection fields
    /// included. That way a chat, a template, a policy, or an assistant plugin shows the collections
    /// which will actually run.
    /// </remarks>
    /// <param name="selectedIds">The IDs of the selected tools or collections.</param>
    /// <returns>The IDs of the collections, as a new set.</returns>
    public HashSet<string> NormalizeSelection(IEnumerable<string> selectedIds) => NormalizeSelection(this.currentSnapshot, selectedIds);

    private static HashSet<string> NormalizeSelection(ToolRegistrySnapshot snapshot, IEnumerable<string> selectedIds)
    {
        var normalized = selectedIds.Select(snapshot.GetCollectionId).ToHashSet(StringComparer.Ordinal);
        foreach (var (toolId, companionToolId) in ToolSelectionRules.COMPANION_TOOL_IDS)
            if (normalized.Contains(snapshot.GetCollectionId(toolId)))
                normalized.Add(snapshot.GetCollectionId(companionToolId));

        normalized.RemoveWhere(id => snapshot.GetDefinition(id) is { Activation: not ToolActivation.SELECTION });
        return normalized;
    }

    /// <summary>
    /// The tools a selection runs: each tool of each collection it selects.
    /// </summary>
    /// <remarks>
    /// The one place where a collection turns into its tools. People select and configure
    /// collections, but the model sees every tool on its own, so whatever prepares or counts a
    /// request, and whatever shows what a plugin will run, comes here. An ID this installation does
    /// not know stays as it is.
    /// </remarks>
    /// <param name="selectedIds">The IDs of the selected tools or collections.</param>
    /// <returns>The IDs of the tools, as a new set.</returns>
    public HashSet<string> ExpandSelection(IEnumerable<string> selectedIds) => ExpandSelection(this.currentSnapshot, selectedIds);

    private static HashSet<string> ExpandSelection(ToolRegistrySnapshot snapshot, IEnumerable<string> selectedIds) => NormalizeSelection(snapshot, selectedIds)
        .SelectMany(snapshot.GetToolIdsOfCollection)
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The part of a selection a selection field shows: every collection but those the user switched off.
    /// </summary>
    /// <remarks>
    /// A field lists no collection the user switched off, so it must not count one as selected
    /// either. Changing the selection afterward goes through KeepSwitchedOffByUser, which puts
    /// these collections back.
    /// </remarks>
    /// <param name="selectedIds">The IDs of the selected tools or collections.</param>
    /// <returns>The IDs of the collections to show as selected, as a new set.</returns>
    public HashSet<string> LeaveOutSwitchedOffByUser(IEnumerable<string> selectedIds)
    {
        var snapshot = this.currentSnapshot;
        var shown = NormalizeSelection(snapshot, selectedIds);
        shown.RemoveWhere(id => this.IsSwitchedOffByUser(snapshot, id));
        return shown;
    }

    /// <summary>
    /// A selection as somebody changed it in a field, plus the collections of the previous selection which the user switched off.
    /// </summary>
    /// <remarks>
    /// Switching a collection off only hides it. A chat template, a policy, or the defaults of an
    /// assistant which named it keep naming it, even when somebody changes them while it is off,
    /// so switching it on again brings it back wherever it was selected.
    /// </remarks>
    /// <param name="previousIds">The selection before the change, as stored.</param>
    /// <param name="changedIds">The selection as the field reports it after the change.</param>
    /// <returns>The IDs of the collections to store, as a new set.</returns>
    public HashSet<string> KeepSwitchedOffByUser(IEnumerable<string> previousIds, IEnumerable<string> changedIds)
    {
        var snapshot = this.currentSnapshot;
        var kept = NormalizeSelection(snapshot, changedIds);
        kept.UnionWith(NormalizeSelection(snapshot, previousIds).Where(id => this.IsSwitchedOffByUser(snapshot, id)));
        return kept;
    }

    /// <summary>
    /// The collections preselected in a component, as its settings hold them.
    /// </summary>
    /// <remarks>
    /// The user chooses them in the settings of the component, and a configuration plugin presets
    /// or locks them there, see ComponentsExtensions.GetToolSelection. Whatever of them cannot run
    /// is left out when a message is sent.
    /// </remarks>
    public HashSet<string> GetDefaultToolIds(Components component) => component.GetToolSelection(this.settingsManager.ConfigurationData).Preselection is { } preselection
        ? NormalizeSelection(this.currentSnapshot, preselection.PreselectedToolIds)
        : [];

    /// <summary>
    /// Narrows a selection to the tools the given provider may actually use in this chat.
    /// </summary>
    /// <remarks>
    /// Used before a request is sent, so the chat records what will really be available rather
    /// than what the user once ticked, and by the token count below the message field, so a tool
    /// the request leaves out does not count. Lives here because judging a tool needs its
    /// collection: the settings know the overrides, the collection knows its own minimum.
    /// Where the chat may still send data is judged with the rule the preparation of a request
    /// uses, see CheckToolAsync.<br/><br/>
    /// Returns tools rather than collections, since a collection may lose some of its tools here,
    /// e.g., one which a mailbox read by the chat keeps back. Handed to a request again, they turn
    /// into their whole collection once more, and the request leaves out the same tools again.
    /// </remarks>
    /// <param name="provider">The provider the request goes to.</param>
    /// <param name="selectedToolIds">The tools or collections the user selected.</param>
    /// <param name="outboundDataRestriction">Where the chat may still send data, see ChatThread.RequiredOutboundDataRestriction.</param>
    /// <returns>The IDs of the selected tools that are enabled, active, available, allowed by the provider's confidence, and allowed by the outbound data restriction.</returns>
    public HashSet<string> FilterToolIdsForProvider(AIStudio.Settings.Provider provider, IEnumerable<string> selectedToolIds, OutboundDataRestriction outboundDataRestriction)
    {
        if (!this.settingsManager.AreToolsEnabled())
            return [];

        if (!provider.GetToolCallingAvailability().IsAvailable)
            return [];

        var snapshot = this.currentSnapshot;
        var providerConfidence = provider.UsedLLMProvider.GetConfidence(this.settingsManager).Level;
        var filtered = ExpandSelection(snapshot, selectedToolIds);
        foreach (var toolId in filtered.ToList())
        {
            if (this.GetSwitchOffReason(snapshot, toolId) is not ToolOfferBlockReason.NONE)
            {
                filtered.Remove(toolId);
                continue;
            }

            if (!ToolSelectionRules.IsProviderConfidenceAllowed(providerConfidence, this.GetMinimumProviderConfidenceResolution(snapshot, toolId).ConfidenceLevel))
            {
                filtered.Remove(toolId);
                continue;
            }

            if (snapshot.GetDefinition(toolId) is not { } definition || snapshot.GetImplementation(definition) is not { } implementation)
                continue;

            if (!implementation.IsAvailable || !ToolSelectionRules.IsOutboundDataAllowed(outboundDataRestriction, implementation))
                filtered.Remove(toolId);
        }

        return filtered;
    }

    /// <summary>
    /// The collections somebody can select in this component.
    /// </summary>
    /// <remarks>
    /// Every selection in the app is built from this list: the one below the message field, the
    /// defaults, the templates, and the tools the AI picks for a new assistant. A tool which offers
    /// itself from the context of a chat is left out, because selecting it would change nothing.
    /// So is a collection the user switched off: they never need it, so it would only take up room.
    /// One the organization switched off stays, locked, so the user learns why it does not work.
    /// The tool list of the app settings asks for all definitions instead, so the user can switch
    /// a collection on again, and an organization can still switch a tool which offers itself off
    /// or set the trust it requires.
    /// </remarks>
    public Task<IReadOnlyList<ToolCatalogItem>> GetCatalogAsync(Components component) => this.GetCatalogAsync(this.currentSnapshot, component);

    private async Task<IReadOnlyList<ToolCatalogItem>> GetCatalogAsync(ToolRegistrySnapshot snapshot, Components component)
    {
        var definitions = GetDefinitionsForComponent(snapshot, component).Where(x => x.Activation is ToolActivation.SELECTION);
        var catalog = await this.GetCatalogAsync(snapshot, definitions);
        return catalog.Where(item => item.SwitchOffReason is not ToolOfferBlockReason.TOOL_SWITCHED_OFF_BY_USER).ToList();
    }

    /// <summary>
    /// Reduces a set of IDs to the collections a user could switch on themselves in this component.
    /// </summary>
    /// <remarks>
    /// For preselecting tools on someone's behalf, such as when a launcher opens a chat. A tool
    /// this installation does not know, one an organization or the user switched off, or one whose
    /// settings are incomplete cannot be enabled by hand either, so handing it over as enabled would show the
    /// user a state they could not have produced and could not fix from where they are. The
    /// provider confidence stays out of this: it belongs to the moment a message is sent, not to
    /// the selection, and it may well be a different provider by then.
    /// </remarks>
    public async Task<HashSet<string>> FilterSelectableToolIdsAsync(Components component, IEnumerable<string> toolIds)
    {
        var snapshot = this.currentSnapshot;
        var wantedIds = NormalizeSelection(snapshot, toolIds);
        if (wantedIds.Count is 0 || !this.settingsManager.AreToolsEnabled())
            return [];

        var catalog = await this.GetCatalogAsync(snapshot, component);
        return catalog
            .Where(x => wantedIds.Contains(x.Id) && x is { IsActive: true, ConfigurationState.IsConfigured: true })
            .Select(x => x.Id)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The entry of one collection as people see it, with all of its tools which exist here.
    /// </summary>
    /// <param name="toolOrCollectionId">The ID of the collection, or of one of its tools.</param>
    /// <returns>The entry, or null when none of its tools exists here.</returns>
    public async Task<ToolCatalogItem?> GetCatalogItemAsync(string toolOrCollectionId)
    {
        var snapshot = this.currentSnapshot;
        var definitions = snapshot.GetToolIdsOfCollection(snapshot.GetCollectionId(toolOrCollectionId))
            .Select(snapshot.GetDefinition)
            .OfType<ToolDefinition>();

        return (await this.GetCatalogAsync(snapshot, definitions)).SingleOrDefault();
    }

    /// <summary>
    /// The entries for these tools as people see them: one per collection, ordered by name.
    /// </summary>
    /// <remarks>
    /// A collection holds only those of its tools which are among the given ones and exist right
    /// now, so it disappears with the last of them, e.g., while the preview of its tools is off.
    /// </remarks>
    public Task<IReadOnlyList<ToolCatalogItem>> GetCatalogAsync(IEnumerable<ToolDefinition> definitions) => this.GetCatalogAsync(this.currentSnapshot, definitions);

    private async Task<IReadOnlyList<ToolCatalogItem>> GetCatalogAsync(ToolRegistrySnapshot snapshot, IEnumerable<ToolDefinition> definitions)
    {
        var toolsByCollectionId = new Dictionary<string, List<ToolCatalogTool>>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            if (snapshot.GetImplementation(definition) is not { IsAvailable: true } implementation)
                continue;

            var collectionId = snapshot.GetCollectionId(definition.Id);
            if (!toolsByCollectionId.TryGetValue(collectionId, out var tools))
            {
                tools = [];
                toolsByCollectionId[collectionId] = tools;
            }

            tools.Add(new(definition, implementation, await this.toolSettingsService.GetConfigurationStateAsync(definition, implementation)));
        }

        var approvalPolicy = this.GetApprovalPolicy(snapshot);
        return toolsByCollectionId
            .Select(entry => this.CreateCatalogItem(snapshot, entry.Key, entry.Value, approvalPolicy))
            .OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Describes one collection with the given tools: a declared one as it presents itself, otherwise the tool which forms it.
    /// </summary>
    /// <param name="snapshot">The state of the registry the whole catalog is built from.</param>
    /// <param name="collectionId">The ID of the collection.</param>
    /// <param name="tools">Those of its tools which exist here.</param>
    /// <param name="approvalPolicy">What the settings say about confirming tool calls, read once for all entries.</param>
    private ToolCatalogItem CreateCatalogItem(ToolRegistrySnapshot snapshot, string collectionId, List<ToolCatalogTool> tools, ToolApprovalPolicy approvalPolicy)
    {
        var declaredCollection = snapshot.CollectionsById.GetValueOrDefault(collectionId);
        if (declaredCollection is not null)
            tools = declaredCollection.Definition.ToolIds.Join(tools, toolId => toolId, tool => tool.Definition.Id, (_, tool) => tool).ToList();

        var firstTool = tools[0];
        var confidenceCollectionId = GetConfidenceCollectionId(snapshot, collectionId);
        var confidenceCollection = snapshot.CollectionsById.GetValueOrDefault(confidenceCollectionId)?.Collection;
        return new()
        {
            Id = collectionId,
            Icon = declaredCollection?.Collection.Icon ?? firstTool.Implementation.Icon,
            DisplayName = declaredCollection?.Collection.GetDisplayName() ?? firstTool.Implementation.GetDisplayName(),
            Description = declaredCollection?.Collection.GetDescription() ?? firstTool.Implementation.GetDescription(),
            DescriptionForLLM = declaredCollection?.Definition.DescriptionForLLM ?? firstTool.Definition.Function.DescriptionForLLM,
            Tools = tools,
            ConfigurationState = tools.FirstOrDefault(tool => !tool.ConfigurationState.IsConfigured)?.ConfigurationState ?? new() { IsConfigured = true },
            SwitchOffReason = this.GetSwitchOffReason(snapshot, collectionId),
            MinimumProviderConfidence = this.GetMinimumProviderConfidenceResolution(snapshot, collectionId).ConfidenceLevel,
            DefaultMinimumProviderConfidence = snapshot.GetDefaultMinimumProviderConfidence(confidenceCollectionId),
            ConfidenceTakenOverFrom = confidenceCollectionId == collectionId ? null : confidenceCollection?.GetDisplayName() ?? confidenceCollectionId,
            PerSourceConfidence = confidenceCollection is not null ? confidenceCollection.GetPerSourceConfidence() : firstTool.Implementation.GetPerSourceConfidence(),
            ApprovalNeed = this.ResolveApprovalNeed(snapshot, collectionId, this.settingsManager.ConfigurationData.Tools.UserToolApprovalByToolId),
            MayRequireApproval = tools.Any(tool => ToolApprovalRules.MayRequireApproval(approvalPolicy, tool.Definition.Id, tool.Implementation)),
            AsksInEveryMode = tools.Any(tool => ToolApprovalRules.AsksInEveryMode(tool.Implementation)),
        };
    }

    /// <summary>
    /// What a request offers the model: its tools, each with the function it offers in this request, and a search when they are too many.
    /// </summary>
    /// <remarks>
    /// Model capabilities are not a parameter on purpose: they are read from the given provider,
    /// which carries the user's expert capability overrides. Passing them in separately allowed a
    /// caller to gate tools on capabilities that differed from the ones the availability check saw.<br/><br/>
    /// The candidates are the tools of the selected collections and every tool which offers itself
    /// from the context of the chat, see ToolActivation. Each one passes the same checks, and only
    /// then is it asked what it offers in this request, see IToolImplementation.ResolveFunctionAsync
    /// and IToolImplementation.ResolveSystemPromptInstructionsAsync.<br/><br/>
    /// Where a harness drives the thread, its control tools come first, and of all others only those
    /// remain which it allows, see IToolHarness.<br/><br/>
    /// Whether the model has to search its tools is decided before they are asked, because the answer
    /// changes how they word their instructions, see ToolResolutionContext.SearchesTools.
    /// </remarks>
    /// <param name="context">The request being prepared.</param>
    /// <param name="selectedToolIds">The tools or collections selected for the request.</param>
    /// <param name="mayRunTools">Whether the request may run tools at all, as its caller decides.</param>
    /// <param name="token">The cancellation token of the request.</param>
    /// <returns>The offer, empty when the request offers no tool.</returns>
    public async Task<ToolOffer> GetOfferAsync(ToolResolutionContext context, IEnumerable<string> selectedToolIds, bool mayRunTools, CancellationToken token = default)
    {
        var provider = context.Provider;
        var component = context.Component;
        var providerConfidence = context.ProviderConfidence;
        if (!this.settingsManager.AreToolsEnabled())
        {
            this.logger.LogDebug("Tool calling is skipped because tools are disabled by managed configuration.");
            return ToolOffer.EMPTY;
        }

        //
        // Where the user selects the tools, they must be able to see that selection; where the
        // assistant's own rules name them, there is nothing to see. Which of the two applies is
        // decided by the caller, because only it knows where its tools came from:
        //
        if (!mayRunTools)
        {
            this.logger.LogDebug("Tool calling is skipped for component '{Component}' because its tool selection is hidden and no assistant rule names the tools.", component);
            return ToolOffer.EMPTY;
        }

        var toolCallingAvailability = provider.GetToolCallingAvailability();
        if (!toolCallingAvailability.IsAvailable)
        {
            this.logger.LogDebug("Tool calling is unavailable for provider '{Provider}' with model '{ModelId}': {Reason}", provider.InstanceName, provider.Model.Id, toolCallingAvailability.Message);
            return ToolOffer.EMPTY;
        }

        var snapshot = this.currentSnapshot;
        var selectedToolIdSet = ExpandSelection(snapshot, selectedToolIds);
        this.logger.LogDebug("Resolving runnable tools for provider '{Provider}' with model '{ModelId}'. Selected tool IDs: [{ToolIds}].", provider.InstanceName, provider.Model.Id, string.Join(", ", selectedToolIdSet.OrderBy(x => x, StringComparer.Ordinal)));

        var harness = context.ChatThread.RuntimeToolHarness;
        var definitions = GetDefinitionsForComponent(snapshot, component)
            .Where(x => x.Activation is ToolActivation.CONTEXT || selectedToolIdSet.Contains(x.Id))
            .Where(x => harness is null || harness.AllowedToolIds.Contains(x.Id))
            .ToList();

        var outboundDataRestriction = context.ChatThread.RequiredOutboundDataRestriction.Restriction;
        List<RunnableTool> candidates = harness is null ? [] : [..GetControlTools(snapshot, harness, component)];
        foreach (var definition in definitions)
        {
            var check = await this.CheckToolAsync(snapshot, definition, providerConfidence, outboundDataRestriction);
            if (check.MinimumConfidence is { } minimumConfidence)
                this.logger.LogDebug("Tool '{ToolId}' uses minimum provider confidence '{ConfidenceLevel}' from {Source}.", definition.Id, minimumConfidence.ConfidenceLevel, minimumConfidence.Source);

            switch (check)
            {
                case { BlockReason: ToolOfferBlockReason.NONE, Implementation: { } implementation }:
                    candidates.Add(new RunnableTool(definition, implementation));
                    break;

                case { BlockReason: ToolOfferBlockReason.TOOL_SWITCHED_OFF }:
                    this.logger.LogDebug("Skipping tool '{ToolId}' because it is disabled by managed configuration.", definition.Id);
                    break;

                case { BlockReason: ToolOfferBlockReason.TOOL_SWITCHED_OFF_BY_USER }:
                    this.logger.LogDebug("Skipping tool '{ToolId}' because the user switched it off in the tool settings.", definition.Id);
                    break;

                case { BlockReason: ToolOfferBlockReason.NOT_CONFIGURED }:
                    this.logger.LogDebug("Skipping tool '{ToolId}' because it is not configured.", definition.Id);
                    break;

                case { BlockReason: ToolOfferBlockReason.PROVIDER_CONFIDENCE_TOO_LOW }:
                    this.logger.LogInformation("Skipping tool '{ToolId}' because provider confidence '{ProviderConfidence}' is below the required minimum '{MinimumConfidence}'.", definition.Id, providerConfidence, check.MinimumConfidence?.ConfidenceLevel);
                    break;

                case { BlockReason: ToolOfferBlockReason.OUTBOUND_DATA_RESTRICTED }:
                    this.logger.LogInformation("Skipping tool '{ToolId}' because the chat holds internal content which restricts outbound data to '{OutboundDataRestriction}'. Origin={Origin}", definition.Id, outboundDataRestriction, context.ChatThread.RequiredOutboundDataRestriction.Origin);
                    break;

                case { BlockReason: ToolOfferBlockReason.NOT_AVAILABLE_HERE }:
                    this.logger.LogWarning("Skipping tool '{ToolId}' because no implementation is registered.", definition.Id);
                    break;
            }
        }

        foreach (var selectedToolId in selectedToolIdSet.Where(selectedToolId => definitions.All(definition => !definition.Id.Equals(selectedToolId, StringComparison.Ordinal))))
            this.logger.LogDebug("Skipping tool '{ToolId}' because it is not selected in this component or not available in this context.", selectedToolId);

        //
        // Every tool is checked before the first one is asked what it offers, so each one learns
        // which others the request may offer, and its instructions name no tool the model does
        // not get:
        //
        var loadedToolIds = GetLoadedToolIds(context.ChatThread);
        var selectedCandidateIds = candidates.Select(candidate => candidate.Definition).Where(definition => definition.Activation is ToolActivation.SELECTION).Select(definition => definition.Id).ToList();
        var resolutionContext = context with
        {
            CandidateToolIds = candidates.Select(candidate => candidate.Definition.Id).ToHashSet(StringComparer.Ordinal),
            SearchesTools = this.SearchesTools(snapshot, provider, selectedCandidateIds, loadedToolIds),
        };

        var result = new List<RunnableTool>(candidates.Count);
        foreach (var (definition, implementation) in candidates)
        {
            var toolContext = resolutionContext with { MinimumProviderConfidence = this.GetMinimumProviderConfidenceResolution(snapshot, definition.Id).ConfidenceLevel };
            if (await this.ResolveAsync(definition, implementation, toolContext, token) is { } offeredDefinition)
                result.Add(new RunnableTool(offeredDefinition, implementation));
        }

        return resolutionContext.SearchesTools
            ? await this.CreateOfferWithSearchAsync(snapshot, result, selectedCandidateIds, loadedToolIds, resolutionContext, token)
            : ToolOffer.Direct(result);
    }

    /// <summary>
    /// The tools with which the model steers the work of a harness, in the order the harness names them.
    /// </summary>
    /// <remarks>
    /// As for Search Tools, the settings have no say in them: there is nothing to select, to switch off, or to configure,
    /// and a run which may not hand in its report could never end. Without any tools at all, there is no such run either,
    /// see SettingsManager.AreToolsEnabled.
    /// </remarks>
    private static IEnumerable<RunnableTool> GetControlTools(ToolRegistrySnapshot snapshot, IToolHarness harness, Components component)
    {
        foreach (var toolId in harness.ControlToolIds)
        {
            if (snapshot.GetDefinition(toolId) is not { Activation: ToolActivation.HARNESS } definition || !definition.VisibleIn.IsVisibleIn(component))
                continue;

            if (snapshot.GetImplementation(definition) is { IsAvailable: true } implementation)
                yield return new RunnableTool(definition, implementation);
        }
    }

    /// <summary>
    /// Whether the model has to search the selected tools of a request instead of getting all of them right away.
    /// </summary>
    /// <remarks>
    /// Tools which offer themselves from the context of the chat do not count: the model gets them either way. Once every
    /// selected tool is loaded, there is nothing left to search.
    /// </remarks>
    /// <param name="snapshot">The registered tools.</param>
    /// <param name="provider">The provider, whose model has the context window.</param>
    /// <param name="selectedToolIds">The selected tools which passed every check.</param>
    /// <param name="loadedToolIds">The tools the model loaded earlier in this chat.</param>
    private bool SearchesTools(ToolRegistrySnapshot snapshot, AIStudio.Settings.Provider provider, IReadOnlyCollection<string> selectedToolIds, IReadOnlyCollection<string> loadedToolIds)
    {
        if (!this.settingsManager.ConfigurationData.Tools.UseToolSearch || snapshot.GetDefinition(ToolSelectionRules.SEARCH_TOOLS_TOOL_ID) is not { Activation: ToolActivation.HARNESS })
            return false;

        if (selectedToolIds.All(loadedToolIds.Contains))
            return false;

        return snapshot.EstimateTokens(selectedToolIds) > ToolSearchRules.GetThreshold(provider.GetModelProfile().Context);
    }

    /// <summary>
    /// The tools the model loaded earlier in a chat, in the order of loading, each followed by those which come along with it.
    /// </summary>
    /// <remarks>
    /// A tool may have been switched off since, so whoever reads them still has to check which of them the request offers.
    /// </remarks>
    private static IReadOnlyList<string> GetLoadedToolIds(ChatThread chatThread) => chatThread.LoadedToolIds
        .SelectMany(toolId => ToolSelectionRules.GetToolsLoadedAlong(toolId).Prepend(toolId))
        .Distinct(StringComparer.Ordinal)
        .ToList();

    /// <summary>
    /// Offers the search, the control tools of a harness, the tools which offer themselves, and those the model loaded before. The model has to load all others.
    /// </summary>
    /// <remarks>
    /// The loaded tools come last and in the order of loading, so a tool loaded meanwhile only makes the list longer, and
    /// the prompt cache of a provider keeps working.
    /// </remarks>
    /// <param name="snapshot">The registered tools.</param>
    /// <param name="tools">The tools of the request.</param>
    /// <param name="selectedToolIds">The selected tools SearchesTools decided about, for the log. Some of them may offer nothing in this request.</param>
    /// <param name="loadedToolIds">The tools the model loaded earlier in this chat.</param>
    /// <param name="context">The request being prepared.</param>
    /// <param name="token">The cancellation token of the request.</param>
    private async Task<ToolOffer> CreateOfferWithSearchAsync(ToolRegistrySnapshot snapshot, IReadOnlyList<RunnableTool> tools, IReadOnlyCollection<string> selectedToolIds, IReadOnlyList<string> loadedToolIds, ToolResolutionContext context, CancellationToken token)
    {
        var searchableTools = DescribeForSearch(snapshot, tools.Where(tool => tool.Definition.Activation is ToolActivation.SELECTION));

        // The tools which were left to load may offer nothing in this request:
        if (searchableTools.All(tool => loadedToolIds.Contains(tool.ToolId, StringComparer.Ordinal)))
            return ToolOffer.Direct(tools);

        var definition = snapshot.GetDefinition(ToolSelectionRules.SEARCH_TOOLS_TOOL_ID)!;
        var implementation = snapshot.GetImplementation(definition)!;
        if (await this.ResolveAsync(definition, implementation, context with { SearchableTools = searchableTools }, token) is not { } offeredDefinition)
            return ToolOffer.Direct(tools);

        var loadedTools = loadedToolIds.Select(toolId => tools.FirstOrDefault(tool => tool.Definition.Id.Equals(toolId, StringComparison.Ordinal))).OfType<RunnableTool>().ToList();
        var directTools = tools
            .Where(tool => tool.Definition.Activation is not ToolActivation.SELECTION && !ToolSelectionRules.WaitsForAnotherTool(tool.Definition.Id, context.ChatThread))
            .Except(loadedTools)
            .Concat(loadedTools)
            .ToList();

        var directToolIds = directTools.Select(tool => tool.Definition.Id).ToHashSet(StringComparer.Ordinal);
        var deferredTools = tools.Where(tool => !directToolIds.Contains(tool.Definition.Id)).ToList();
        this.logger.LogInformation(
            "The model '{ModelId}' has to search the tools of this request. ToolCount={ToolCount}, LoadedToolCount={LoadedToolCount}, DeferredToolCount={DeferredToolCount}, EstimatedTokens={EstimatedTokens}, Threshold={Threshold}",
            context.Provider.Model.Id,
            tools.Count,
            loadedTools.Count,
            deferredTools.Count,
            snapshot.EstimateTokens(selectedToolIds),
            ToolSearchRules.GetThreshold(context.Provider.GetModelProfile().Context));

        var searchTool = new RunnableTool(offeredDefinition with { AnnouncedTools = Announce(deferredTools.Select(tool => tool.Definition)) }, implementation);
        return ToolOffer.WithSearch(searchTool, directTools, deferredTools, searchableTools);
    }

    /// <summary>
    /// The tools whose rule the model has to know before it loads them, see ToolDefinition.RuleBeforeLoading.
    /// </summary>
    private static IReadOnlyList<ToolDefinition> Announce(IEnumerable<ToolDefinition> definitions) => definitions
        .Select(definition => definition.AnnounceForLoading())
        .OfType<ToolDefinition>()
        .ToList();

    /// <summary>
    /// What the search knows about the given tools.
    /// </summary>
    private static IReadOnlyList<ToolSearchEntry> DescribeForSearch(ToolRegistrySnapshot snapshot, IEnumerable<RunnableTool> tools) => tools
        .Select(tool => ToolSearchEntry.Of(tool, snapshot.CollectionsById.GetValueOrDefault(snapshot.GetCollectionId(tool.Definition.Id))))
        .ToList();

    /// <summary>
    /// The tools a request would bring along right away, as far as this can be told without asking them.
    /// </summary>
    /// <remarks>
    /// For the token count below the message field, which cannot wait for the tools. It applies the rule of a request, see
    /// GetOfferAsync, so the count shows what the model really gets once it has to search its tools. The tools come with
    /// their registered definitions, though, and a tool which would offer nothing in this chat counts as well.
    /// </remarks>
    /// <param name="provider">The provider the request would go to.</param>
    /// <param name="selectedToolIds">The selected tools which passed the filter, see FilterToolIdsForProvider.</param>
    /// <param name="toolIdsFromContext">The tools which offer themselves in this chat.</param>
    /// <param name="chatThread">The chat, which knows the tools the model loaded before.</param>
    /// <returns>The definitions, with the search in place of the tools the model has to load first.</returns>
    public IReadOnlyList<ToolDefinition> EstimateToolsAtStart(AIStudio.Settings.Provider provider, IEnumerable<string> selectedToolIds, IEnumerable<string> toolIdsFromContext, ChatThread chatThread)
    {
        var snapshot = this.currentSnapshot;
        var selectedDefinitions = selectedToolIds.Select(snapshot.GetDefinition).OfType<ToolDefinition>().ToList();
        var definitionsFromContext = toolIdsFromContext.Select(snapshot.GetDefinition).OfType<ToolDefinition>().ToList();
        var loadedToolIds = GetLoadedToolIds(chatThread);
        if (!this.SearchesTools(snapshot, provider, selectedDefinitions.Select(definition => definition.Id).ToList(), loadedToolIds))
            return [..selectedDefinitions, ..definitionsFromContext];

        var searchDefinition = snapshot.GetDefinition(ToolSelectionRules.SEARCH_TOOLS_TOOL_ID)!;
        var searchableTools = DescribeForSearch(snapshot, selectedDefinitions
            .Where(definition => snapshot.GetImplementation(definition) is not null)
            .Select(definition => new RunnableTool(definition, snapshot.GetImplementation(definition)!)));

        return
        [
            searchDefinition with { Function = SearchToolsTool.NameTools(searchDefinition, searchableTools), AnnouncedTools = Announce(selectedDefinitions.Where(definition => !loadedToolIds.Contains(definition.Id, StringComparer.Ordinal))) },
            ..definitionsFromContext.Where(definition => loadedToolIds.Contains(definition.Id, StringComparer.Ordinal) || !ToolSelectionRules.WaitsForAnotherTool(definition.Id, chatThread)),
            ..selectedDefinitions.Where(definition => loadedToolIds.Contains(definition.Id, StringComparer.Ordinal)),
        ];
    }

    /// <summary>
    /// Whether a tool can be offered to a provider in this component, and if not, what is in the way.
    /// </summary>
    /// <remarks>
    /// Asks the same questions, in the same order, as the preparation of a request does, because
    /// whoever decides something on the tool's behalf must not come to another answer than the
    /// request will. The RAG process, for instance, leaves the searching of the data sources to
    /// Semantic Search only when this says it can be offered; checks of its own which forgot one
    /// of these would leave a chat without its data sources.<br/><br/>
    /// Three questions stay out. Whether the tool is selected is the caller's business, and whether
    /// the tool has anything to offer right now depends on the chat, so only the preparation of a
    /// request can answer it. Where the chat may still send data belongs to the chat as well, see
    /// ChatThread.RequiredOutboundDataRestriction, so the tool is judged as for a chat which holds
    /// no internal content. Semantic Search, which the RAG process asks about, only reaches services
    /// configured in AI Studio, and no restriction ever keeps it back.
    /// </remarks>
    /// <param name="toolId">The tool to check.</param>
    /// <param name="provider">The provider the request would go to.</param>
    /// <param name="component">Where the request would come from.</param>
    /// <returns>ToolOfferBlockReason.NONE when nothing is in the way, otherwise the first obstacle found.</returns>
    public async Task<ToolOfferBlockReason> GetOfferBlockReasonAsync(string toolId, AIStudio.Settings.Provider provider, Components component)
    {
        if (!this.settingsManager.AreToolsEnabled())
            return ToolOfferBlockReason.TOOLS_SWITCHED_OFF;

        if (!provider.GetToolCallingAvailability().IsAvailable)
            return ToolOfferBlockReason.MODEL_CANNOT_USE_TOOLS;

        var snapshot = this.currentSnapshot;
        if (snapshot.GetDefinition(toolId) is not { } definition || !definition.VisibleIn.IsVisibleIn(component))
            return ToolOfferBlockReason.NOT_AVAILABLE_HERE;

        var providerConfidence = provider.UsedLLMProvider.GetConfidence(this.settingsManager).Level;
        return (await this.CheckToolAsync(snapshot, definition, providerConfidence, OutboundDataRestriction.UNRESTRICTED)).BlockReason;
    }

    /// <summary>
    /// How the data sources of a chat are actually searched: the way the user wants, or with every
    /// message when Semantic Search cannot be offered.
    /// </summary>
    /// <remarks>
    /// The one place which decides between the two. The RAG process, the data source selection,
    /// and the check of what a launched chat may search all ask here, so that none of them counts
    /// the AI operations of the RAG process in or out while another does the opposite. The chat searches
    /// itself when the user prefers it and GetOfferBlockReasonAsync has nothing against it. Its
    /// answer comes along whatever the user prefers, so that the user interface can leave out a
    /// choice which is none and say why the chat searches with every message.<br/><br/>
    /// Whether Semantic Search has data sources to offer right now is no question here. Without
    /// them, the RAG process would find nothing to search either: it asks the same checks, and more
    /// providers have to pass them.
    /// </remarks>
    /// <param name="options">The data source options of the chat.</param>
    /// <param name="provider">The provider the chat runs with.</param>
    /// <param name="component">Where the chat runs.</param>
    /// <returns>How the data sources are searched, and why Semantic Search cannot be used, if so.</returns>
    public async Task<EffectiveRetrievalMode> GetEffectiveRetrievalModeAsync(DataSourceOptions options, AIStudio.Settings.Provider provider, Components component)
    {
        var blockReason = await this.GetOfferBlockReasonAsync(ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID, provider, component);
        var searchesItself = options.RetrievalMode is DataSourceRetrievalMode.SEMANTIC_SEARCH && blockReason is ToolOfferBlockReason.NONE;
        return new(searchesItself ? DataSourceRetrievalMode.SEMANTIC_SEARCH : DataSourceRetrievalMode.EVERY_MESSAGE, blockReason);
    }

    /// <summary>
    /// Checks one tool on its own, apart from what applies to all tools of a request.
    /// </summary>
    /// <remarks>
    /// Shared by the preparation of a request and by GetOfferBlockReasonAsync, so the two cannot
    /// drift apart. It reports rather than logs: the preparation of a request writes down why a
    /// tool was left out, while a question asked by the user interface on every render must not.
    /// </remarks>
    private async Task<ToolCheck> CheckToolAsync(ToolRegistrySnapshot snapshot, ToolDefinition definition, ConfidenceLevel providerConfidence, OutboundDataRestriction outboundDataRestriction)
    {
        var switchOffReason = this.GetSwitchOffReason(snapshot, definition.Id);
        if (switchOffReason is not ToolOfferBlockReason.NONE)
            return new(switchOffReason, null, null);

        if (snapshot.GetImplementation(definition) is not { IsAvailable: true } implementation)
            return new(ToolOfferBlockReason.NOT_AVAILABLE_HERE, null, null);

        var configurationState = await this.toolSettingsService.GetConfigurationStateAsync(definition, implementation);
        if (!configurationState.IsConfigured)
            return new(ToolOfferBlockReason.NOT_CONFIGURED, implementation, null);

        var minimumConfidence = this.GetMinimumProviderConfidenceResolution(snapshot, definition.Id);
        if (!ToolSelectionRules.IsProviderConfidenceAllowed(providerConfidence, minimumConfidence.ConfidenceLevel))
            return new(ToolOfferBlockReason.PROVIDER_CONFIDENCE_TOO_LOW, implementation, minimumConfidence);

        if (!ToolSelectionRules.IsOutboundDataAllowed(outboundDataRestriction, implementation))
            return new(ToolOfferBlockReason.OUTBOUND_DATA_RESTRICTED, implementation, minimumConfidence);

        return new(ToolOfferBlockReason.NONE, implementation, minimumConfidence);
    }

    /// <summary>
    /// Asks a tool which passed every check what it offers in this request.
    /// </summary>
    /// <remarks>
    /// Two answers are taken: the function, of which only the description and the parameters count,
    /// and the instructions for the system prompt. The name and the strict mode stay as registered,
    /// because the model's calls find their tool by that name, and the rest of the definition was
    /// checked a moment ago and must not change after that. The instructions are asked for only once
    /// the tool has a function to offer, since they would otherwise describe a tool the model never
    /// gets to see.
    /// </remarks>
    /// <returns>The definition as offered in this request, or null when the tool has nothing to offer or could not say what.</returns>
    private async Task<ToolDefinition?> ResolveAsync(ToolDefinition definition, IToolImplementation implementation, ToolResolutionContext context, CancellationToken token)
    {
        ToolFunctionDefinition? function;
        string instructions;
        try
        {
            function = await implementation.ResolveFunctionAsync(definition, context, token);
            if (function is null)
            {
                this.logger.LogDebug("Skipping tool '{ToolId}' because it has nothing to offer in this request.", definition.Id);
                return null;
            }

            instructions = await implementation.ResolveSystemPromptInstructionsAsync(definition, context, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            this.logger.LogError(exception, "Skipping tool '{ToolId}' because it could not say what it offers in this request.", definition.Id);
            return null;
        }

        var offeredFunction = this.GetOfferedFunction(definition, function);
        if (ReferenceEquals(offeredFunction, definition.Function) && string.Equals(instructions, definition.SystemPromptInstructions, StringComparison.Ordinal))
            return definition;

        return definition with
        {
            Function = offeredFunction,
            SystemPromptInstructions = instructions,
        };
    }

    /// <summary>
    /// The function a tool offers in this request, made of what it answered and what it registered.
    /// </summary>
    /// <returns>The registered function when the tool offers it unchanged or offers something unusable, otherwise the tailored one with the registered name and strict mode.</returns>
    private ToolFunctionDefinition GetOfferedFunction(ToolDefinition definition, ToolFunctionDefinition function)
    {
        if (ReferenceEquals(function, definition.Function))
            return definition.Function;

        if (function.Parameters.ValueKind is not JsonValueKind.Object)
        {
            this.logger.LogWarning("Tool '{ToolId}' offered parameters which are not a JSON object schema. Its function is offered as registered instead.", definition.Id);
            return definition.Function;
        }

        if (!string.Equals(function.Name, definition.Function.Name, StringComparison.Ordinal) || function.Strict != definition.Function.Strict)
            this.logger.LogWarning("Tool '{ToolId}' changed the name or the strict mode of its function for a request. Both stay as registered.", definition.Id);

        return function with
        {
            Name = definition.Function.Name,
            Strict = definition.Function.Strict,
        };
    }
}