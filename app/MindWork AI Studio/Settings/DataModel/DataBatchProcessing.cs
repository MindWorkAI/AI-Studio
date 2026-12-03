using System.Linq.Expressions;

using AIStudio.Assistants.BatchProcessing;
using AIStudio.Provider;
using AIStudio.Tools.Pauses;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// Stores managed defaults for the Batch Processing Assistant.
/// </summary>
/// <param name="configSelection">The managed-configuration selector.</param>
public sealed class DataBatchProcessing(Expression<Func<Data, DataBatchProcessing>>? configSelection = null) : IAssistantDataSourceSettings
{
    public const string DEFAULT_FILE_PATTERNS = "*.pdf;*.docx;*.pptx;*.xlsx;*.md;*.txt;*.jpg;*.jpeg;*.png;*.webp;*.gif;*.bmp;*.tif;*.tiff;*.mp3;*.wav;*.wave;*.aac;*.flac;*.ogg;*.opus;*.m4a;*.m4b;*.wma;*.alac;*.aif;*.aiff;*.caf;*.mp4;*.m4v;*.avi;*.mkv;*.mov;*.wmv;*.flv;*.webm";

    /// <summary>
    /// The pauses between two files either bound may ask for: at least 6 seconds, at most 300 seconds.
    /// </summary>
    public static readonly PauseLimits PAUSE_LIMITS = new(6, 300);

    public const int DEFAULT_MIN_DELAY_SECONDS = 6;
    public const int DEFAULT_MAX_DELAY_SECONDS = 10;
    public const bool DEFAULT_INCLUDE_SUBDIRECTORIES = false;
    public const bool DEFAULT_INCLUDE_HIDDEN_FILES_AND_FOLDERS = false;

    /// <summary>
    /// Initializes an unmanaged Batch Processing settings instance.
    /// </summary>
    public DataBatchProcessing() : this(null)
    {
    }

    public bool PreselectOptions { get; set; } = ManagedConfiguration.Register(configSelection, value => value.PreselectOptions, false);

    public string InputDirectory { get; set; } = ManagedConfiguration.Register(configSelection, value => value.InputDirectory, string.Empty);

    public string OutputDirectory { get; set; } = ManagedConfiguration.Register(configSelection, value => value.OutputDirectory, string.Empty);

    public string FilePatterns { get; set; } = ManagedConfiguration.Register(configSelection, value => value.FilePatterns, DEFAULT_FILE_PATTERNS);

    public bool IncludeSubdirectories { get; set; } = ManagedConfiguration.Register(configSelection, value => value.IncludeSubdirectories, DEFAULT_INCLUDE_SUBDIRECTORIES);

    public bool IncludeHiddenFilesAndFolders { get; set; } = ManagedConfiguration.Register(configSelection, value => value.IncludeHiddenFilesAndFolders, DEFAULT_INCLUDE_HIDDEN_FILES_AND_FOLDERS);

    public string ExcludePatterns { get; set; } = ManagedConfiguration.Register(configSelection, value => value.ExcludePatterns, FileExclusions.DEFAULT_PATTERNS);

    public int MaxFileSizeMegabytes { get; set; } = ManagedConfiguration.Register(configSelection, value => value.MaxFileSizeMegabytes, FolderFileSelection.DEFAULT_MAX_FILE_SIZE_MEGABYTES);

    public BatchProcessingPromptSource PromptSource { get; set; } = ManagedConfiguration.Register(configSelection, value => value.PromptSource, BatchProcessingPromptSource.FREE_PROMPT);

    public string FreePrompt { get; set; } = ManagedConfiguration.Register(configSelection, value => value.FreePrompt, string.Empty);

    public string PromptFilePath { get; set; } = ManagedConfiguration.Register(configSelection, value => value.PromptFilePath, string.Empty);

    public string PreselectedPolicyId { get; set; } = ManagedConfiguration.Register(configSelection, value => value.PreselectedPolicyId, string.Empty);

    public BatchProcessingOutputMode OutputMode { get; set; } = ManagedConfiguration.Register(configSelection, value => value.OutputMode, BatchProcessingOutputMode.INDIVIDUAL_FILES);

    /// <summary>
    /// The file format of the individual result files, one per processed document.
    /// </summary>
    /// <remarks>
    /// Only formats which hold an entire answer, see FileExportFormat.AnswerFormats.
    /// The tabular formats belong to the output mode TABLE_ONLY, which writes one table for the
    /// whole run instead of one file per document.
    /// </remarks>
    public FileExportFormat ResultFileFormat { get; set; } = ManagedConfiguration.Register(configSelection, value => value.ResultFileFormat, FileExportFormat.MARKDOWN);

    /// <summary>
    /// Whether the result files can be written in a format: only in one which holds an entire answer.
    /// </summary>
    /// <remarks>
    /// The format list of the assistant offers nothing else, but a configuration plugin may name
    /// any format, a table or code for example, and the result files would then end up without an
    /// extension.
    /// </remarks>
    public static bool IsValidResultFileFormat(FileExportFormat format) => FileExportFormat.AnswerFormats.Contains(format);

    public string CsvFileName { get; set; } = ManagedConfiguration.Register(configSelection, value => value.CsvFileName, string.Empty);

    public string ResultColumnHeader { get; set; } = ManagedConfiguration.Register(configSelection, value => value.ResultColumnHeader, string.Empty);

    public BatchProcessingCsvSeparator CsvSeparator { get; set; } = ManagedConfiguration.Register(configSelection, value => value.CsvSeparator, BatchProcessingCsvSeparator.SEMICOLON);

    public string CustomCsvSeparator { get; set; } = ManagedConfiguration.Register(configSelection, value => value.CustomCsvSeparator, string.Empty);

    public int MinimumDelaySeconds { get; set; } = ManagedConfiguration.Register(configSelection, value => value.MinimumDelaySeconds, DEFAULT_MIN_DELAY_SECONDS);

    public int MaximumDelaySeconds { get; set; } = ManagedConfiguration.Register(configSelection, value => value.MaximumDelaySeconds, DEFAULT_MAX_DELAY_SECONDS);

    public ConfidenceLevel MinimumProviderConfidence { get; set; } = ManagedConfiguration.Register(configSelection, value => value.MinimumProviderConfidence, ConfidenceLevel.NONE);

    public string PreselectedProvider { get; set; } = ManagedConfiguration.Register(configSelection, value => value.PreselectedProvider, string.Empty);

    /// <summary>
    /// The tools or tool collections to preselect in this assistant, as a configuration plugin presets them.
    /// </summary>
    /// <remarks>
    /// Only a configuration plugin sets this, locked or as an editable default. The user's own
    /// choice lives in DataTools.DefaultToolIdsByComponent, and AI Studio's own default in
    /// ToolSelectionFactoryDefaults; ToolRegistry.GetDefaultToolIds weighs all of them.
    /// </remarks>
    public HashSet<string> PreselectedToolIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedToolIds, []);

    /// <inheritdoc />
    public bool ShowDataSourceSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.ShowDataSourceSelection, true);

    /// <inheritdoc />
    public bool PreselectedDataSourcesDisabled { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourcesDisabled, true);

    /// <inheritdoc />
    public bool PreselectedDataSourcesAutomaticSelection { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourcesAutomaticSelection, false);

    /// <inheritdoc />
    public bool PreselectedDataSourcesAutomaticValidation { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourcesAutomaticValidation, false);

    /// <inheritdoc />
    public DataSourceRetrievalMode PreselectedDataSourcesRetrievalMode { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourcesRetrievalMode, DataSourceRetrievalMode.SEMANTIC_SEARCH);

    /// <inheritdoc />
    public List<string> PreselectedDataSourceIds { get; set; } = ManagedConfiguration.Register(configSelection, x => x.PreselectedDataSourceIds, []);
}