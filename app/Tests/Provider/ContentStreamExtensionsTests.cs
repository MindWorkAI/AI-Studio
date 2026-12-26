using AIStudio.Provider;

using Microsoft.Extensions.Logging;

namespace AIStudio.Tests.Provider;

/// <summary>
/// Checks how an answer without tools passes on that its provider ended it early.
/// </summary>
/// <remarks>
/// What each provider sends is checked in the tests of their stop reasons, see AnthropicStopReasonTests for one.
/// </remarks>
[TestFixture]
public sealed class ContentStreamExtensionsTests
{
    private static readonly EarlyAnswerEnd REFUSAL = EarlyAnswerEnd.Of(EarlyAnswerEndReason.REFUSAL, "synthetic_reason", "This request was declined.");
    private static readonly EarlyAnswerEnd OUTPUT_LIMIT = EarlyAnswerEnd.Of(EarlyAnswerEndReason.OUTPUT_LIMIT, "synthetic_reason");

    [Test]
    public async Task TheReasonComesLast()
    {
        // The provider sends the usage together with the reason or after it, and the last text only then:
        var chunks = await Read(new RecordingLogger(), new("The first half", []), new(string.Empty, [], TokenUsage.Of(1_200)) { EarlyEnd = OUTPUT_LIMIT }, new(" <", []));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chunks.Select(chunk => chunk.Content), Is.EqualTo(new[] { "The first half", string.Empty, " <", string.Empty }));
            Assert.That(chunks.Select(chunk => chunk.EarlyEnd), Is.EqualTo(new[] { null, null, null, OUTPUT_LIMIT }));
            Assert.That(chunks[1].Usage.PromptTokens, Is.EqualTo(1_200), "What else came with the reason stays where it was.");
            Assert.That(chunks[^1].CharactersTakenBack, Is.Zero);
            Assert.That(chunks[^1].EndsWithoutAnswer, Is.False);
        }
    }

    [Test]
    public async Task ARefusalTakesBackEverything()
    {
        var chunks = await Read(new RecordingLogger(), new("Sure, ", []), new(string.Empty, []) { EarlyEnd = REFUSAL }, new("first", []));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chunks[^1].CharactersTakenBack, Is.EqualTo("Sure, first".Length));
            Assert.That(chunks[^1].EndsWithoutAnswer, Is.True);
        }
    }

    [Test]
    public async Task AStopComesBeforeTheReason()
    {
        using var cancellation = new CancellationTokenSource();
        var log = new RecordingLogger();
        var chunks = new List<ContentStreamChunk>();
        await foreach (var chunk in Stream(new ContentStreamChunk("The first half", []) { EarlyEnd = OUTPUT_LIMIT }).WithEarlyEndLast(log, "Test provider", LLMProviders.ANTHROPIC, cancellation.Token))
        {
            chunks.Add(chunk);
            await cancellation.CancelAsync();
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chunks.Select(chunk => chunk.EarlyEnd), Is.All.Null, "The user ended the answer, and nobody else.");
            Assert.That(log.Warnings, Is.Empty);
        }
    }

    [Test]
    public async Task TheLogNamesTheReasonButNotTheExplanation()
    {
        var declined = new RecordingLogger();
        var finished = new RecordingLogger();
        await Read(declined, new ContentStreamChunk(string.Empty, []) { EarlyEnd = REFUSAL });
        await Read(finished, new ContentStreamChunk("The answer.", []));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(declined.Warnings, Has.Count.EqualTo(1));
            Assert.That(declined.Warnings, Has.One.Contains("synthetic_reason").And.One.Contains("Test provider"));
            Assert.That(declined.Warnings, Has.None.Contains(REFUSAL.Explanation), "An explanation may quote what the user wrote.");
            Assert.That(finished.Warnings, Is.Empty);
        }
    }

    private static async Task<List<ContentStreamChunk>> Read(ILogger logger, params ContentStreamChunk[] answer)
    {
        var chunks = new List<ContentStreamChunk>();
        await foreach (var chunk in Stream(answer).WithEarlyEndLast(logger, "Test provider", LLMProviders.ANTHROPIC))
            chunks.Add(chunk);

        return chunks;
    }

    private static async IAsyncEnumerable<ContentStreamChunk> Stream(params ContentStreamChunk[] chunks)
    {
        foreach (var chunk in chunks)
        {
            await Task.Yield();
            yield return chunk;
        }
    }

    /// <summary>
    /// Keeps the warnings.
    /// </summary>
    private sealed class RecordingLogger : ILogger
    {
        /// <summary>
        /// The warnings, in the order they arrived.
        /// </summary>
        public List<string> Warnings { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel is LogLevel.Warning)
                this.Warnings.Add(formatter(state, exception));
        }
    }
}