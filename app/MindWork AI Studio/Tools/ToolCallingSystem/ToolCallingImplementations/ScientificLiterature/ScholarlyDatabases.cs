using System.Globalization;

using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// The databases which the tools for scientific literature ask, together with the settings of these tools.
/// </summary>
/// <remarks>
/// The tools share the settings owner OWNER_ID, so each field holds one value for all of them, which an organization
/// addresses once, e.g., as "scientific_literature.arxiv.enabled". Every tool declares the fields through AddSettings and
/// answers for them through the methods below, so that no tool labels, checks, or defaults a field otherwise than the
/// others.
/// </remarks>
/// <param name="backends">The databases, in the order in which the settings show them.</param>
internal sealed class ScholarlyDatabases(IEnumerable<IScholarlyBackend> backends)
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ScholarlyDatabases).Namespace, nameof(ScholarlyDatabases));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ScholarlyDatabases).Namespace, nameof(ScholarlyDatabases));

    /// <summary>
    /// The settings owner of the tools, see ToolDefinition.SettingsOwnerId.
    /// </summary>
    internal const string OWNER_ID = "scientific_literature";

    /// <summary>
    /// The field which holds how many publications a search returns.
    /// </summary>
    internal const string MAX_RESULTS_SETTING = "maxResults";

    /// <summary>
    /// The field which holds whether a paper stays attached to the chat, see AttachedPapers.
    /// </summary>
    internal const string ATTACH_PAPERS_SETTING = "attachPapers";

    /// <summary>
    /// The most publications a search returns.
    /// </summary>
    /// <remarks>
    /// A later message of the chat knows the earlier results only by their addresses, and it names no more than these, see
    /// ToolCallHistoryNote.MAX_SOURCES.
    /// </remarks>
    internal const int MAX_RESULTS = 20;

    /// <summary>
    /// The last part of the name of the field which switches a database on or off, behind the group of the database.
    /// </summary>
    private const string USE_SETTING_SUFFIX = ".enabled";

    private const int DEFAULT_MAX_RESULTS = 10;

    /// <summary>
    /// Everybody may ask the databases there are without an account, so they work without any setup.
    /// </summary>
    private const ScholarlyDatabaseUse DEFAULT_USE = ScholarlyDatabaseUse.ON;

    /// <summary>
    /// A paper is long, and most questions need a part of it. Attached, it takes its room with every message.
    /// </summary>
    private const AttachedPapers DEFAULT_ATTACHED_PAPERS = AttachedPapers.OFF;

    private readonly IReadOnlyList<IScholarlyBackend> databases = [..backends];

    /// <summary>
    /// The database which a search asks, or null when all of them are switched off.
    /// </summary>
    /// <remarks>
    /// A single one so far. The results of several databases have to be merged first, which comes with the second one.
    /// </remarks>
    /// <param name="settingsValues">The settings of the tools.</param>
    public IPublicationSearch? FindSearch(IReadOnlyDictionary<string, string> settingsValues) => this.databases.OfType<IPublicationSearch>().FirstOrDefault(database => IsEnabled(database, settingsValues));

    /// <summary>
    /// Finds out which paper a text names, whether or not its database is switched on, see IsEnabled.
    /// </summary>
    /// <param name="text">The ID or the web address of a paper.</param>
    /// <returns>The paper, or null when no database knows such an ID or address.</returns>
    public PaperReference? FindPaper(string text) => this.databases.OfType<IPaperProvider>().Select(database => database.FindReference(text)).FirstOrDefault(reference => reference is not null);

    /// <summary>
    /// How many publications a search returns at most.
    /// </summary>
    /// <param name="settingsValues">The settings of the tools.</param>
    public static int ReadMaxResults(IReadOnlyDictionary<string, string> settingsValues) => Math.Min(ToolSettingsValueParser.ReadOptionalPositiveInt(settingsValues, MAX_RESULTS_SETTING) ?? DEFAULT_MAX_RESULTS, MAX_RESULTS);

    /// <summary>
    /// Whether AI Studio attaches a paper to the chat which fits there.
    /// </summary>
    /// <remarks>
    /// A value which nobody knows attaches nothing, and Validate says what is wrong with it.
    /// </remarks>
    /// <param name="settingsValues">The settings of the tools.</param>
    public static bool AttachesPapers(IReadOnlyDictionary<string, string> settingsValues)
    {
        var configuredPapers = settingsValues.GetValueOrDefault(ATTACH_PAPERS_SETTING);
        var attachedPapers = DEFAULT_ATTACHED_PAPERS;
        if (!string.IsNullOrWhiteSpace(configuredPapers) && !AttachedPapers.TryParseName(configuredPapers, out attachedPapers))
            attachedPapers = AttachedPapers.OFF;

        return attachedPapers is AttachedPapers.ON;
    }

    /// <summary>
    /// Adds the shared fields to the settings of a tool.
    /// </summary>
    /// <param name="builder">The settings of the tool, as far as they are built.</param>
    public ToolSettingsSchemaBuilder AddSettings(ToolSettingsSchemaBuilder builder)
    {
        builder
            .Optional(MAX_RESULTS_SETTING)
            .OptionalChoice(ATTACH_PAPERS_SETTING, ToolSettingsOptionSources.ATTACHED_PAPERS);

        foreach (var database in this.databases)
        {
            builder
                .InGroup(database.SettingsGroup)
                .OptionalChoice(GetUseSetting(database), ToolSettingsOptionSources.SCHOLARLY_DATABASE_USE)
                .InGroup(string.Empty);
        }

        return builder;
    }

    /// <summary>
    /// The heading of a group of the settings, or an empty text for the fields which belong to no database.
    /// </summary>
    public string GetGroupLabel(string groupKey) => this.FindByGroup(groupKey)?.Name ?? groupKey;

    /// <summary>
    /// The links below the heading of a group of the settings.
    /// </summary>
    public IReadOnlyList<ToolSettingsGroupLink> GetGroupLinks(string groupKey) => this.FindByGroup(groupKey)?.GetLinks() ?? [];

    /// <summary>
    /// The label of a field.
    /// </summary>
    public string GetLabel(string fieldName) => fieldName switch
    {
        MAX_RESULTS_SETTING => TB("Maximum Results"),
        ATTACH_PAPERS_SETTING => TB("Attach Papers to the Chat"),
        _ => this.FindByUseSetting(fieldName) is { } database ? string.Format(TB("Use of {0}"), database.Name) : fieldName,
    };

    /// <summary>
    /// The description of a field.
    /// </summary>
    public string GetDescription(string fieldName) => fieldName switch
    {
        MAX_RESULTS_SETTING => string.Format(TB("(Optional) How many publications a search returns at most, up to {0}. More publications give the AI more to choose from, but take up more of the context window."), MAX_RESULTS.ToString("N0", I18N.I.Culture)),
        ATTACH_PAPERS_SETTING => TA("(Optional) Whether AI Studio attaches a paper the AI read to your message in full, as if you had attached the file yourself. You can then ask follow-up questions about it without the paper being loaded again, but it takes up a part of the context window with every message. AI Studio does so only in a chat, and only when it knows the context window of the model and the whole text fits it, up to the share at which AI Studio asks before sending. Otherwise, the AI reads the paper part by part, for the current answer only. The chat keeps a copy of each attached paper in its folder. By default, AI Studio attaches no papers."),
        _ => this.FindByUseSetting(fieldName)?.GetDescription() ?? string.Empty,
    };

    /// <summary>
    /// The value which applies while a field is empty.
    /// </summary>
    public string? GetDefaultValue(string fieldName) => fieldName switch
    {
        MAX_RESULTS_SETTING => DEFAULT_MAX_RESULTS.ToString(CultureInfo.InvariantCulture),
        ATTACH_PAPERS_SETTING => DEFAULT_ATTACHED_PAPERS.ToString(),
        _ => this.FindByUseSetting(fieldName) is null ? null : DEFAULT_USE.ToString(),
    };

    /// <summary>
    /// Checks the shared fields.
    /// </summary>
    /// <returns>Why the tools cannot run, or null when they can.</returns>
    public ToolConfigurationState? Validate(IReadOnlyDictionary<string, string> settingsValues)
    {
        // The dropdowns offer only valid values, but one from an organization's configuration may be misspelled:
        var unknownOptionMessage = TA("The setting '{0}' holds the value '{1}', which is not one of the available options. Please choose one of the offered values.");
        foreach (var database in this.databases)
        {
            if (!ToolSettingsValueParser.TryValidateOptionValue(settingsValues, GetUseSetting(database), ToolSettingsOptionSources.SCHOLARLY_DATABASE_USE, unknownOptionMessage, out var useError))
                return new ToolConfigurationState { IsConfigured = false, Message = useError };
        }

        if (!ToolSettingsValueParser.TryValidateOptionValue(settingsValues, ATTACH_PAPERS_SETTING, ToolSettingsOptionSources.ATTACHED_PAPERS, unknownOptionMessage, out var attachedPapersError))
            return new ToolConfigurationState { IsConfigured = false, Message = attachedPapersError };

        if (this.databases.All(database => !IsEnabled(database, settingsValues)))
            return new ToolConfigurationState { IsConfigured = false, Message = TA("All databases of scientific literature are switched off. Please switch on at least one of them.") };

        if (!ToolSettingsValueParser.TryReadBoundedOptionalPositiveInt(settingsValues, MAX_RESULTS_SETTING, MAX_RESULTS, TB("The setting '{0}' must be a positive integer."), TB("The setting '{0}' must be less than or equal to {1}."), out _, out var maxResultsError))
            return new ToolConfigurationState { IsConfigured = false, Message = maxResultsError };

        return null;
    }

    /// <summary>
    /// Whether the tools may ask a database.
    /// </summary>
    /// <remarks>
    /// A value which nobody knows switches the database off, since whoever wrote it may have meant just that. Validate says
    /// what is wrong with it.
    /// </remarks>
    /// <param name="database">The database.</param>
    /// <param name="settingsValues">The settings of the tools.</param>
    public static bool IsEnabled(IScholarlyBackend database, IReadOnlyDictionary<string, string> settingsValues)
    {
        var configuredUse = settingsValues.GetValueOrDefault(GetUseSetting(database));
        var use = DEFAULT_USE;
        if (!string.IsNullOrWhiteSpace(configuredUse) && !ScholarlyDatabaseUse.TryParseName(configuredUse, out use))
            use = ScholarlyDatabaseUse.OFF;

        return use is ScholarlyDatabaseUse.ON;
    }

    private static string GetUseSetting(IScholarlyBackend database) => $"{database.SettingsGroup}{USE_SETTING_SUFFIX}";

    private IScholarlyBackend? FindByGroup(string groupKey) => this.databases.FirstOrDefault(database => string.Equals(database.SettingsGroup, groupKey, StringComparison.Ordinal));

    private IScholarlyBackend? FindByUseSetting(string fieldName) => this.databases.FirstOrDefault(database => string.Equals(GetUseSetting(database), fieldName, StringComparison.Ordinal));
}