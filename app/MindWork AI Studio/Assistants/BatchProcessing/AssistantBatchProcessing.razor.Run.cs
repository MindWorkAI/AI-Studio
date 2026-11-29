using System.Diagnostics;
using System.Globalization;

using AIStudio.Settings;
using AIStudio.Tools.Word;

namespace AIStudio.Assistants.BatchProcessing;

public partial class AssistantBatchProcessing
{
    private async Task StartBatchProcessingAsync()
    {
        var runPreparation = await this.PrepareRunAsync();
        if (runPreparation is null)
            return;

        var (resolvedOutputDirectory, files) = runPreparation.Value;

        //
        // Pandoc writes every format but Markdown, and Word only without a template, so it has to be
        // there before the first document. Asking per document would put the installation dialog in
        // front of the user hundreds of times, and starting without it would spend time and tokens on
        // answers we cannot write anywhere. The same goes for a template we cannot write into:
        //
        var templatePath = this.ResultFilesTemplatePath;
        if (templatePath.Length > 0 && !await this.CanWriteIntoResultFilesTemplateAsync(templatePath))
            return;

        if (this.outputMode is BatchProcessingOutputMode.INDIVIDUAL_FILES && this.resultFileFormat.UsesPandoc && templatePath.Length == 0)
        {
            var pandocState = await this.PandocAvailability.EnsureAvailabilityAsync(showSuccessMessage: false, showDialog: true);
            if (!pandocState.IsAvailable)
                return;
        }

        //
        // When the output folder already contains a log, a previous run was
        // interrupted or produced errors. Let the user decide what to do:
        //
        var previousLog = new Dictionary<string, BatchProcessingLogEntry>(StringComparer.OrdinalIgnoreCase);
        var previousResults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(Path.Join(resolvedOutputDirectory, LOG_FILENAME)))
        {
            var previousRun = await this.LoadPreviousRunAsync(resolvedOutputDirectory, files);
            if (previousRun is null)
                return;

            (previousLog, previousResults) = previousRun.Value;
        }

        this.PrepareFileResults(resolvedOutputDirectory, files, previousLog, previousResults);
        await this.WarnAboutUnreadableImagesAsync();
        await this.CheckpointAssistantSession();
        await this.RunBatchAsync(resolvedOutputDirectory);
    }

    private void PrepareFileResults(string resolvedOutputDirectory, IReadOnlyList<string> files, Dictionary<string, BatchProcessingLogEntry> previousLog, Dictionary<string, string> previousResults)
    {
        this.ClearInputIssues();
        this.fileResults.Clear();
        this.usedResultFileNames.Clear();
        this.hasReportedWriteFailure = false;
        this.numProcessedFiles = 0;
        this.pauseBeforeNextFileSeconds = 0;
        foreach (var file in files)
        {
            var relativePath = Path.GetRelativePath(this.inputDirectory, file);
            var fileResult = new BatchProcessingFileResult
            {
                FilePath = file,
                FileName = Path.GetFileName(file),
                RelativePath = relativePath,
            };

            var canRestore = this.CanRestoreFromPreviousRun(relativePath, resolvedOutputDirectory, previousLog, previousResults, out var logEntry);
            if (canRestore && logEntry is not null)
            {
                fileResult.Status = BatchProcessingFileStatus.DONE;
                fileResult.Message = logEntry.Details;
                fileResult.ModelName = logEntry.Model;
                fileResult.UsedTools = logEntry.UsedTools;
                fileResult.ResultText = previousResults.GetValueOrDefault(relativePath, string.Empty);

                if (DateTimeOffset.TryParseExact(logEntry.Time, TIME_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var processedAt))
                    fileResult.ProcessedAt = processedAt;

                // Reserve the result file name of the previous run, so that a
                // document processed now cannot overwrite that earlier result:
                if (!string.IsNullOrWhiteSpace(logEntry.Details))
                    this.usedResultFileNames.Add(logEntry.Details);

                this.numProcessedFiles++;
            }

            this.fileResults.Add(fileResult);
        }
    }

    /// <summary>
    /// Tells the user before the first file when the images of the run will fail, because the
    /// selected model cannot read images.
    /// </summary>
    /// <remarks>
    /// Counts only the images which this run still processes. Images done by an earlier run of a
    /// continued batch keep their results and do not fail.
    /// </remarks>
    private async Task WarnAboutUnreadableImagesAsync()
    {
        var numImages = this.fileResults.Count(fileResult => fileResult.Status is not BatchProcessingFileStatus.DONE && IsImage(fileResult.FilePath));
        if (numImages == 0 || this.ProviderSettings.SupportsImageInput())
            return;

        var warning = numImages == 1
            ? T("The selected model cannot read images, so the image among the selected files will fail. All other files are processed as usual.")
            : string.Format(T("The selected model cannot read images, so the {0} images among the selected files will fail. All other files are processed as usual."), numImages);

        await this.MessageBus.SendWarning(new(AppIcons.IMAGE_NOT_SUPPORTED, warning));
    }

    /// <summary>
    /// Processes all documents which are not restored from a previous run.
    /// </summary>
    private async Task RunBatchAsync(string resolvedOutputDirectory)
    {
        this.isProcessingBatch = true;
        var stopwatch = Stopwatch.StartNew();
        var pauseRange = this.EffectivePauseRange;
        this.Logger.LogInformation(
            "Batch processing started. InputDirectory='{InputDirectory}', OutputDirectory='{OutputDirectory}', TotalFiles={TotalFiles}, RestoredFiles={RestoredFiles}, Model='{Model}', MinimumDelaySeconds={MinimumDelaySeconds}, MaximumDelaySeconds={MaximumDelaySeconds}.",
            this.inputDirectory,
            resolvedOutputDirectory,
            this.fileResults.Count,
            this.fileResults.Count(fileResult => fileResult.Status is BatchProcessingFileStatus.DONE),
            this.ProviderSettings.Model,
            pauseRange.MinimumSeconds,
            pauseRange.MaximumSeconds);

        // We use the cancellation token of the assistant base class, which
        // creates it before it calls us and disposes it after we returned.
        // This way, the stop button of the assistant frame cancels the batch
        // run as well, and the base class recognizes the run as canceled.
        var token = this.CancellationTokenSource?.Token ?? CancellationToken.None;

        try
        {
            for (var index = 0; index < this.fileResults.Count; index++)
            {
                var fileResult = this.fileResults[index];

                // Restored from the log of a previous run:
                if (fileResult.Status is BatchProcessingFileStatus.DONE)
                    continue;

                // A requested cancellation stops the loop right away. All
                // remaining files keep their QUEUED state on purpose, so
                // that the UI shows which files were not processed:
                if (token.IsCancellationRequested)
                    break;

                fileResult.Status = BatchProcessingFileStatus.PROCESSING;
                fileResult.ModelName = this.ProviderSettings.Model.ToString();
                await this.CheckpointAssistantSession();
                await this.RefreshAssistantUIAsync();

                await this.ProcessOneFileAsync(fileResult, resolvedOutputDirectory, token);

                this.numProcessedFiles++;
                await this.WriteAggregatedResultsAsync(resolvedOutputDirectory);
                await this.CheckpointAssistantSession();
                await this.RefreshAssistantUIAsync();

                var anotherFileIsWaiting = this.fileResults.Skip(index + 1).Any(nextFile => nextFile.Status is not BatchProcessingFileStatus.DONE);
                if (anotherFileIsWaiting)
                    await this.WaitBeforeNextFileAsync(pauseRange, token);
            }
        }
        finally
        {
            stopwatch.Stop();
            var doneFiles = this.fileResults.Count(fileResult => fileResult.Status is BatchProcessingFileStatus.DONE);
            var failedFiles = this.fileResults.Count(fileResult => fileResult.Status is BatchProcessingFileStatus.FAILED);
            var canceledFiles = this.fileResults.Count(fileResult => fileResult.Status is BatchProcessingFileStatus.CANCELED);
            var queuedFiles = this.fileResults.Count(fileResult => fileResult.Status is BatchProcessingFileStatus.QUEUED);

            this.Logger.LogInformation(
                "Batch processing finished after {ElapsedMilliseconds} ms. TotalFiles={TotalFiles}, DoneFiles={DoneFiles}, FailedFiles={FailedFiles}, CanceledFiles={CanceledFiles}, QueuedFiles={QueuedFiles}, OutputWriteFailed={OutputWriteFailed}.",
                stopwatch.ElapsedMilliseconds,
                this.fileResults.Count,
                doneFiles,
                failedFiles,
                canceledFiles,
                queuedFiles,
                this.hasReportedWriteFailure);

            // The cancellation token source belongs to the base class, which
            // disposes it and evaluates its state after we returned:
            this.isProcessingBatch = false;
            await this.CheckpointAssistantSession();
            await this.RefreshAssistantUIAsync();

            if (failedFiles > 0)
            {
                var failureMessage = failedFiles == 1
                    ? TA("The batch run finished, but one file could not be processed. See the progress table and log for details.")
                    : string.Format(TA("The batch run finished, but {0} files could not be processed. See the progress table and log for details."), failedFiles);
                await this.MessageBus.SendError(new(AppIcons.ERROR, failureMessage));
            }
        }
    }

    /// <summary>
    /// Processes exactly one file and stores any error as the file's result.
    /// </summary>
    /// <remarks>
    /// All stages catch broadly on purpose: one outlier (a locked file, an
    /// unexpected AI answer, a write error) must never stop the entire batch run.
    /// </remarks>
    private async Task ProcessOneFileAsync(BatchProcessingFileResult fileResult, string resolvedOutputDirectory, CancellationToken token)
    {
        var input = await this.LoadInputContentAsync(fileResult, token);
        if (input is null)
            return;

        string aiAnswer;
        try
        {
            (aiAnswer, fileResult.UsedTools) = await this.CallAIAsync(fileResult.FileName, input.Value, token);
        }
        catch (OperationCanceledException)
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.CANCELED, T("The batch run was canceled."));
            return;
        }
        catch (Exception e)
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, string.Format(T("The AI request failed: {0}"), e.Message), e);
            return;
        }

        // A cancellation may arrive while the answer is still streaming. The
        // partial answer must not count as a result: it would look complete in
        // the results table, and continuing the run later would skip the document.
        if (token.IsCancellationRequested)
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.CANCELED, T("The batch run was canceled."));
            return;
        }

        //
        // The request reads the image anew in every round with the model, e.g., after each tool
        // call, and quietly leaves out an image which is gone by then. The answer would be about
        // nothing and must not count as a result, so that continuing the run processes the image again:
        //
        if (input.Value.Image is { Exists: false })
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, T("The image was no longer available while the model was asked about it."));
            return;
        }

        if (string.IsNullOrWhiteSpace(aiAnswer))
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, T("The AI answer was empty."));
            return;
        }

        fileResult.ResultText = aiAnswer;
        if (this.outputMode is BatchProcessingOutputMode.INDIVIDUAL_FILES)
        {
            try
            {
                //
                // Only the file of a document ends with the notice that AI generated it, when that is
                // switched on. The table of results and a CSV file keep the answer as it is: there,
                // the notice would repeat in every row and get in the way of whoever processes the table.
                //
                var resultText = this.DisclosureService.AddDisclosureToMarkdown(aiAnswer);
                var resultFilePath = Path.Join(resolvedOutputDirectory, this.CreateResultFileName(fileResult.FileName));
                if (this.ResultFilesTemplatePath is { Length: > 0 } templatePath)
                {
                    //
                    // Only Word templates serve a format so far, so the Word writer takes every template, as in
                    // DocumentExport. The top heading level of the answer becomes the first heading level of the
                    // template, read from the answer alone, without the notice that AI generated it:
                    //
                    if (!await WordDocumentFile.CreateAsync(templatePath, resultFilePath, resultText, MarkdownWordConverter.HeadingLevelsOf(aiAnswer), this.Logger, token))
                    {
                        this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, T("The template changed while the result file was written into it, e.g., because Word saved it."));
                        return;
                    }
                }
                else if (this.resultFileFormat.UsesPandoc)
                {
                    //
                    // Pandoc reports a failure instead of throwing, because one document which
                    // cannot be converted must not end a run over hundreds of them:
                    //
                    if (!await PandocExport.ConvertAsync(this.RustService, resultText, resultFilePath, this.resultFileFormat, token))
                    {
                        this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, T("Was not able to convert the answer into the chosen file format."));
                        return;
                    }
                }
                else
                    await File.WriteAllTextAsync(resultFilePath, resultText, this.resultFileFormat.FileEncoding, CancellationToken.None);

                this.FinishFileResult(fileResult, BatchProcessingFileStatus.DONE, Path.GetFileName(resultFilePath));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Writing into a template stops when the run is canceled:
                this.FinishFileResult(fileResult, BatchProcessingFileStatus.CANCELED, T("The batch run was canceled."));
            }
            catch (Exception e)
            {
                this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, string.Format(T("Was not able to write the result file: {0}"), e.Message), e);
            }
        }
        else
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.DONE, string.Empty);
    }

    private void FinishFileResult(BatchProcessingFileResult fileResult, BatchProcessingFileStatus status, string message, Exception? exception = null)
    {
        fileResult.Status = status;
        fileResult.Message = message;
        fileResult.ProcessedAt = DateTimeOffset.Now;

        if (status is not BatchProcessingFileStatus.FAILED)
            return;

        if (exception is null)
            this.Logger.LogWarning("Batch processing of file '{FilePath}' failed: {Message}", fileResult.FilePath, message);
        else
            this.Logger.LogError(exception, "Batch processing of file '{FilePath}' failed: {Message}", fileResult.FilePath, message);
    }

    private async Task CancelBatchProcessingAsync()
    {
        await this.CancelAssistantSessionAsync();
    }
}