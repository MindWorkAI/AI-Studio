using System.Diagnostics;
using System.Globalization;

using AIStudio.Chat;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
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

        //
        // Nobody sees the answers for single files, so no tool call could be confirmed there. The
        // user allows the tools which need confirmation once, for the whole run:
        //
        var toolConsent = await this.AskForToolRunConsentAsync(this.GetRunnableToolIds(OutboundDataRestriction.UNRESTRICTED));
        if (!toolConsent.MayStart)
            return;

        this.approvedToolCollectionIds = [..toolConsent.ApprovedCollectionIds];

        this.PrepareFileResults(resolvedOutputDirectory, files, previousLog, previousResults);
        await this.WarnAboutUnreadableImagesAsync();
        await this.CheckpointAssistantSession();

        // One action for the whole run, so that the user hears once what the prompt injection filter removed:
        await using var promptInjectionScope = this.PromptInjectionGuard.BeginAction();
        var templateFilling = templatePath.Length > 0 ? await this.PrepareTemplateFillingAsync(templatePath, promptInjectionScope) : null;
        await this.RunBatchAsync(resolvedOutputDirectory, templateFilling);
    }

    /// <summary>
    /// Has the template of the result files analyzed once, before the first document, when the AI task fills it.
    /// </summary>
    /// <remarks>
    /// Each document then takes the stored analysis. When the template cannot be analyzed, the user hears why once,
    /// and the result files take the answers in place of the sample text, as without the AI task.
    /// </remarks>
    /// <param name="templatePath">The path of the template.</param>
    /// <param name="promptInjectionScope">The action of the run.</param>
    /// <returns>What filling each result file needs; null when the run writes the answers in place of the sample text.</returns>
    private async Task<ResultTemplateFilling?> PrepareTemplateFillingAsync(string templatePath, PromptInjectionReportingScope promptInjectionScope)
    {
        if (!this.SettingsManager.ConfigurationData.DocumentTemplateFilling.IsEnabled)
            return null;

        var token = this.CancellationTokenSource?.Token ?? CancellationToken.None;
        var source = this.ExportSourceOfResult();
        DocumentTemplateFillingIssue issue;
        try
        {
            issue = await this.TemplateFillingService.AnalyzeAheadAsync(templatePath, source, promptInjectionScope, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The run stops before its first document:
            return null;
        }

        if (issue is DocumentTemplateFillingIssue.NONE)
            return new ResultTemplateFilling(source, promptInjectionScope);

        // A template whose placeholder takes the content needs no analysis, so it fails here only when it cannot be read:
        await this.MessageBus.SendWarning(new(AppIcons.DOCUMENT_TEMPLATE, DocumentExport.IssueMessageOf(issue, this.ResultDocumentTemplate?.Name ?? Path.GetFileName(templatePath), false)));
        return null;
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
    /// Tells the user before the first file when the images of the run will fail, e.g., because no
    /// model may describe them.
    /// </summary>
    /// <remarks>
    /// Counts only the images which this run still processes. Images done by an earlier run of a
    /// continued batch keep their results and do not fail.
    /// </remarks>
    private async Task WarnAboutUnreadableImagesAsync()
    {
        var numImages = this.fileResults.Count(fileResult => fileResult.Status is not BatchProcessingFileStatus.DONE && IsImage(fileResult.FilePath));
        if (numImages == 0)
            return;

        var check = this.CheckImages();
        if (check.ReachesTheAI)
            return;

        var warning = numImages == 1
            ? string.Format(T("The image among the selected files will fail, while all other files are processed as usual. {0}"), check.Issue.Reason)
            : string.Format(T("The {0} images among the selected files will fail, while all other files are processed as usual. {1}"), numImages, check.Issue.Reason);

        await this.MessageBus.SendWarning(new(AppIcons.IMAGE_NOT_SUPPORTED, warning));
    }

    /// <summary>
    /// Processes all documents which are not restored from a previous run.
    /// </summary>
    /// <param name="resolvedOutputDirectory">The folder of the results.</param>
    /// <param name="templateFilling">What filling the result files needs; null when they take the answers in place of the sample text of their template.</param>
    private async Task RunBatchAsync(string resolvedOutputDirectory, ResultTemplateFilling? templateFilling)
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

                await this.ProcessOneFileAsync(fileResult, resolvedOutputDirectory, templateFilling, token);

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
    private async Task ProcessOneFileAsync(BatchProcessingFileResult fileResult, string resolvedOutputDirectory, ResultTemplateFilling? templateFilling, CancellationToken token)
    {
        BatchInput? input;
        string fileNameForAI;
        var aiText = new ContentText();

        //
        // The user hears once about everything the filter removed from this file, its name included, and right away
        // instead of when the run ends, which may be hours later. The answer keeps the results, so that the request,
        // which names an image once more, does not report its name again:
        //
        await using (var reportingScope = this.PromptInjectionGuard.BeginAction(recordInto: aiText))
        {
            input = await this.LoadInputContentAsync(fileResult, reportingScope, token);
            if (input is null)
                return;

            fileNameForAI = await this.PromptInjectionGuard.SanitizeNamesAsync(new TextWithNames(PromptInjectionSource.FileName(fileResult.FilePath), "{0}", fileResult.FileName), reportingScope);
        }

        BatchProcessingAnswer answer;
        try
        {
            answer = await this.CallAIAsync(fileNameForAI, input.Value, aiText, token);
            fileResult.UsedTools = answer.UsedTools;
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

        var aiAnswer = answer.Text;

        // A cancellation may arrive while the answer is still streaming. The
        // partial answer must not count as a result: it would look complete in
        // the results table, and continuing the run later would skip the document.
        if (token.IsCancellationRequested)
        {
            this.FinishFileResult(fileResult, BatchProcessingFileStatus.CANCELED, T("The batch run was canceled."));
            return;
        }

        //
        // A request which sends the image itself reads it anew in every round with the model, e.g., after
        // each tool call, and quietly leaves out an image which is gone by then. The answer would be about
        // nothing and must not count as a result, so that continuing the run processes the image again:
        //
        if (input.Value is { ImageText: null, Image.Exists: false })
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
                var disclosure = this.DisclosureService.DisclosureOf(aiAnswer);
                var resultText = AIGeneratedContentDisclosureService.AppendDisclosure(aiAnswer, disclosure);
                var resultFilePath = Path.Join(resolvedOutputDirectory, this.CreateResultFileName(fileResult.FileName));
                if (this.ResultFilesTemplatePath is { Length: > 0 } templatePath)
                {
                    // A result file replaces a file of the same name as a whole, so a template there would be lost:
                    if (WordDocumentFile.IsTheTemplate(templatePath, resultFilePath))
                    {
                        this.FinishFileResult(fileResult, BatchProcessingFileStatus.FAILED, T("The result file would overwrite the template of the result files, so AI Studio did not write it."));
                        return;
                    }

                    //
                    // The source of the run knows only what the assistant demanded before the first file. What the
                    // tools of this file read tightened its own thread, and filling the template has to respect that:
                    //
                    var fillingOfTheFile = templateFilling is null ? null : templateFilling with { Source = templateFilling.Source.RestrictedBy(answer.Restrictions) };
                    if (!await this.WriteIntoTemplateAsync(fileResult, templatePath, resultFilePath, resultText, aiAnswer, disclosure, fillingOfTheFile, token))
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

    /// <summary>
    /// Writes a result file into the template: filled through the AI task when the run prepared that, or else with the
    /// answer in place of the sample text.
    /// </summary>
    /// <remarks>
    /// Only Word templates serve a format so far, so the Word writer takes every template, as in DocumentExport. The
    /// top heading level of the answer becomes the first heading level of the template, read from the answer alone,
    /// without the notice that AI generated it. The AI task which fills the template never sees that notice, so that
    /// the AI neither places it nor leaves it out; the writer puts it after the answer. When the AI task cannot fill
    /// the template, the result file takes the answer as without it, and the row of the file notes it;
    /// so it does with the parts of the answer which the AI left out of a filled template, the values which AI Studio
    /// cannot write into it, and formulas which stay LaTeX because Pandoc is missing.
    /// </remarks>
    /// <returns>Whether the file was written; false when the template changed meanwhile, e.g., because Word saved it.</returns>
    private async Task<bool> WriteIntoTemplateAsync(BatchProcessingFileResult fileResult, string templatePath, string resultFilePath, string resultText, string aiAnswer, string disclosure, ResultTemplateFilling? templateFilling, CancellationToken token)
    {
        var headingLevels = MarkdownWordConverter.HeadingLevelsOf(aiAnswer);
        var content = WordContent.Of(aiAnswer, disclosure);
        List<string> notices = [];
        if (templateFilling is not null)
        {
            var preparation = await this.TemplateFillingService.PrepareAsync(templatePath, content, templateFilling.Source, templateFilling.PromptInjectionScope, null, token);
            if (preparation.Filling is { } filling)
            {
                var filledConversion = await WordFormulaConverter.ConvertAsync(this.RustService, content, filling.Plan, token);
                var result = await WordDocumentFile.CreateAsync(templatePath, resultFilePath, content, filling, headingLevels, this.Logger, token, filledConversion.Formulas);
                if (result.Outcome is not WordFillOutcome.FILLED and not WordFillOutcome.TEMPLATE_CHANGED_MEANWHILE)
                    notices.Add(this.NotFilledNoticeOf(preparation.HoldsPlaceholderOfTheContent));

                // The AI may be wrong about a part of the answer it left out, and a value may not fit where the template
                // wants it, so the row of the file names what the result file lacks:
                notices.AddRange(DocumentExport.NoticesOf(this.ResultDocumentTemplate?.Name ?? Path.GetFileName(templatePath), content, result));
                NoteInTheRow(filledConversion.Outcome);
                return result.Outcome is not WordFillOutcome.TEMPLATE_CHANGED_MEANWHILE;
            }

            this.Logger.LogWarning("The result file of '{FilePath}' does not fill the template: {Issue}", fileResult.FilePath, preparation.Issue);
            notices.Add(this.NotFilledNoticeOf(preparation.HoldsPlaceholderOfTheContent));
        }

        var placeholders = new WordPlaceholderFallbackOptions(this.SettingsManager.ConfigurationData.DocumentTemplateFilling.UnfilledFields, Tools.PluginSystem.I18N.I.Culture, DateOnly.FromDateTime(DateTime.Now));
        var conversion = await WordFormulaConverter.ConvertAsync(this.RustService, content, null, token);
        NoteInTheRow(conversion.Outcome);
        return await WordDocumentFile.CreateAsync(templatePath, resultFilePath, resultText, headingLevels, this.Logger, token, placeholders, conversion.Formulas);

        void NoteInTheRow(WordFormulaOutcome outcome)
        {
            if (DocumentExport.FormulaNoticeOf(outcome) is { } formulaNotice)
                notices.Add(formulaNotice);

            fileResult.Notice = string.Join(' ', notices);
        }
    }

    /// <summary>
    /// Tells in the row of a file that the AI task did not fill the template, and where the answer went instead: into the
    /// placeholder of the content of a template which holds one, see WordPlaceholderFallback, or in place of the sample
    /// text of any other.
    /// </summary>
    private string NotFilledNoticeOf(bool holdsPlaceholderOfTheContent) => holdsPlaceholderOfTheContent
        ? T("The AI did not fill the template, so the whole answer goes into its placeholder of the content. The log of AI Studio tells why.")
        : T("The AI did not fill the template, so the answer takes the place of its sample text. The log of AI Studio tells why.");

    private void FinishFileResult(BatchProcessingFileResult fileResult, BatchProcessingFileStatus status, string message, Exception? exception = null)
    {
        fileResult.Status = status;
        fileResult.Message = message;
        fileResult.ProcessedAt = DateTimeOffset.Now;

        // A note on how a result file was written only fits a file which has one:
        if (status is not BatchProcessingFileStatus.DONE)
            fileResult.Notice = string.Empty;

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

    /// <summary>
    /// What filling the result files of a run through the AI task needs, once the template is analyzed.
    /// </summary>
    /// <param name="Source">Where the answers come from: this assistant, with what it demands, and its provider.</param>
    /// <param name="PromptInjectionScope">The action of the run, which reports once what the filter removed.</param>
    private sealed record ResultTemplateFilling(DocumentExportSource Source, PromptInjectionReportingScope PromptInjectionScope);
}