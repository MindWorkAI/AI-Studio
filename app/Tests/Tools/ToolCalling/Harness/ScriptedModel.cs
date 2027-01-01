using System.Runtime.CompilerServices;

using AIStudio.Provider;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Tests.Tools.ToolCalling.Harness;

/// <summary>
/// A model which answers each request as it is told to, and keeps what the loop sent and handed back.
/// </summary>
/// <param name="answer">The events with which the model answers a request, asked for one by one, so that time may pass in between.</param>
internal sealed class ScriptedModel(Func<ScriptedRequest, IEnumerable<ToolCallingStreamEvent>> answer) : IToolCallingProviderAdapter
{
    /// <summary>
    /// A model which answers with one list of events per request, and fails once they are used up.
    /// </summary>
    /// <param name="rounds">The events, one list per request.</param>
    public ScriptedModel(params IReadOnlyList<ToolCallingStreamEvent>[] rounds) : this(request => rounds.ElementAtOrDefault(request.Number - 1) ?? [])
    {
    }

    /// <summary>
    /// The requests, in the order the loop made them.
    /// </summary>
    public List<ScriptedRequest> Requests { get; } = [];

    /// <summary>
    /// The tool results, in the order the loop handed them back.
    /// </summary>
    public List<ScriptedToolResult> Results { get; } = [];

    /// <summary>
    /// Where the model says what no event carries.
    /// </summary>
    public ModelRequestTracker Tracker { get; private set; } = new(TimeProvider.System);

    /// <inheritdoc />
    public void ReportTo(ModelRequestTracker tracker) => this.Tracker = tracker;

    /// <inheritdoc />
    public IReadOnlyList<string> RecordedRequestTexts => this.Results.Select(result => result.Content).ToList();

    /// <inheritdoc />
    public async IAsyncEnumerable<ToolCallingStreamEvent> ExecuteRoundAsync(string? finalResponseInstruction, bool mayCallTools, [EnumeratorCancellation] CancellationToken token = default)
    {
        await Task.Yield();
        var request = new ScriptedRequest(this.Requests.Count + 1, finalResponseInstruction, mayCallTools);
        this.Requests.Add(request);
        foreach (var streamEvent in answer(request))
        {
            // A provider ends its stream without a word once the request is stopped:
            if (token.IsCancellationRequested)
                yield break;

            yield return streamEvent;
        }
    }

    /// <inheritdoc />
    public void RecordAssistantTurn()
    {
    }

    /// <inheritdoc />
    public void RecordToolResult(string callId, string content, bool isError = false) => this.Results.Add(new(callId, content, isError));

    /// <inheritdoc />
    public void RecordLoadedTools(string callId, string content, IReadOnlyList<RunnableTool> loadedTools) => this.Results.Add(new(callId, content, false));
}