using System.Text.RegularExpressions;

using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Plays a database which hands out a single paper, in its second version.
/// </summary>
/// <param name="folder">Where the paper goes when it is loaded, as a download goes into the temporary folder.</param>
internal sealed partial class FakePaperProvider(string folder) : IPaperProvider
{
    public static readonly Publication PAPER = new()
    {
        Id = "paperbase:42v2",
        Address = "https://paperbase.example.org/abs/42v2",
        Title = "Active Retrieval Augmented Generation",
        Authors = ["Zhengbao Jiang", "Łukasz Müller", "山中伸弥"],
        Year = 2023,
        IsPreprint = true,
        Abstract = "Despite the remarkable ability of large language models, they often hallucinate.",
    };

    /// <summary>
    /// What the database says about its paper.
    /// </summary>
    public Publication Paper { get; init; } = PAPER;

    /// <summary>
    /// The text of the paper.
    /// </summary>
    public string Text { get; set; } = "The full text.";

    public string FileExtension { get; set; } = ".md";

    public string? License { get; init; }

    /// <summary>
    /// Why the database hands out no full text, or null when it does.
    /// </summary>
    public FullTextMissingReason? MissingBecause { get; set; }

    /// <summary>
    /// Ends once a load may go on.
    /// </summary>
    public Task MayLoad { get; init; } = Task.CompletedTask;

    /// <summary>
    /// How often somebody asked what the database says about a paper.
    /// </summary>
    public int PublicationRequests { get; private set; }

    /// <summary>
    /// How often somebody loaded a text.
    /// </summary>
    public int FullTextRequests { get; private set; }

    public string Name => "PaperBase";

    public string SettingsGroup => "paperbase";

    public string GetDescription() => "A database for tests.";

    public IReadOnlyList<ToolSettingsGroupLink> GetLinks() => [];

    public PaperReference? FindReference(string text)
    {
        if (PaperRegex().Match(text) is not { Success: true } match)
            return null;

        var version = match.Groups["version"].Value;
        var number = match.Groups["number"].Value;
        var address = $"https://paperbase.example.org/abs/{number}{version}";
        return new(this, $"paperbase:{number}{version}", version.Length > 0, address, [new Uri(address)]);
    }

    public Task<Publication?> FindPublicationAsync(PaperReference reference, Action<ToolProgress> reportProgress, CancellationToken token)
    {
        this.PublicationRequests++;
        return Task.FromResult(this.Paper.Id.StartsWith(reference.Id, StringComparison.Ordinal) ? this.Paper : null);
    }

    public async Task<PaperFullText> LoadFullTextAsync(Publication publication, WebDocumentSettings documents, Action<ToolProgress> reportProgress, CancellationToken token)
    {
        this.FullTextRequests++;
        await this.MayLoad.WaitAsync(token);
        if (this.MissingBecause is { } reason)
            return PaperFullText.Missing(reason);

        var filePath = Path.Combine(folder, $"{Guid.NewGuid():N}{this.FileExtension}");
        await File.WriteAllTextAsync(filePath, this.Text, token);
        return PaperFullText.Of(filePath, this.FileExtension, this.License);
    }

    [GeneratedRegex(@"\A(?:paperbase:|https://paperbase\.example\.org/abs/)(?<number>[0-9]+)(?<version>v[0-9]+)?\z")]
    private static partial Regex PaperRegex();
}