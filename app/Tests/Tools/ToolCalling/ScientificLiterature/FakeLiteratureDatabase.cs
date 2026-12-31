using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Plays a database of scientific literature, so that no test asks a real one.
/// </summary>
/// <param name="publications">What every search finds.</param>
internal sealed class FakeLiteratureDatabase(params IReadOnlyList<Publication> publications) : IPublicationSearch
{
    private readonly List<PublicationQuery> queries = [];

    /// <summary>
    /// The queries the database got, in order.
    /// </summary>
    public IReadOnlyList<PublicationQuery> Queries => this.queries;

    /// <summary>
    /// How many publications the database says there are, or null for as many as it returns.
    /// </summary>
    public int? TotalCount { get; init; }

    public string Name => "PaperBase";

    public string SettingsGroup => "paperbase";

    public string GetDescription() => "A database for tests.";

    public IReadOnlyList<ToolSettingsGroupLink> GetLinks() => [new("Terms", "https://paperbase.example.org/terms")];

    public Task<ToolBackendTestResult> TestAsync(IReadOnlyDictionary<string, string> settingsValues, Action<ToolProgress> reportProgress, CancellationToken token) => throw new AssertionException("Nobody asked for a test.");

    public Task<PublicationSearchResult> SearchAsync(PublicationQuery query, Action<ToolProgress> reportProgress, CancellationToken token)
    {
        this.queries.Add(query);
        return Task.FromResult(new PublicationSearchResult(publications, this.TotalCount ?? publications.Count));
    }
}