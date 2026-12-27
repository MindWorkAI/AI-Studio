using AIStudio.AIOperations;
using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Settings;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.AIOperations;

/// <summary>
/// Checks that an AI operation never asks a model about an image which the model cannot see.
/// </summary>
/// <remarks>
/// A message to a model without image input leaves the image out, and the model would then describe an image it never
/// saw. The refusal is told apart from a failed request by the log, because AskAsync returns null for both.
/// </remarks>
[TestFixture]
public sealed class AIOperationImagesTests
{
    private const string TEXT_ONLY_MODEL = "llama3.3:70b";

    [Test]
    public async Task AModelWithoutImageInputIsNotAsked()
    {
        var logger = new LogRecorder();
        var operation = new ImageOperation(logger, new SettingsManager(NullLogger<SettingsManager>.Instance, null!));
        var provider = new AIStudio.Settings.Provider(1, Guid.NewGuid().ToString(), "Text only", LLMProviders.SELF_HOSTED, new Model(TEXT_ONLY_MODEL, null), IsSelfHosted: true);

        var answer = await operation.RunAsync(new FileAttachmentImage("photo.jpg", "/images/photo.jpg", 3), new AIOperationContext(provider));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(provider.SupportsImageInput(), Is.False, "The test needs a model which reads no images.");
            Assert.That(answer, Is.Null);
            Assert.That(logger.Messages, Has.Count.EqualTo(1).And.All.Contains(TEXT_ONLY_MODEL).And.All.Contains("reads none"));
        }
    }

    /// <summary>
    /// Shows one image to the model of the context.
    /// </summary>
    private sealed class ImageOperation(ILogger logger, SettingsManager settingsManager) : AIOperationBase<FileAttachmentImage, string?>(logger, settingsManager)
    {
        public override string Id => "Image Test";

        public override AIStudio.Tools.Components Component => AIStudio.Tools.Components.NONE;

        public override ConfidenceLevel GetRequiredConfidence(FileAttachmentImage request) => ConfidenceLevel.NONE;

        public override Task<string?> RunAsync(FileAttachmentImage request, AIOperationContext context, CancellationToken token = default) => this.AskAsync(request, context, "Describe the image.", "What does it show?", token, images: [request]);
    }

    /// <summary>
    /// Keeps the messages which the operation logs.
    /// </summary>
    private sealed class LogRecorder : ILogger
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => this.Messages.Add(formatter(state, exception));
    }
}