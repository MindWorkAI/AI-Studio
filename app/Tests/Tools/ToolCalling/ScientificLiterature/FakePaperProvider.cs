using System.Globalization;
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
    public Publication Paper { get; set; } = PAPER;

    /// <summary>
    /// The text of the paper.
    /// </summary>
    public string Text { get; set; } = "The full text.";

    public string FileExtension { get; set; } = ".md";

    /// <summary>
    /// The text of the PDF file for whoever wants that, or null when it cannot be read.
    /// </summary>
    public string? DocumentText { get; set; }

    public string? License { get; init; }

    /// <summary>
    /// Why the database hands out no full text, or null when it does.
    /// </summary>
    public FullTextMissingReason? MissingBecause { get; set; }

    /// <summary>
    /// Why the database answers no request, or null when it does.
    /// </summary>
    public ScholarlyDatabaseFailure? Failure { get; set; }

    /// <summary>
    /// Why the database hands out no text although it answers about the paper, or null when it does.
    /// </summary>
    public ScholarlyDatabaseFailure? FullTextFailure { get; set; }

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

    public Task<ToolBackendTestResult> TestAsync(IReadOnlyDictionary<string, string> settingsValues, Action<ToolProgress> reportProgress, CancellationToken token) => throw new AssertionException("Nobody asked for a test.");

    public PaperReference? FindReference(string text)
    {
        if (PaperRegex().Match(text) is not { Success: true } match)
            return null;

        var version = match.Groups["version"].Value;
        var number = match.Groups["number"].Value;
        var address = $"https://paperbase.example.org/abs/{number}{version}";
        var wantsDocument = match.Groups["form"].Value is "pdf";
        return new(this, $"paperbase:{number}{version}", $"paperbase:{number}", version.Length > 0 ? int.Parse(version[1..], CultureInfo.InvariantCulture) : null, address, [new Uri(address)], wantsDocument);
    }

    public string GetDocumentAddress(string id) => $"https://paperbase.example.org/pdf/{id["paperbase:".Length..]}";

    public Task<Publication?> FindPublicationAsync(PaperReference reference, Action<ToolProgress> reportProgress, CancellationToken token)
    {
        this.PublicationRequests++;
        this.ThrowOn(this.Failure);
        return Task.FromResult(this.Paper.Id.StartsWith(reference.Id, StringComparison.Ordinal) ? this.Paper : null);
    }

    public async Task<PaperFullText> LoadFullTextAsync(Publication publication, bool wantsDocument, WebDocumentSettings documents, Action<ToolProgress> reportProgress, CancellationToken token)
    {
        this.FullTextRequests++;
        await this.MayLoad.WaitAsync(token);
        this.ThrowOn(this.Failure ?? this.FullTextFailure);
        if (this.MissingBecause is { } reason)
            return PaperFullText.Missing(reason);

        var document = wantsDocument ? this.DocumentText : null;
        var fileExtension = document is null ? this.FileExtension : ".pdf";
        var filePath = Path.Combine(folder, $"{Guid.NewGuid():N}{fileExtension}");
        await File.WriteAllTextAsync(filePath, document ?? this.Text, token);
        return PaperFullText.Of(filePath, fileExtension, this.License);
    }

    private void ThrowOn(ScholarlyDatabaseFailure? failure)
    {
        if (failure is { } reason)
            throw new ScholarlyDatabaseException(reason, this.Name);
    }

    // The loopback address stands for a paper which another tool may only be about to load: it is refused without any request.
    [GeneratedRegex(@"\A(?:paperbase:|(?:https://paperbase\.example\.org|http://127\.0\.0\.1)/(?<form>abs|pdf)/)(?<number>[0-9]+)(?<version>v[0-9]+)?\z")]
    private static partial Regex PaperRegex();
}