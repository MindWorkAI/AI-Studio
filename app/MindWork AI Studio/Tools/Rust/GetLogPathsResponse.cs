namespace AIStudio.Tools.Rust;

/// <summary>
/// Where the log files of AI Studio lie.
/// </summary>
/// <param name="LogStartupPath">The log of the last startup.</param>
/// <param name="LogAppPath">The log of this run.</param>
/// <param name="PreviousLogAppPath">The log of the previous run, or null when there is none, e.g., at the very first start.</param>
public readonly record struct GetLogPathsResponse(string LogStartupPath, string LogAppPath, string? PreviousLogAppPath);