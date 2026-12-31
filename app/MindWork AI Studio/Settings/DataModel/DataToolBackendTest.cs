using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// What the last test of a service which a tool asks showed, see DataTools.ScholarlyBackendTests.
/// </summary>
public sealed record DataToolBackendTest
{
    /// <summary>
    /// When the test ended.
    /// </summary>
    public DateTimeOffset TestedAtUtc { get; set; }

    /// <summary>
    /// What each part of the service showed.
    /// </summary>
    public List<ToolBackendCheck> Checks { get; set; } = [];
}