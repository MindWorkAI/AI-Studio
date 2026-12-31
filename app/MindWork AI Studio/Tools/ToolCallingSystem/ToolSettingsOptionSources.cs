using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// Lists of settings options the app already knows, so a tool definition can point at one
/// instead of spelling it out.
/// </summary>
/// <remarks>
/// A tool setting may declare a fixed list of values through its enum field. That works for a
/// handful of values, but not for lists the app maintains elsewhere: repeating every language in
/// every tool definition would mean the list exists twice and drifts apart. It also leaves the
/// user with raw values in the dropdown, because a plain enum entry carries no readable name.
/// An option source solves both — the values come from one place in the code, together with the
/// translated names.
/// </remarks>
public static class ToolSettingsOptionSources
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolSettingsOptionSources).Namespace, nameof(ToolSettingsOptionSources));

    /// <summary>
    /// The languages a search or translation setting can be set to, as IETF language tags.
    /// </summary>
    public const string COMMON_LANGUAGES = "common_languages";

    /// <summary>
    /// The safe search policies of a search engine.
    /// </summary>
    public const string SAFE_SEARCH = "safe_search";

    /// <summary>
    /// The value asking a search engine not to restrict results to one language.
    /// </summary>
    /// <remarks>
    /// This is SearXNG's own wording for it, and the reason the language list here is not simply
    /// the common languages: those offer "do not change" and "other", which a search engine
    /// cannot act on.<br/><br/>
    /// A search backend whose service words it differently, or which cannot search without a
    /// language at all, recognizes the value by this constant and says in its result what it
    /// did instead.
    /// </remarks>
    public const string ANY_LANGUAGE = "all";

    /// <summary>
    /// The search services the web search tool can be pointed at.
    /// </summary>
    /// <remarks>
    /// The values are the names of the backend enum members, which is also how a chosen service
    /// is stored and how an organization's configuration addresses one.
    /// </remarks>
    public const string WEB_SEARCH_BACKENDS = "web_search_backends";

    /// <summary>
    /// The ways the web search tool can use several configured search services.
    /// </summary>
    public const string WEB_SEARCH_BACKEND_STRATEGY = "web_search_backend_strategy";

    /// <summary>
    /// Whether Read Web Page may also open web addresses the AI chose itself.
    /// </summary>
    /// <remarks>
    /// The names say what each value does instead of a bare "Off" and "On", so the dropdown
    /// explains itself without its description.
    /// </remarks>
    public const string FREE_ADDRESS_CHOICE = "free_address_choice";

    /// <summary>
    /// Where a chat may still send data once a tool brought internal content into it.
    /// </summary>
    /// <remarks>
    /// The values are the names of the enum members, which is also how an organization's
    /// configuration addresses a level. The names are the ones the mailbox dialog shows, so the
    /// user meets one wording for the levels wherever they are set.
    /// </remarks>
    public const string OUTBOUND_DATA_RESTRICTION = "outbound_data_restriction";

    /// <summary>
    /// From where Read Web Page reads documents such as PDFs.
    /// </summary>
    public const string DOCUMENT_ACCESS = "document_access";

    /// <summary>
    /// Which documents Read Web Page attaches whole to the question of the chat.
    /// </summary>
    public const string ATTACHED_DOCUMENTS = "attached_documents";

    /// <summary>
    /// Which folders the Files tools reach.
    /// </summary>
    public const string FILE_SEARCH_SCOPE = "file_search_scope";

    /// <summary>
    /// Whether the AI uses a database of scientific literature.
    /// </summary>
    public const string SCHOLARLY_DATABASE_USE = "scholarly_database_use";

    /// <summary>
    /// Whether AI Studio attaches the scientific papers which the AI read to the question of the chat.
    /// </summary>
    public const string ATTACHED_PAPERS = "attached_papers";

    public static bool IsKnown(string optionSource) => optionSource is COMMON_LANGUAGES or SAFE_SEARCH or WEB_SEARCH_BACKENDS or WEB_SEARCH_BACKEND_STRATEGY or FREE_ADDRESS_CHOICE or OUTBOUND_DATA_RESTRICTION or DOCUMENT_ACCESS or ATTACHED_DOCUMENTS or FILE_SEARCH_SCOPE or SCHOLARLY_DATABASE_USE or ATTACHED_PAPERS;

    /// <summary>
    /// Resolves one option source to its current values and names.
    /// </summary>
    /// <remarks>
    /// The names are translated, so this must be called when the dialog renders, not cached.
    /// </remarks>
    public static IReadOnlyList<ToolSettingsOption> Resolve(string optionSource) => optionSource switch
    {
        COMMON_LANGUAGES => BuildLanguageOptions(),
        SAFE_SEARCH =>
        [
            new(nameof(SafeSearchPolicy.OFF), TB("Off")),
            new(nameof(SafeSearchPolicy.MODERATE), TB("Moderate")),
            new(nameof(SafeSearchPolicy.STRICT), TB("Strict")),
        ],

        //
        // Product names, so they come from the backend enum itself rather than from a
        // translation. Adding a search service therefore adds it to this list, and to the
        // dropdown offering it, without a line of code here:
        //
        WEB_SEARCH_BACKENDS => Enum.GetValues<WebSearchBackend>().Select(backend => new ToolSettingsOption(backend.ToString(), backend.Name)).ToList(),
        WEB_SEARCH_BACKEND_STRATEGY =>
        [
            new(nameof(WebSearchBackendStrategy.FAILOVER), TB("One after another, until one answers")),
            new(nameof(WebSearchBackendStrategy.PARALLEL), TB("All of them at once, results combined")),
            new(nameof(WebSearchBackendStrategy.SPECIFIC), TB("Only the preferred one")),
        ],

        FREE_ADDRESS_CHOICE =>
        [
            new(nameof(FreeAddressChoice.OFF), TB("Off: only web addresses from the chat or tools")),
            new(nameof(FreeAddressChoice.ON), TB("On: the AI may also choose web addresses itself")),
        ],

        OUTBOUND_DATA_RESTRICTION => Enum.GetValues<OutboundDataRestriction>().Select(restriction => new ToolSettingsOption(restriction.ToString(), restriction.Name)).ToList(),

        // The names of the outbound data restriction, whose levels these follow, see DocumentAccess:
        DOCUMENT_ACCESS =>
        [
            new(nameof(DocumentAccess.OFF), TB("Off: only web pages and text formats")),
            new(nameof(DocumentAccess.ONLY_CONFIGURED_SERVICES), OutboundDataRestriction.ONLY_CONFIGURED_SERVICES.Name),
            new(nameof(DocumentAccess.ONLY_LINKS_FROM_CHAT), OutboundDataRestriction.ONLY_LINKS_FROM_CHAT.Name),
            new(nameof(DocumentAccess.UNRESTRICTED), OutboundDataRestriction.UNRESTRICTED.Name),
        ],

        ATTACHED_DOCUMENTS =>
        [
            new(nameof(AttachedDocuments.OFF), TB("Off: the AI reads documents for the current answer only")),
            new(nameof(AttachedDocuments.ONLY_PUBLIC_DOCUMENTS), TB("Only documents from public addresses")),
            new(nameof(AttachedDocuments.ALL_DOCUMENTS), TB("All documents, including internal ones")),
        ],

        FILE_SEARCH_SCOPE =>
        [
            new(nameof(FileSearchScope.FIXED_FOLDERS_AND_CHAT_FOLDERS), TB("Fixed folders and the folders chosen in the chat")),
            new(nameof(FileSearchScope.CHAT_FOLDERS_ONLY), TB("Only the folders chosen in the chat")),
        ],

        SCHOLARLY_DATABASE_USE =>
        [
            new(nameof(ScholarlyDatabaseUse.OFF), TB("Off: the AI does not use this database")),
            new(nameof(ScholarlyDatabaseUse.ON), TB("On: the AI uses this database")),
        ],

        ATTACHED_PAPERS =>
        [
            new(nameof(AttachedPapers.OFF), TB("Off: the AI reads papers part by part, for the current answer only")),
            new(nameof(AttachedPapers.ON), TB("On: papers which fit the context window")),
        ],

        _ => [],
    };

    /// <summary>
    /// The values an option source accepts, for validating what was stored.
    /// </summary>
    public static IReadOnlySet<string> GetValues(string optionSource) => Resolve(optionSource)
        .Select(option => option.Value)
        .ToHashSet(StringComparer.Ordinal);

    private static List<ToolSettingsOption> BuildLanguageOptions()
    {
        List<ToolSettingsOption> options = [new(ANY_LANGUAGE, TB("Any language"))];
        foreach (var language in Enum.GetValues<CommonLanguages>())
        {
            //
            // Only languages with a real tag: AS_IS and OTHER exist for the assistants, where the
            // user may keep a text as it is or type a language of their own. A search engine needs
            // a concrete tag, and ANY_LANGUAGE above already covers "no preference".
            //
            var tag = language.IETFTag;
            if (!string.IsNullOrWhiteSpace(tag))
                options.Add(new(tag, language.Name));
        }

        return options;
    }
}