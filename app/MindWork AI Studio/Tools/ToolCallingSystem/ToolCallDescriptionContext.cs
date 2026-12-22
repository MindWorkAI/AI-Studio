using AIStudio.Chat;
using AIStudio.Provider;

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
    /// The settings of the tool, as a call reads them.
    /// </summary>
    public required IReadOnlyDictionary<string, string> SettingsValues { get; init; }

    /// <summary>
    /// The time zone of the user, in which a description shows dates and times.
    /// </summary>
    public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Local;
}