using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem;

/// <summary>
/// What a tool needs to know to describe one of its calls, see IToolImplementation.DescribeCallAsync.
/// </summary>
/// <remarks>
/// The same as a call would run with, see ToolExecutionContext, so that the description names what the call will
/// actually do: the data sources the provider may search, say, or the language the settings choose when the model
/// named none.
/// </remarks>
public sealed class ToolCallDescriptionContext
{
    /// <summary>
    /// The chat the call was made in.
    /// </summary>
    public required ChatThread ChatThread { get; init; }

    /// <summary>
    /// The provider the call came from.
    /// </summary>
    public required IProvider Provider { get; init; }

    /// <summary>
    /// How much the user trusts that provider.
    /// </summary>
    public required ConfidenceLevel ProviderConfidence { get; init; }

    /// <summary>
    /// The provider confidence the collection of the tool needs right now, see ToolExecutionContext.MinimumProviderConfidence.
    /// </summary>
    /// <remarks>
    /// For a tool which hands what it reads to another model, such as Read Image, and names that model beforehand.
    /// </remarks>
    public ConfidenceLevel MinimumProviderConfidence { get; init; } = ConfidenceLevel.NONE;

    /// <summary>
    /// The tools offered in the request of the call, see ToolExecutionContext.OfferedToolDefinitions.
    /// </summary>
    /// <remarks>
    /// For a tool which refuses the call because another one does this, such as Read File for an image.
    /// </remarks>
    public IReadOnlyList<ToolDefinition> OfferedToolDefinitions { get; init; } = [];

    /// <summary>
    /// What the model knows of the files of the user in this answer, see ToolExecutionContext.KnownFileContents.
    /// </summary>
    public KnownFileContents KnownFileContents { get; init; } = new();

    /// <summary>
    /// The calculation results which the call may name, see ToolExecutionContext.CalculationResults.
    /// </summary>
    /// <remarks>
    /// A description stores nothing: nobody has confirmed the call yet.
    /// </remarks>
    public CalculationResultStore? CalculationResults { get; init; }

    public required SettingsManager SettingsManager { get; init; }

    /// <summary>
    /// The settings of the tool, as a call reads them.
    /// </summary>
    public required IReadOnlyDictionary<string, string> SettingsValues { get; init; }

    /// <summary>
    /// The time zone of the user, in which a description shows dates and times.
    /// </summary>
    public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Local;

    /// <summary>
    /// The action in which the call is described, see ToolExecutionContext.PromptInjectionScope.
    /// </summary>
    /// <remarks>
    /// For a tool which refuses the call while describing it, and quotes in its refusal what others wrote. The model reads
    /// the refusal right away, so the tool filters it as in a run. Null where nothing reaches the model, such as when the
    /// tool only says how firmly the call insists on being confirmed.
    /// </remarks>
    public PromptInjectionReportingScope? PromptInjectionScope { get; init; }
}