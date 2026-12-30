using AIStudio.Tools.CalculationResults;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.CalculationResults;

/// <summary>
/// A place for calculation results without a chat, for the tests of the tools which store and read them.
/// </summary>
internal sealed class TemporaryResultPlace : ICalculationResultPlace, IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("calculation-results-").FullName;

    public TemporaryResultPlace() => this.Store = new(this, NullLogger.Instance);

    /// <summary>
    /// The store of this place.
    /// </summary>
    public CalculationResultStore Store { get; }

    /// <summary>
    /// The results of the conversation. A test adds what a tool stored, as the loop of the tool calls does.
    /// </summary>
    public List<StoredCalculationResult> Results { get; } = [];

    /// <inheritdoc />
    public string DirectoryForNewResults => this.directory;

    /// <inheritdoc />
    public IReadOnlyList<string> Directories => [this.directory];

    /// <inheritdoc />
    public ulong LastNumber { get; set; }

    /// <inheritdoc />
    public IReadOnlyList<StoredCalculationResult> FindResults() => this.Results;

    /// <summary>
    /// The path of the file of a result, whether it exists or not.
    /// </summary>
    /// <param name="id">The ID of the result.</param>
    public string PathOf(string id) => Path.Join(this.directory, $"{id}.json");

    /// <summary>
    /// Stores a result, so that the conversation knows it.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>Its reference.</returns>
    public async Task<StoredCalculationResult> AddAsync(NewCalculationResult result)
    {
        var stored = (await this.Store.StoreAsync(result, CancellationToken.None)).Result;
        Assert.That(stored, Is.Not.Null, "The result has to be stored before a test can work with it.");
        this.Results.Add(stored!);
        return stored!;
    }

    public void Dispose()
    {
        if (Directory.Exists(this.directory))
            Directory.Delete(this.directory, true);
    }
}