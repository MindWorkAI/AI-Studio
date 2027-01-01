using AIStudio.Tools.AssistantSessions;
using AIStudio.Tools.DocumentSegments;
using AIStudio.Tools.Security;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Assistants;

public abstract partial class DocumentAssistantBase<TSettings>
{
    [Inject]
    private PromptInjectionGuardService PromptInjectionGuard { get; init; } = null!;

    private EditedDocument? editedDocument;
    private SegmentProgress? documentProgress;
    private bool isSavingDocument;

    /// <summary>
    /// Whether the run which just ended changed a document, which the user gets to save right away.
    /// </summary>
    private bool offerSavingDocument;

    private string DocumentProgressText => this.documentProgress is { } progress
        ? string.Format(this.TB("{0} of {1} sections done …"), progress.DoneSegments, progress.TotalSegments)
        : this.TB("Reading the document …");

    /// <summary>
    /// The path of the document the assistant works on; empty while none is chosen.
    /// </summary>
    private protected string DocumentPath { get; set; } = string.Empty;

    #region Overrides of AssistantBase

    protected override async Task OnRunFinishedAsync(AssistantSessionStatus status)
    {
        var offerSaving = this.offerSavingDocument;
        this.offerSavingDocument = false;
        if (offerSaving && status is AssistantSessionStatus.COMPLETED && this.Mode is AssistantContentMode.DOCUMENT)
            await this.SaveEditedDocumentAsync();

        await base.OnRunFinishedAsync(status);
    }

    #endregion

    /// <summary>
    /// Lets the model work on every text of the chosen document; the user saves the new document afterward.
    /// </summary>
    /// <remarks>
    /// The submit action of the assistant calls this while it works on a document.
    /// </remarks>
    protected async Task EditDocumentAsync()
    {
        await this.Form!.ValidateAsync();
        if (!this.InputIsValid || DocumentSegmentFormats.For(this.DocumentPath) is not { } format)
            return;

        var token = this.CancellationTokenSource?.Token ?? CancellationToken.None;
        var sourcePath = this.DocumentPath;
        var request = this.CreateDocumentRequest();

        this.editedDocument = null;
        await this.PublishDocumentProgressAsync(null);

        IReadOnlyList<DocumentSegment> segments;
        try
        {
            segments = await format.ReadAsync(sourcePath, this.Logger, token);
        }
        catch (UnsupportedTextEncodingException e)
        {
            this.Logger.LogWarning("The assistant '{AssistantTitle}' refused the document '{DocumentPath}': {Reason}", this.Title, sourcePath, e.Message);
            var message = string.IsNullOrWhiteSpace(e.DeclaredEncoding)
                ? this.TA("The document is not saved in UTF-8, so its special characters, such as umlauts, would be damaged. Please save it in UTF-8 first, e.g., with a text editor, and try again.")
                : string.Format(this.TA("The document declares the encoding '{0}', but new text can only be written in UTF-8. Please save the document in UTF-8 and change its declared encoding first, e.g., the charset of a web page or the inputenc option in LaTeX."), e.DeclaredEncoding);

            await this.MessageBus.SendError(new(AppIcons.DOCUMENT, message));
            return;
        }
        catch (DocumentTooLargeException e)
        {
            // The field of the document refuses such a file already, so it grew since the user chose it:
            this.Logger.LogWarning("The assistant '{AssistantTitle}' refused the document '{DocumentPath}': {Reason}", this.Title, sourcePath, e.Message);
            await this.MessageBus.SendError(new(AppIcons.DOCUMENT, string.Format(this.TA("The text of the document takes {0} MB, more than the {1} MB which AI Studio can edit for this kind of document with the memory of this computer. Please split it into smaller files and try again."), DocumentMemoryBudget.MegabytesOf(e.TextSize), DocumentMemoryBudget.MegabytesOf(e.MaxTextSize))));
            return;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            this.Logger.LogError(e, "The assistant '{AssistantTitle}' could not read the document '{DocumentPath}'.", this.Title, sourcePath);
            await this.MessageBus.SendError(new(AppIcons.DOCUMENT, this.TA("The document could not be read. Please check that it is a valid file and that it is not locked by another program.")));
            return;
        }

        var segmentsWithWords = segments.Where(segment => segment.HasWords).DistinctBy(segment => segment.Key).ToList();
        if (segmentsWithWords.Count == 0)
        {
            await this.MessageBus.SendWarning(new(AppIcons.DOCUMENT, this.TB("The document contains no text.")));
            return;
        }

        // The texts of the document are content of a file, which the user hears about once, when the whole run is over:
        var removedPassages = new PromptInjectionResults();
        await using var promptInjectionScope = this.PromptInjectionGuard.BeginAction(recordInto: removedPassages);
        var filteredSegments = await FilteredSegments.FilterAsync(segmentsWithWords, PromptInjectionSource.FileContent(sourcePath), this.TB("[AI Studio removed suspicious content here]"), request.ChangesLanguage, this.PromptInjectionGuard, promptInjectionScope);

        var batches = SegmentBatchPlanner.Plan(filteredSegments.ForModel);
        var transformer = new SegmentTransformer(request.Instructions, (batchRequest, requestToken) => this.AskInPrivateThreadAsync(request.SystemPrompt, batchRequest, requestToken), this.Logger);
        var results = filteredSegments.ResultsOf(await transformer.TransformAsync(batches, progress => this.PublishDocumentProgressAsync(progress), token));
        this.Logger.LogInformation("The assistant '{AssistantTitle}' worked on {TransformedCount} sections of '{DocumentPath}' in {BatchCount} batches; {FilteredCount} had nothing left after the prompt injection filter, {FailedCount} failed, and {NoticeCount} got a notice in place of a suspicious passage.", this.Title, results.CountOf(SegmentStatus.TRANSFORMED), sourcePath, batches.Count, results.CountOf(SegmentStatus.FILTERED), results.CountOf(SegmentStatus.FAILED), results.CountWithNotices());

        // The sections done until then are worth keeping, so the user hears why the others stayed as they were:
        if (transformer.ProviderFailure is { } failure)
            await this.MessageBus.SendError(new(AppIcons.PROVIDER_ERROR, failure.UserMessage));

        this.editedDocument = new(sourcePath, results, request.LanguageTag, request.Label, removedPassages.ToRecords());
        await this.OfferSavingOrExplainAsync(results.Outcome);
    }

    /// <summary>
    /// Has the new document saved once the run is over, or tells the user why there is none.
    /// </summary>
    /// <remarks>
    /// The summary below the submit button keeps showing the reason.
    /// </remarks>
    /// <param name="outcome">Whether the model changed the document.</param>
    private async Task OfferSavingOrExplainAsync(SegmentRunOutcome outcome)
    {
        switch (outcome)
        {
            case SegmentRunOutcome.CHANGED:
                this.offerSavingDocument = true;
                break;

            case SegmentRunOutcome.NOTHING_CHANGED:
                await this.MessageBus.SendInfo(new(AppIcons.DOCUMENT, outcome.NoNewDocumentReason));
                break;

            default:
                await this.MessageBus.SendWarning(new(AppIcons.DOCUMENT, outcome.NoNewDocumentReason));
                break;
        }
    }

    private async Task PublishDocumentProgressAsync(SegmentProgress? progress)
    {
        this.documentProgress = progress;
        await this.CheckpointAssistantSession();
        await this.RefreshAssistantUIAsync();
    }

    private async Task SaveEditedDocumentAsync()
    {
        if (this.isSavingDocument || this.editedDocument is not { } document || DocumentSegmentFormats.For(document.SourcePath) is not { } format)
            return;

        var suggestedName = $"{Path.GetFileNameWithoutExtension(document.SourcePath)} ({FileExportFormatExtensions.ToFileNameFragment(document.Label)}){Path.GetExtension(document.SourcePath)}";
        var response = await this.RustService.SaveFile(this.DocumentSaveText, [format.FileType], suggestedName);
        if (response.UserCancelled)
            return;

        var targetPath = response.SaveFilePath;
        if (IsSameFile(targetPath, document.SourcePath))
        {
            await this.MessageBus.SendWarning(new(AppIcons.DOCUMENT, this.TA("Please choose a file other than the original document, which stays unchanged.")));
            return;
        }

        this.isSavingDocument = true;
        await this.RefreshAssistantUIAsync();

        await using var feedback = new FileExportFeedback();
        feedback.ShowRunning(targetPath);
        try
        {
            var result = await format.WriteAsync(document.SourcePath, targetPath, document.Results, document.LanguageTag, this.Logger, CancellationToken.None);
            if (result.Outcome is SegmentWriteOutcome.SOURCE_CHANGED)
            {
                this.Logger.LogWarning("The document '{DocumentPath}' changed since the assistant '{AssistantTitle}' worked on it, so the new document was not saved.", document.SourcePath, this.Title);
                await this.MessageBus.SendError(new(AppIcons.DOCUMENT, this.TA("The original document has changed in the meantime. Please start again.")));
                return;
            }

            this.Logger.LogInformation("The assistant '{AssistantTitle}' saved '{TargetPath}' with {ExactCount} sections in full and {SimplifiedCount} simplified.", this.Title, targetPath, result.ExactCount, result.SimplifiedCount);
            if (result.SimplifiedCount > 0)
                await this.MessageBus.SendWarning(new(AppIcons.WARNING, string.Format(this.TB("In {0} sections, the AI model did not keep all of the formatting, such as a link or bold type. The new words of these sections are complete all the same."), result.SimplifiedCount)));

            await feedback.SucceededAsync(AppIcons.DOCUMENT, this.TB("The new document was saved."), targetPath, true);
        }
        catch (Exception e)
        {
            this.Logger.LogError(e, "The assistant '{AssistantTitle}' could not save the new document '{TargetPath}'.", this.Title, targetPath);
            await this.MessageBus.SendError(new(AppIcons.SAVE_FAILED, this.TA("The new document could not be saved. Please check that the original document can be read and that the target file is not open in another program.")));
        }
        finally
        {
            this.isSavingDocument = false;
            await this.RefreshAssistantUIAsync();
        }
    }

    private static bool IsSameFile(string first, string second) => string.Equals(
        Path.GetFullPath(first),
        Path.GetFullPath(second),
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}