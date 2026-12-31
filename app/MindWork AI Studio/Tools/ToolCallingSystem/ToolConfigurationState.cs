namespace AIStudio.Tools.ToolCallingSystem;

public sealed class ToolConfigurationState
{
    public bool IsConfigured { get; init; }

    public List<string> MissingRequiredFields { get; init; } = [];

    public string Message { get; init; } = string.Empty;

    /// <summary>
    /// Whether the user may save settings with which the tool cannot be used.
    /// </summary>
    /// <remarks>
    /// For a choice somebody makes on purpose, such as switching off every service which the tool asks. The tool then counts
    /// as not configured, and the tool selection says why. Settings which are wrong or incomplete are never saved.
    /// </remarks>
    public bool MayBeSaved { get; init; }
}