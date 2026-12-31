using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Searches databases of scientific literature for publications.
/// </summary>
/// <remarks>
/// Models know many papers and make up others which sound just as real. The tool gives them a database to look into
/// instead, and every publication found becomes a source of the answer, so that the user can check it.<br/><br/>
///
/// The words of the search reach a third party, as those of a web search do. A chat which holds internal content therefore
/// offers the tool only as far as its restriction allows, see ToolSelectionRules.IsOutboundDataAllowed.
/// </remarks>
/// <param name="databases">The databases and the settings of the tools.</param>
/// <param name="settingsManager">Tells whether the preview feature is switched on.</param>
/// <param name="guardService">Filters what the databases return.</param>
/// <param name="logger">The logger.</param>
internal sealed class SearchLiteratureTool(ScholarlyDatabases databases, SettingsManager settingsManager, PromptInjectionGuardService guardService, ILogger<SearchLiteratureTool> logger) : IToolImplementation, IToolBackendHost
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(SearchLiteratureTool).Namespace, nameof(SearchLiteratureTool));

    /// <summary>
    /// When to use the tool, which the model has to know even before it loaded the tool.
    /// </summary>
    private const string USAGE_RULE = "Whenever an answer is to name scientific publications or to rest on them, find them with `search_literature` instead of naming them from memory.";

    public string ImplementationKey => ToolSelectionRules.SEARCH_LITERATURE_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.SEARCH_LITERATURE_TOOL_ID,
        ImplementationKey = ToolSelectionRules.SEARCH_LITERATURE_TOOL_ID,

        // No minimum confidence of its own: the collection states it, see ScientificLiteratureToolCollection.
        SettingsOwnerId = ScholarlyDatabases.OWNER_ID,
        SettingsSchema = databases.AddSettings(ToolSettingsSchemaBuilder.Create()).Build(),
        RuleBeforeLoading = USAGE_RULE,
        SystemPromptInstructions = $"""
                                    {USAGE_RULE}
                                    - Every word of the query has to occur in a publication, so start with two to four words, and use fewer or other ones when little is found.
                                    - Search several times with different words before you say that there is nothing about a topic.
                                    """,
        Function = new()
        {
            Name = ToolSelectionRules.SEARCH_LITERATURE_TOOL_ID,
            DescriptionForLLM = "Search databases of scientific literature for papers and other publications, by words, author, and years. Returns for each publication its ID, title, authors, year, web address, and abstract, and tells how many there are in all.",
            Parameters = LiteratureSearchArguments.BuildSchema(),
        },
    };

    public string Icon => AppIcons.SEARCH_LITERATURE;

    public bool IsAvailable => PreviewFeatures.PRE_SCIENTIFIC_LITERATURE_2027.IsEnabled(settingsManager);

    // Whoever uploads a paper writes its title and its abstract:
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_TOOL;

    public ToolOutboundData OutboundData => ToolOutboundData.THIRD_PARTY_QUERIES;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Search Literature");

    public string GetDescription() => TB("Searches databases of scientific literature, such as arXiv, for papers and other publications.");

    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => databases.GetLabel(fieldName);

    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => databases.GetDescription(fieldName);

    public string? GetSettingsFieldDefaultValue(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => databases.GetDefaultValue(fieldName);

    public string GetSettingsGroupLabel(string groupKey) => databases.GetGroupLabel(groupKey);

    public IReadOnlyList<ToolSettingsGroupLink> GetSettingsGroupLinks(string groupKey) => databases.GetGroupLinks(groupKey);

    public ToolBackend? FindBackend(string groupKey) => databases.FindBackend(groupKey);

    // Read Paper shares these settings, so only this tool says what there is to know about them:
    public IReadOnlyList<string> GetSettingsWarnings(IReadOnlyDictionary<string, string> settingsValues) => databases.GetWarnings(settingsValues);

    public Task<ToolConfigurationState?> ValidateConfigurationAsync(ToolDefinition definition, IReadOnlyDictionary<string, string> settingsValues, CancellationToken token = default) => Task.FromResult(databases.Validate(settingsValues));

    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        var query = LiteratureSearchArguments.Read(arguments, ScholarlyDatabases.ReadMaxResults(context.SettingsValues));
        var database = this.FindDatabase(context.SettingsValues);

        List<ToolCallSentence> sentences =
        [
            new(TB("The AI wants to search {0} for scientific literature with the query '{1}'."), [ToolCallValue.Of(database.Name), ToolCallValue.Of(LiteratureSearchArguments.ReadQueryText(arguments))]),
        ];

        if (query.Author is not null)
            sentences.Add(new(TB("The search looks for publications of the author '{0}'."), [ToolCallValue.Of(query.Author)]));

        if (DescribePeriod(query) is { } periodSentence)
            sentences.Add(periodSentence);

        if (query.Sort is PublicationSort.NEWEST)
            sentences.Add(new(TB("The newest publications come first.")));

        if (query.Page > 1)
            sentences.Add(new(TB("The AI asks for page {0} of the search results."), [ToolCallValue.Of(query.Page)]));

        return ValueTask.FromResult<ToolCallDescription?>(new ToolCallDescription(sentences));
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var query = LiteratureSearchArguments.Read(arguments, ScholarlyDatabases.ReadMaxResults(context.SettingsValues));
        var database = this.FindDatabase(context.SettingsValues);

        // The words of a search can tell a lot about the user, so the log gets only their number:
        logger.LogInformation("Starting a search for scientific literature. ToolCallId={ToolCallId}, Database={Database}, TermCount={TermCount}, HasAuthor={HasAuthor}, FromYear={FromYear}, ToYear={ToYear}, Sort={Sort}, Page={Page}", context.ToolCallId, database.Name, query.Terms.Count, query.Author is not null, query.FromYear, query.ToYear, query.Sort, query.Page);

        var searchResult = await database.SearchAsync(query, context.ReportProgress, token);
        var publications = await PublicationFilter.FilterAsync(guardService, searchResult.Publications, context.PromptInjectionScope);
        logger.LogInformation("Completed a search for scientific literature. ToolCallId={ToolCallId}, Database={Database}, ResultCount={ResultCount}, TotalCount={TotalCount}", context.ToolCallId, database.Name, publications.Count, searchResult.TotalCount);

        var results = new JsonArray();
        var sources = new List<Source>(publications.Count);
        var passages = new List<SourcePassage>(publications.Count);
        foreach (var filteredPublication in publications)
        {
            results.Add(PublicationJson.Describe(filteredPublication, database.Name));

            var publication = filteredPublication.Publication;
            var source = filteredPublication.ToSource();
            sources.Add(source);

            // What the model read of the publication, so that the user can read it under its source:
            if (publication.Abstract.Length > 0)
                passages.Add(source.ToPaperPassage(publication.Abstract));
        }

        var resultObject = new JsonObject
        {
            ["databases"] = new JsonArray(JsonValue.Create(database.Name)),
            ["total_count"] = searchResult.TotalCount,
            ["page"] = query.Page,
            ["result_count"] = publications.Count,
            ["results"] = results,
        };

        if (publications.Count is 0)
            resultObject["diagnostic"] = Diagnose(query, searchResult.TotalCount);

        return new ToolExecutionResult
        {
            JsonContent = resultObject,
            Sources = sources,
            Passages = passages,
        };
    }

    /// <summary>
    /// Tells the model why a search brought nothing, and what may help.
    /// </summary>
    private static string Diagnose(PublicationQuery query, int totalCount)
    {
        if (totalCount > 0)
            return string.Create(CultureInfo.InvariantCulture, $"Page {query.Page} is beyond the last one: the search found {totalCount} publications, and a page holds {query.PageSize}.");

        const string NOTHING_FOUND = "No publication meets all conditions. Fewer or other words may find some.";
        return query.Author is null
            ? NOTHING_FOUND
            : $"{NOTHING_FOUND} The database may also know the author under another form of the name, such as with initials: the surname alone finds every form.";
    }

    /// <summary>
    /// Says in which years the publications of the search appeared.
    /// </summary>
    private static ToolCallSentence? DescribePeriod(PublicationQuery query) => (query.FromYear, query.ToYear) switch
    {
        (null, null) => null,
        ({ } fromYear, null) => new(TB("The publications should be from the year {0} or later."), [YearOf(fromYear)]),
        (null, { } toYear) => new(TB("The publications should be from the year {0} or earlier."), [YearOf(toYear)]),
        ({ } fromYear, { } toYear) when fromYear == toYear => new(TB("The publications should be from the year {0}."), [YearOf(fromYear)]),
        ({ } fromYear, { } toYear) => new(TB("The publications should be from the years {0} to {1}."), [YearOf(fromYear), YearOf(toYear)]),
    };

    // A year is no quantity, so it gets no separator for the thousands:
    private static ToolCallValue YearOf(int year) => ToolCallValue.Of(year.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// The database to ask.
    /// </summary>
    /// <remarks>
    /// The settings are checked before the tool is offered, but they may change until the call runs.
    /// </remarks>
    private IPublicationSearch FindDatabase(IReadOnlyDictionary<string, string> settingsValues) => databases.FindSearch(settingsValues) ?? throw new ToolExecutionBlockedException(TB("All databases of scientific literature are switched off."));
}