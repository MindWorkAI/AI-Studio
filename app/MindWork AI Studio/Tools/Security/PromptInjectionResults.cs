using System.Collections.Concurrent;

namespace AIStudio.Tools.Security;

/// <summary>
/// Collects what was filtered out of a content which AI Studio keeps, so that every answer resting on it can list that.
/// </summary>
/// <remarks>
/// Filtered once and used many times, such a content is reported once. Without this, only the answer
/// which happened to cause the filtering would list it, or none at all.
/// </remarks>
public sealed class PromptInjectionResults : IPromptInjectionRecorder
{
    private readonly ConcurrentQueue<PromptInjectionScanResult> results = new();

    /// <inheritdoc />
    public void RecordPromptInjections(PromptInjectionScanResult result) => this.results.Enqueue(result);

    /// <summary>
    /// Notes everything collected for whoever keeps the results of an action, without reporting it once more.
    /// </summary>
    /// <param name="reportingScope">The action which uses the content, or null when it is used for none.</param>
    public void RecordInto(PromptInjectionReportingScope? reportingScope)
    {
        if (reportingScope?.Recorder is not { } recorder)
            return;

        foreach (var result in this.results)
            recorder.RecordPromptInjections(result);
    }
}