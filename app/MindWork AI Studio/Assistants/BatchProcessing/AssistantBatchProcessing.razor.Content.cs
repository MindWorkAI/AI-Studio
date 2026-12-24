using AIStudio.Chat;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.Media;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Security;

namespace AIStudio.Assistants.BatchProcessing;

public partial class AssistantBatchProcessing
{
    /// <summary>
    /// What one file of the batch gives to the model: either the text of a document, or an image.
    /// </summary>
    /// <param name="Text">The text of the document; empty for an image.</param>
    /// <param name="Image">The image; null for a document.</param>
    /// <param name="ImageText">What the model gets instead of the image; null when it gets the image itself.</param>
    private readonly record struct BatchInput(string Text, FileAttachmentImage? Image, AttachedImageText? ImageText)
    {
        public static BatchInput OfText(string text) => new(text, null, null);
    }

    /// <summary>
    /// Tells what the model gets of the images of a run.
    /// </summary>
    private AttachedImageCheck CheckImages() => this.AttachedImageService.Check(this.ProviderSettings, this.RestrictionsOfForm, this.Component);

    /// <summary>
    /// Loads a document through the Rust content stream, resolves a persistent
    /// transcript for an audio or video file, or gets an image described or prepared for the model.
    /// </summary>
    /// <param name="fileResult">The file.</param>
    /// <param name="reportingScope">The action of this file, which reports once what the prompt injection filter removed.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The input for the model, or <c>null</c> when the file already got its final status.</returns>
    private async Task<BatchInput?> LoadInputContentAsync(BatchProcessingFileResult fileResult, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        if (IsImage(fileResult.FilePath))
            return await this.LoadImageAsync(fileResult, reportingScope, token);

        var text = IsTranscribableMedia(fileResult.FilePath)
            ? await this.LoadMediaTranscriptAsync(fileResult, reportingScope, token)
            : await this.LoadDocumentContentAsync(fileResult, reportingScope, token);

        return text is null ? null : BatchInput.OfText(text);
    }

    /// <summary>
    /// Gets an image described, or prepares it for the model, before the request is built.
    /// </summary>
    /// <remarks>
    /// The app settings decide which of both, see AttachedImageService. By default, another model describes the image, and
    /// the model of the run gets the filtered description only.<br/><br/>
    ///
    /// The request itself would only leave out an image which nobody could describe or prepare, with a
    /// message, and ask the model anyway. The model would then answer about nothing, and the file would
    /// count as done, so that continuing the run would skip it as well. Looking at the image here lets it
    /// fail as a file instead, with the reason, e.g., an image format AI Studio cannot decode. A failed
    /// image is processed again when the run is continued, e.g., with another model.
    /// </remarks>
    private async Task<BatchInput?> LoadImageAsync(BatchProcessingFileResult fileResult, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        var check = this.CheckImages();
        if (!check.ReachesTheAI)
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, check.Issue.Reason);
            return null;
        }

        var isDescribed = check.Delivery is ImageDelivery.DESCRIBED;
        try
        {
            var image = new FileAttachmentImage(fileResult.FileName, fileResult.FilePath, new FileInfo(fileResult.FilePath).Length);
            return isDescribed
                ? await this.DescribeImageAsync(fileResult, image, check.DescribingProvider, reportingScope, token)
                : await this.PrepareImageAsync(fileResult, image, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.CANCELED, T("The batch run was canceled."));
            return null;
        }
        catch (Exception e)
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, string.Format(isDescribed ? T("The image could not be described: {0}") : T("Was not able to read the file: {0}"), e.Message), e);
            return null;
        }
    }

    /// <summary>
    /// Lets a model describe an image and answer what the instructions of the run ask for.
    /// </summary>
    /// <remarks>
    /// Both texts are kept for a while, see ImageDescriptionStore, so continuing a run asks no model again about an image
    /// whose answer failed later on. A missing answer lets no file fail: the description holds what the image shows, its
    /// text word by word included.
    /// </remarks>
    private async Task<BatchInput?> DescribeImageAsync(BatchProcessingFileResult fileResult, FileAttachmentImage image, AIStudio.Settings.Provider describer, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        var outcome = await this.AttachedImageService.DescribeSingleAsync(image.FilePath, this.BuildImageQuestion(), this.ProviderSettings, this.RestrictionsOfForm, this.Component, reportingScope, token);
        token.ThrowIfCancellationRequested();
        if (outcome.TextForModel is { } text)
        {
            fileResult.ModelName = string.Format(T("{0} (image described by {1})"), fileResult.ModelName, describer.Model);
            return new BatchInput(string.Empty, image, text);
        }

        this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, outcome.Issue switch
        {
            ImageDescriptionIssue.IMAGE_NOT_PREPARED => outcome.ImageError.ToUserMessage(fileResult.FileName),
            ImageDescriptionIssue.NO_PROVIDER => AttachedImageIssue.NO_DESCRIBING_MODEL.Reason,
            _ => T("The AI model wrote no usable description of the image."),
        });
        return null;
    }

    /// <summary>
    /// Prepares an image which the model gets itself, unfiltered, because the app settings say so.
    /// </summary>
    /// <remarks>
    /// The request then finds the prepared image in the cache of ModelImageService, so it is not prepared twice.
    ///
    /// How large an image may be needs no check of its own either: the preparation scales it down
    /// until it fits the limit of the provider, and fails only when even that is not enough.
    ///
    /// How many images a model accepts needs no check of its own: every file gets a thread of its own,
    /// see CallAIAsync, so each request carries exactly one image, in every round with the model. A
    /// limit of one image is therefore always met, and the check of the images already refuses a limit of zero.
    /// </remarks>
    private async Task<BatchInput?> PrepareImageAsync(BatchProcessingFileResult fileResult, FileAttachmentImage image, CancellationToken token)
    {
        var prepared = await this.ModelImageService.PrepareAsync(image, this.ProviderSettings, token);
        if (prepared.IsPrepared)
            return new BatchInput(string.Empty, image, null);

        this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, prepared.ErrorCode.ToUserMessage(fileResult.FileName));
        return null;
    }

    private async Task<string?> LoadDocumentContentAsync(BatchProcessingFileResult fileResult, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        FileExtractionResult extraction;
        try
        {
            extraction = await this.RustService.ReadArbitraryFileData(fileResult.FilePath, int.MaxValue, reportingScope: reportingScope, token: token);
        }
        catch (Exception e)
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, string.Format(T("Was not able to read the file: {0}"), e.Message), e);
            return null;
        }

        return await this.TakeExtractedContentAsync(fileResult, extraction);
    }

    /// <summary>
    /// Hands on what the runtime read for a file, or records why there is nothing to hand on.
    /// </summary>
    private async Task<string?> TakeExtractedContentAsync(BatchProcessingFileResult fileResult, FileExtractionResult extraction)
    {
        //
        // The user stopped the batch run while we were reading this file. That says nothing about
        // the file, so it gets the same status as a cancelled AI request instead of a failure:
        //
        if (extraction.ErrorCode is FileExtractionErrorCode.CANCELLED)
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.CANCELED, T("The batch run was canceled."));
            return null;
        }

        if (!extraction.HasUsableContent)
        {
            this.Logger.LogError("Reading the batch file '{FilePath}' failed: code={ErrorCode}, message='{ErrorMessage}'.", fileResult.FilePath, extraction.ErrorCode, extraction.ErrorMessage);
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, extraction.ToUserMessage(fileResult.FileName));
            return null;
        }

        if (extraction.Outcome is FileExtractionOutcome.PARTIAL)
        {
            this.Logger.LogWarning("Parts of the batch file '{FilePath}' could not be read: pages={FailedPages}.", fileResult.FilePath, string.Join(", ", extraction.FailedPages));
            await this.MessageBus.SendWarning(new(AppIcons.DOCUMENT, extraction.ToPartialUserMessage(fileResult.FileName)));
        }

        if (extraction.HasExtensionMismatch)
        {
            this.Logger.LogWarning("The batch file '{FilePath}' is actually a '{DetectedFormat}'.", fileResult.FilePath, extraction.DetectedFormat);
            await this.MessageBus.SendWarning(new(AppIcons.FILE_TYPE_MISMATCH, extraction.ToExtensionMismatchUserMessage(fileResult.FileName)));
        }

        if (!string.IsNullOrWhiteSpace(extraction.Content))
            return extraction.Content;

        this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, T("Was not able to extract any text from this file."));
        return null;
    }

    private async Task<string?> LoadMediaTranscriptAsync(BatchProcessingFileResult fileResult, PromptInjectionReportingScope reportingScope, CancellationToken token)
    {
        var provider = this.MediaTranscriptionService.GetUsableProvider();
        var transcript = await PersistentMediaTranscript.ReadOrCreateAsync(MediaSidecarTranscripts.INSTANCE, fileResult.FilePath, provider, this.MediaTranscriptionService.TranscribeAsync, this.Logger, token);
        if (transcript.Status is PersistentMediaTranscriptStatus.CANCELLED)
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.CANCELED, T("The batch run was canceled."));
            return null;
        }

        if (transcript.Status is not PersistentMediaTranscriptStatus.READY)
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, transcript.UserMessage);
            return null;
        }

        //
        // Through the runtime like every document, so its filter for prompt injections checks the
        // transcript as well:
        //
        FileExtractionResult extraction;
        try
        {
            extraction = await PersistentMediaTranscript.ReadTranscriptAsync(this.RustService, transcript, fileResult.FilePath, reportingScope, token);
        }
        catch (Exception e)
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, string.Format(T("Was not able to read the existing transcript: {0}"), e.Message), e);
            return null;
        }

        return await this.TakeExtractedContentAsync(fileResult, extraction);
    }

    private static bool IsTranscribableMedia(string filePath) => PersistentMediaTranscript.IsMediaPath(filePath);

    private static bool IsImage(string filePath) => FileTypes.IsAllowedPath(filePath, FileTypes.IMAGE);

    private static bool HasReusableTranscript(string mediaFilePath) => MediaSidecarTranscripts.HasReusableTranscript(mediaFilePath);
}