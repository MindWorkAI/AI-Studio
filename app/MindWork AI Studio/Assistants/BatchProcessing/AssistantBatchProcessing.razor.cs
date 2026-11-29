using AIStudio.Components;
using AIStudio.Dialogs.Settings;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Assistants.BatchProcessing;

public partial class AssistantBatchProcessing : AssistantBaseCore<SettingsDialogBatchProcessing>
{
    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private PandocAvailabilityService PandocAvailability { get; init; } = null!;

    [Inject]
    private ModelImageService ModelImageService { get; init; } = null!;

    private const string DEFAULT_OUTPUT_DIRECTORY_NAME = "ai-results";
    private const string DEFAULT_RESULTS_FILENAME = "batch-results.csv";
    private const string CSV_EXTENSION = ".csv";
    internal const string RESULT_FILE_SUFFIX = "_result";
    private const string TIME_FORMAT = "yyyy-MM-dd HH:mm:ss";
    private const char LOG_SEPARATOR = ';';

    /// <summary>
    /// The name of the log file. It is fixed, so that a later batch run finds
    /// the log of a previous run and can continue it.
    /// </summary>
    internal const string LOG_FILENAME = "log.csv";

    protected override Tools.Components Component => Tools.Components.BATCH_PROCESSING_ASSISTANT;

    /// <summary>
    /// The tools a run uses, taken from wherever the instructions come from.
    /// </summary>
    /// <remarks>
    /// Never from the footer: the tools belong to the instructions, and that is where they are
    /// chosen. Working from a document analysis policy means following it, tools included, so
    /// there is nothing left to pick. With instructions of one's own, the field next to them
    /// decides.
    /// </remarks>
    protected override IReadOnlySet<string> AssistantManagedToolIds => this.promptSource is BatchProcessingPromptSource.POLICY
        ? this.PolicyToolIds
        : this.SelectedToolIds;

    /// <summary>
    /// The tools of the selected policy, or none while no policy is selected.
    /// </summary>
    private HashSet<string> PolicyToolIds => this.selectedPolicy is null ? [] : [..this.selectedPolicy.AllowedToolIds];

    protected override string Title => T("Batch Processing Assistant");

    protected override string Description => TA("Process all documents and media files of a folder in one batch run: documents are converted to Markdown, while audio and video files are transcribed automatically, before their content is sent to the AI along with your instructions. You choose whether each answer is stored as its own Markdown file or whether all answers are collected in one CSV results table. A log records what happened to every file, so a run which was interrupted or produced errors can be continued later. A single failing file never stops the entire run.");

    // The results of this assistant go into files, so no chat continues its conversations:
    protected override ChatSystemPromptChoice ChatSystemPrompt => ChatSystemPromptChoice.AI_STUDIO_DEFAULT;

    protected override string SystemPrompt => this.BuildSystemPrompt();

    protected override string SubmitText => T("Start batch processing");

    protected override Func<Task> SubmitAction => this.StartBatchProcessingAsync;

    protected override bool SubmitDisabled => this.isProcessingBatch;

    protected override bool ShowResult => false;

    protected override bool AllowProfiles => false;

    protected override bool ShowSendTo => false;

    protected override bool ShowCopyResult => false;

    protected override void ResetForm()
    {
        if (this.isProcessingBatch)
            return;

        this.ApplyFormDefaults();
        this.importedPrompt = string.Empty;
        this.promptFileLoadIssue = string.Empty;
        this.fileResults.Clear();
        this.usedResultFileNames.Clear();
        this.hasReportedWriteFailure = false;
        this.numProcessedFiles = 0;
        this.pauseBeforeNextFileSeconds = 0;
        this.numTooLargeFiles = 0;
    }

    protected override bool MightPreselectValues()
    {
        if (!this.SettingsManager.ConfigurationData.BatchProcessing.PreselectOptions)
            return false;

        this.ApplyFormDefaults();
        return true;
    }

    protected override async Task OnDefaultsAppliedAsync()
    {
        await this.LoadConfiguredPromptFileAsync();
        this.ApplyPolicyPreselection();
    }

    private string inputDirectory = string.Empty;
    private string outputDirectory = string.Empty;
    private string filePatterns = DataBatchProcessing.DEFAULT_FILE_PATTERNS;
    private string excludePatterns = FileExclusions.DEFAULT_PATTERNS;
    private int maxFileSizeMegabytes = FolderFileSelection.DEFAULT_MAX_FILE_SIZE_MEGABYTES;
    private bool includeSubdirectories = DataBatchProcessing.DEFAULT_INCLUDE_SUBDIRECTORIES;
    private bool includeHiddenFilesAndFolders = DataBatchProcessing.DEFAULT_INCLUDE_HIDDEN_FILES_AND_FOLDERS;
    private BatchProcessingPromptSource promptSource = BatchProcessingPromptSource.FREE_PROMPT;
    private string freePrompt = string.Empty;
    private string importedPrompt = string.Empty;
    private string promptFilePath = string.Empty;
    private string promptFileLoadIssue = string.Empty;
    private DataDocumentAnalysisPolicy? selectedPolicy;
    private BatchProcessingOutputMode outputMode = BatchProcessingOutputMode.INDIVIDUAL_FILES;
    private FileExportFormat resultFileFormat = FileExportFormat.MARKDOWN;

    /// <summary>
    /// The ID of the format template the result files are written into; empty for none.
    /// </summary>
    /// <remarks>
    /// It stays when the user switches to a format which takes no template, so that it is back when they switch
    /// again; ResultFilesTemplatePath tells whether it applies.
    /// </remarks>
    private string resultFormatTemplateId = string.Empty;

    private string resultColumnHeader = string.Empty;
    private string csvFileName = string.Empty;
    private BatchProcessingCsvSeparator csvSeparator = BatchProcessingCsvSeparator.SEMICOLON;
    private string customCsvSeparator = string.Empty;
    private int minimumDelaySeconds = DataBatchProcessing.DEFAULT_MIN_DELAY_SECONDS;
    private int maximumDelaySeconds = DataBatchProcessing.DEFAULT_MAX_DELAY_SECONDS;

    private readonly List<BatchProcessingFileResult> fileResults = [];
    private readonly HashSet<string> usedResultFileNames = new(StringComparer.OrdinalIgnoreCase);
    private FileExclusionEditor? exclusionEditor;
    private bool showExpertSettings;
    private bool isProcessingBatch;
    private bool hasReportedWriteFailure;
    private int numProcessedFiles;
    private int pauseBeforeNextFileSeconds;

    /// <summary>
    /// How many matching files the last search left out for their size, cf. FindInputFiles.
    /// </summary>
    private int numTooLargeFiles;

    /// <summary>
    /// The chosen format template of the format of the result files; null for none, for a format which takes no
    /// template, and for an ID which names no template of that format.
    /// </summary>
    private FormatTemplate? ResultFormatTemplate => this.resultFileFormat.FormatTemplateFilter is { } kind ? this.SettingsManager.ConfigurationData.FormatTemplates.FindServing(kind, this.resultFormatTemplateId) : null;

    /// <summary>
    /// The file of the format template the result files of this run are written into; empty when Pandoc or
    /// AI Studio itself writes them without one.
    /// </summary>
    /// <remarks>
    /// A template applies only to individual result files of a format which takes templates, see
    /// FileExportFormatExtensions.FormatTemplateFilter.
    /// </remarks>
    private string ResultFilesTemplatePath => this.outputMode is BatchProcessingOutputMode.INDIVIDUAL_FILES ? this.ResultFormatTemplate?.FilePath ?? string.Empty : string.Empty;

    /// <summary>
    /// The file of the chosen format template, as FormatTemplateSelection takes the choice; empty for none.
    /// </summary>
    private string ResultFormatTemplateFile => this.ResultFormatTemplate?.FilePath ?? string.Empty;

    /// <summary>
    /// Takes the template which FormatTemplateSelection offers by the path of its file.
    /// </summary>
    /// <param name="filePath">The path of the file of the chosen template; empty for none.</param>
    private void ChooseResultFormatTemplate(string filePath)
    {
        if (this.resultFileFormat.FormatTemplateFilter is not { } kind || string.IsNullOrWhiteSpace(filePath))
        {
            this.resultFormatTemplateId = string.Empty;
            return;
        }

        this.resultFormatTemplateId = this.SettingsManager.ConfigurationData.FormatTemplates.Serving(kind).FirstOrDefault(formatTemplate => FilePathComparer.INSTANCE.Equals(formatTemplate.FilePath, filePath))?.Id ?? string.Empty;
    }

    /// <summary>
    /// The header of the column of the results table that holds the AI answer.
    /// </summary>
    private string ResultColumnHeader => string.IsNullOrWhiteSpace(this.resultColumnHeader) ? T("Result") : this.resultColumnHeader.Trim();

    /// <summary>
    /// Updates the manually imported prompt and stops presenting an obsolete
    /// configured path or load error once the user has selected another file.
    /// </summary>
    private string ImportedPrompt
    {
        get => this.importedPrompt;
        set
        {
            this.importedPrompt = value;
            this.promptFilePath = string.Empty;
            this.promptFileLoadIssue = string.Empty;
        }
    }

    private bool ConfiguredPolicyIsMissing
    {
        get
        {
            var settings = this.SettingsManager.ConfigurationData.BatchProcessing;
            return settings.PreselectOptions
                   && this.promptSource is BatchProcessingPromptSource.POLICY
                   && !string.IsNullOrWhiteSpace(settings.PreselectedPolicyId)
                   && this.selectedPolicy is null;
        }
    }

    private void RestoreDefaultFilePatterns() => this.filePatterns = DataBatchProcessing.DEFAULT_FILE_PATTERNS;

    private void ToggleExpertSettings() => this.showExpertSettings = !this.showExpertSettings;

    private string GetExpertStyles => this.showExpertSettings ? "border-2 border-dashed rounded pa-2" : string.Empty;

    private ConfidenceLevel GetMinimumConfidenceLevel()
    {
        var minimumLevel = this.SettingsManager.GetMinimumConfidenceLevel(this.Component);
        if (this.promptSource is BatchProcessingPromptSource.POLICY
            && this.selectedPolicy is not null
            && this.selectedPolicy.MinimumProviderConfidence > minimumLevel)
            minimumLevel = this.selectedPolicy.MinimumProviderConfidence;

        return minimumLevel;
    }

    private void ApplyFormDefaults()
    {
        var settings = this.SettingsManager.ConfigurationData.BatchProcessing;
        if (!settings.PreselectOptions)
        {
            this.inputDirectory = string.Empty;
            this.outputDirectory = string.Empty;
            this.filePatterns = DataBatchProcessing.DEFAULT_FILE_PATTERNS;
            this.excludePatterns = FileExclusions.DEFAULT_PATTERNS;
            this.maxFileSizeMegabytes = FolderFileSelection.DEFAULT_MAX_FILE_SIZE_MEGABYTES;
            this.includeSubdirectories = DataBatchProcessing.DEFAULT_INCLUDE_SUBDIRECTORIES;
            this.includeHiddenFilesAndFolders = DataBatchProcessing.DEFAULT_INCLUDE_HIDDEN_FILES_AND_FOLDERS;
            this.promptSource = BatchProcessingPromptSource.FREE_PROMPT;
            this.freePrompt = string.Empty;
            this.promptFilePath = string.Empty;
            this.selectedPolicy = null;
            this.outputMode = BatchProcessingOutputMode.INDIVIDUAL_FILES;
            this.resultFileFormat = FileExportFormat.MARKDOWN;
            this.resultFormatTemplateId = string.Empty;
            this.resultColumnHeader = string.Empty;
            this.csvFileName = string.Empty;
            this.csvSeparator = BatchProcessingCsvSeparator.SEMICOLON;
            this.customCsvSeparator = string.Empty;
            this.minimumDelaySeconds = DataBatchProcessing.DEFAULT_MIN_DELAY_SECONDS;
            this.maximumDelaySeconds = DataBatchProcessing.DEFAULT_MAX_DELAY_SECONDS;
            return;
        }

        this.inputDirectory = settings.InputDirectory;
        this.outputDirectory = settings.OutputDirectory;
        this.filePatterns = settings.FilePatterns;
        this.excludePatterns = settings.ExcludePatterns;
        this.maxFileSizeMegabytes = Math.Max(settings.MaxFileSizeMegabytes, FolderFileSelection.SMALLEST_MAX_FILE_SIZE_MEGABYTES);
        this.includeSubdirectories = settings.IncludeSubdirectories;
        this.includeHiddenFilesAndFolders = settings.IncludeHiddenFilesAndFolders;
        this.promptSource = settings.PromptSource;
        this.freePrompt = settings.FreePrompt;
        this.promptFilePath = settings.PromptFilePath;
        this.selectedPolicy = this.SettingsManager.ConfigurationData.DocumentAnalysis.Policies
            .FirstOrDefault(policy => policy.Id == settings.PreselectedPolicyId);
        this.outputMode = settings.OutputMode;
        this.resultFileFormat = settings.ResultFileFormat;
        this.resultFormatTemplateId = settings.ResultFormatTemplate;
        this.resultColumnHeader = settings.ResultColumnHeader;
        this.csvFileName = settings.CsvFileName;
        this.csvSeparator = settings.CsvSeparator;
        this.customCsvSeparator = settings.CustomCsvSeparator;
        this.minimumDelaySeconds = settings.MinimumDelaySeconds;
        this.maximumDelaySeconds = settings.MaximumDelaySeconds;
    }

    private async Task LoadConfiguredPromptFileAsync()
    {
        this.promptFileLoadIssue = string.Empty;
        if (this.promptSource is not BatchProcessingPromptSource.FILE_IMPORT || string.IsNullOrWhiteSpace(this.promptFilePath))
            return;

        this.importedPrompt = string.Empty;
        if (!string.Equals(Path.GetExtension(this.promptFilePath), ".md", StringComparison.OrdinalIgnoreCase))
        {
            this.promptFileLoadIssue = T("The configured instructions file must be a Markdown file (*.md).");
            return;
        }

        if (!File.Exists(this.promptFilePath))
        {
            this.promptFileLoadIssue = T("The configured instructions file no longer exists.");
            return;
        }

        try
        {
            this.importedPrompt = await File.ReadAllTextAsync(this.promptFilePath);
            if (string.IsNullOrWhiteSpace(this.importedPrompt))
                this.promptFileLoadIssue = T("The configured instructions file is empty.");
        }
        catch (Exception exception)
        {
            this.Logger.LogError(exception, "Could not load the configured batch instructions file '{PromptFilePath}'.", this.promptFilePath);
            this.promptFileLoadIssue = T("The configured instructions file could not be read.");
        }
    }

    private void PromptSourceChanged(BatchProcessingPromptSource source)
    {
        this.promptSource = source;
        if (source is BatchProcessingPromptSource.POLICY)
            this.ApplyPolicyPreselection();
        else
            this.ResetProviderAndProfileSelection();
    }

    private void SelectedPolicyChanged(DataDocumentAnalysisPolicy? policy)
    {
        this.selectedPolicy = policy;
        this.ApplyPolicyPreselection();
    }

    private void ApplyPolicyPreselection()
    {
        if (this.promptSource is not BatchProcessingPromptSource.POLICY || this.selectedPolicy is null)
            return;

        var minimumLevel = this.GetMinimumConfidenceLevel();
        var policyProvider = this.SettingsManager.GetPreselectedProvider(this.Component, this.selectedPolicy.PreselectedProvider);
        if (policyProvider != Settings.Provider.NONE
            && this.SettingsManager.IsProviderUsable(policyProvider.UsedLLMProvider, minimumLevel))
            this.ProviderSettings = policyProvider;
        else
        {
            var fallbackProvider = this.SettingsManager.GetPreselectedProvider(this.Component, usePreselectionBeforeCurrentProvider: true);
            this.ProviderSettings = fallbackProvider != Settings.Provider.NONE
                                    && this.SettingsManager.IsProviderUsable(fallbackProvider.UsedLLMProvider, minimumLevel)
                ? fallbackProvider
                : Settings.Provider.NONE;
        }
    }
}
