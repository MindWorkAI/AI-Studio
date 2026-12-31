using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Reads a loaded paper into the result of a tool: a part of its text, or where some phrases stand in it.
/// </summary>
/// <remarks>
/// Every result starts with what the database says about the paper, so that the model can cite it whichever part it reads.
/// The paper is untrusted: its details pass PublicationFilter, and the runtime filters its text and its headings.
/// </remarks>
/// <param name="rustService">Reads the file of the paper.</param>
/// <param name="contextWindowRoom">Measures how much fits into the context window of the model.</param>
/// <param name="guardService">Filters the details of the paper, and reports what the filter removed.</param>
/// <param name="logger">The logger of the tool.</param>
internal sealed class PaperReading(RustService rustService, ContextWindowRoom contextWindowRoom, PromptInjectionGuardService guardService, ILogger logger)
{
    /// <summary>
    /// How many characters of a paper a call returns at most, as Read File does by default. A usual paper takes one or two calls.
    /// </summary>
    internal const int MAX_CHARACTERS = 50_000;

    /// <summary>
    /// How many characters come along with the outline when a call names no part of the paper.
    /// </summary>
    /// <remarks>
    /// Whoever works with many papers needs a section or two of each, and only the outline tells the model which ones. The
    /// beginning usually holds the introduction already, and the first pages of a PDF file, which often has no outline.
    /// </remarks>
    internal const int OPENING_CHARACTERS = 10_000;

    /// <summary>
    /// The room below which a part comes without the outline, which would take the place of the text.
    /// </summary>
    internal const int LEAST_ROOM_FOR_OUTLINE_TOKENS = 4_000;

    /// <summary>
    /// The field which tells in which form the model reads the paper. Without it, a model claims to have read the PDF file.
    /// </summary>
    internal const string FORM_FIELD = "text_from";

    /// <summary>
    /// How many headings of a paper the sections of its passages are taken from.
    /// </summary>
    private const int MAX_OUTLINE_ENTRIES = 1_000;

    private readonly FilePartReader reader = new(rustService, contextWindowRoom, logger);
    private readonly FilePhraseSearcher searcher = new(rustService, contextWindowRoom, logger);

    /// <summary>
    /// Reads what the model asked for.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="request">What to read.</param>
    /// <param name="paper">The paper, see PaperLibrary.</param>
    /// <param name="room">The room left in the context window.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The result of the tool, or null when too little of it fits into the room.</returns>
    /// <exception cref="ArgumentException">The paper has no such part.</exception>
    /// <exception cref="FileUnreadableException">The file of the paper cannot be read.</exception>
    public async Task<ToolExecutionResult?> ReadAsync(ToolExecutionContext context, ReadPaperRequest request, LoadedPaper paper, MeasuredRoom room, CancellationToken token)
    {
        await using var reportingScope = guardService.BeginAction(within: context.PromptInjectionScope);
        var publication = (await PublicationFilter.FilterAsync(guardService, [paper.Publication], reportingScope))[0];
        var source = publication.ToSource();
        var databaseName = request.Paper.Provider.Name;
        var result = paper.FilePath is { } filePath
            ? await this.ReadTextAsync(context, request, paper, filePath, publication, source, room, reportingScope, token)
            : DescribeAbstract(publication, source, databaseName, paper.MissingBecause);

        if (paper.MayBeOutdated && result?.JsonContent is JsonObject description)
            AddIssue(description, $"{databaseName} could not be asked which version of this paper is the latest one, so this is the latest of those which AI Studio loaded before. There may be a newer one.");

        return result;
    }

    /// <summary>
    /// Reads the text of a paper, or searches it.
    /// </summary>
    private async Task<ToolExecutionResult?> ReadTextAsync(ToolExecutionContext context, ReadPaperRequest request, LoadedPaper paper, string filePath, FilteredPublication publication, Source source, MeasuredRoom room, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        var isMarkdown = PaperLibrary.IsMarkdown(filePath);
        var file = new FileToRead(filePath, PromptInjectionSource.WebContent(publication.Publication.Address), isMarkdown ? "markdown" : null) { IsProse = isMarkdown };
        var outline = await this.ReadOutlineAsync(file, reportingScope, token);

        // Whoever reads the paper needs no abstract next to it:
        var description = PublicationJson.Describe(publication with { Publication = publication.Publication with { Abstract = string.Empty } }, request.Paper.Provider.Name);

        // The numbers of the pages count only in the document, so whoever reads on names the document:
        var nextId = isMarkdown ? publication.Publication.Id : request.Paper.Provider.GetDocumentAddress(publication.Publication.Id);
        var form = DescribeForm(filePath, request.Paper.WantsDocument);
        if (form is not null)
            description[FORM_FIELD] = form;

        description["license"] = paper.License ?? $"Not known here; the page {publication.Publication.Address} names it.";

        return request.Phrases.Count > 0
            ? await this.SearchAsync(context, request, file, outline, description, source, nextId, room, reportingScope, token)
            : await this.ReadPartAsync(context, request, file, outline, description, source, nextId, room, reportingScope, token);
    }

    /// <summary>
    /// Tells the model in which form it reads a paper.
    /// </summary>
    /// <param name="filePath">The file with the text.</param>
    /// <param name="wantsDocument">Whether the PDF file was wanted, see PaperReference.WantsDocument.</param>
    /// <returns>The form, or null when the type of the file says nothing about it.</returns>
    private static string? DescribeForm(string filePath, bool wantsDocument) => PaperLibrary.FormOf(filePath) switch
    {
        PaperForm.WEB_VERSION when wantsDocument => "the web version of the paper, since its PDF file is not available to AI Studio",
        PaperForm.WEB_VERSION => "the web version of the paper, not its PDF file",
        PaperForm.PDF_FILE => "the PDF file of the paper",

        _ => null,
    };

    private async Task<ToolExecutionResult?> ReadPartAsync(ToolExecutionContext context, ReadPaperRequest request, FileToRead file, PaperOutline outline, JsonObject description, Source source, string nextId, MeasuredRoom room, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        if (request.StartsAtTheBeginning && room.Tokens is null or >= LEAST_ROOM_FOR_OUTLINE_TOKENS)
            outline.AddTo(description);

        // The reader counts the text only, so what stands in front of it leaves the room first:
        if (room.Tokens is { } tokens && await contextWindowRoom.CountAsync(context, description.ToJsonString(), token) is { } usedTokens)
            room = MeasuredRoom.Of(Math.Max(tokens - usedTokens, 0));

        var part = await this.reader.ReadAsync(context, file, request.Part, request.NamesNoPart ? OPENING_CHARACTERS : MAX_CHARACTERS, room, reportingScope, token);
        if (part is null)
            return null;

        FilePartJson.AddPart(description, part, NextArguments(nextId));
        return new ToolExecutionResult
        {
            JsonContent = description,
            Sources = [source],
            Passages = [..part.Sections.Select(section => PassageOf(source, file, part.Facts, outline, section.Range, section.Text))],
        };
    }

    private async Task<ToolExecutionResult?> SearchAsync(ToolExecutionContext context, ReadPaperRequest request, FileToRead file, PaperOutline outline, JsonObject description, Source source, string nextId, MeasuredRoom room, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        var found = await this.searcher.SearchAsync(context, file, request.Phrases, request.Part, room, Describe, reportingScope, token);
        return found is null ? null : new ToolExecutionResult
        {
            JsonContent = Describe(found),
            Sources = [source],
            Passages = [..found.Hits.Select(hit => PassageOf(source, file, found.Facts, outline, RangeOf(hit), hit.Excerpt))],
        };

        JsonObject Describe(FoundPhrases result)
        {
            var resultDescription = description.DeepClone().AsObject();
            FilePartJson.AddHits(resultDescription, result, request.Phrases, NextArguments(nextId));
            if (!result.Facts.IsProse)
                return resultDescription;

            // The user does not know the lines of the text, so the model names the section to them:
            var describedHits = resultDescription["hits"]!.AsArray();
            for (var index = 0; index < result.Hits.Count; index++)
            {
                if (RangeOf(result.Hits[index]) is { } range && outline.SectionOf(range) is { } section)
                    describedHits[index]!["section"] = section;
            }

            return resultDescription;
        }
    }

    /// <summary>
    /// Describes a paper whose full text cannot be read, by its abstract.
    /// </summary>
    private static ToolExecutionResult DescribeAbstract(FilteredPublication publication, Source source, string databaseName, FullTextMissingReason? reason)
    {
        var why = reason switch
        {
            FullTextMissingReason.DOCUMENTS_SWITCHED_OFF => $"{databaseName} has it only as a PDF file, and the settings of AI Studio allow reading no documents",
            FullTextMissingReason.TOO_LARGE => "its PDF file is larger than the settings of AI Studio allow",

            _ => $"{databaseName} offers none for this version of the paper",
        };

        var description = PublicationJson.Describe(publication, databaseName);
        description["full_text"] = false;
        description["issues"] = new JsonArray(JsonValue.Create($"The full text is not available: {why}. Only the abstract is."));

        var paper = publication.Publication;
        return new ToolExecutionResult
        {
            JsonContent = description,
            Sources = [source],
            Passages = paper.Abstract.Length > 0 ? [source.ToPaperPassage(paper.Abstract)] : [],
        };
    }

    /// <summary>
    /// Reads the headings of the paper. One without any can be read all the same, and so can one whose headings cannot.
    /// </summary>
    private async Task<PaperOutline> ReadOutlineAsync(FileToRead file, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        var outline = await rustService.ReadFileOutlineAsync(file.Path, 0, MAX_OUTLINE_ENTRIES, reportingScope, file.ReportAs, token);
        token.ThrowIfCancellationRequested();
        return outline is { IsSuccess: true, Outline: { } response } ? new(response.Entries, response.ParsedUnit, response.HasMore) : PaperOutline.NONE;
    }

    /// <summary>
    /// The passage which the user reads below the answer, with the form of the paper: with its pages, or with its section where the text has no pages.
    /// </summary>
    private static SourcePassage PassageOf(Source source, FileToRead file, FileFacts facts, PaperOutline outline, FilePartRange? range, string text)
    {
        var passage = source.ToPaperPassage(text, PaperLibrary.FormOf(file.Path));
        if (range is null || !facts.IsProse)
            return passage.At(facts, range);

        // The lines alone would tell the user nothing, see SourcePassage.Section:
        return outline.SectionOf(range) is { } section ? passage.At(facts, range) with { Section = section } : passage;
    }

    private static FilePartRange? RangeOf(FilePhraseHit hit) => hit.Unit is { } unit ? new FilePartRange(hit.Sheet, unit, unit) : null;

    private static void AddIssue(JsonObject description, string issue)
    {
        if (description["issues"] is JsonArray issues)
            issues.Add(JsonValue.Create(issue));
        else
            description["issues"] = new JsonArray(JsonValue.Create(issue));
    }

    private static JsonObject NextArguments(string id) => new() { [ReadPaperArguments.ID_ARGUMENT] = id };
}