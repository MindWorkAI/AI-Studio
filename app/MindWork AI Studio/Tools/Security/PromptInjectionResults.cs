using System.Collections.Concurrent;

namespace AIStudio.Tools.Security;

/// <summary>
/// Collects what was filtered out of a content, so that whoever rests on it can list that.
/// </summary>
/// <remarks>
/// Made for a content which AI Studio keeps: filtered once and used many times, it is reported once. Without
/// this, only the answer which happened to cause the filtering would list it, or none at all. It serves as well
/// for work which ends in no answer, such as a whole document.
/// </remarks>
public sealed class PromptInjectionResults : IPromptInjectionRecorder
{
    private readonly ConcurrentQueue<PromptInjectionScanResult> results = new();

    /// <inheritdoc />
    /// <remarks>
    /// Keeps every result, equal ones included: two parts of a content may hold the same passage.
    /// </remarks>
    public bool RecordPromptInjections(PromptInjectionScanResult result)
    {
        this.results.Enqueue(result);
        return true;
    }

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

    /// <summary>
    /// Returns everything collected so far, with one record per source.
    /// </summary>
    public IReadOnlyList<PromptInjectionRecord> ToRecords()
    {
        IReadOnlyList<PromptInjectionRecord> records = [];
        foreach (var result in this.results)
            records = records.Including(result);

        return records;
    }
}