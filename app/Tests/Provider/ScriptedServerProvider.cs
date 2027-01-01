using System.Net;
using System.Text;

using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Provider.OpenAI;
using AIStudio.Settings;
using AIStudio.Tests.AIOperations;
using AIStudio.Tools;

using Microsoft.Extensions.Logging.Abstractions;

using MudBlazor;

namespace AIStudio.Tests.Provider;

/// <summary>
/// A provider which does nothing but send chat requests to a ScriptedChatServer, the way every provider does it.
/// </summary>
/// <remarks>
/// Needs neither a key nor a model, so that a test sees only how the requests go out.
/// </remarks>
/// <param name="server">The server which answers.</param>
internal sealed class ScriptedServerProvider(ScriptedChatServer server) : BaseProvider(LLMProviders.SELF_HOSTED, new Uri(server.Address), ExternalHttpTrustPolicy.SYSTEM_TRUST_ONLY, NullLogger.Instance)
{
    /// <summary>
    /// What the server has to say so that it counts as out of credits.
    /// </summary>
    public const string OUT_OF_CREDITS = "You exceeded your current quota.";

    public override string Id => "scripted";

    public override string InstanceName { get; set; } = "Scripted";

    public override bool HasModelLoadingCapability => false;

    /// <summary>
    /// How long the server may take until it answers, shorter than the settings of the app allow.
    /// </summary>
    public TimeSpan TimeLimit
    {
        init => this.HttpClient.Timeout = value;
    }

    /// <summary>
    /// Sends a request the way the tool calling loop does, and reads its stream to the end.
    /// </summary>
    /// <param name="requestTracker">Hears what becomes of the request.</param>
    /// <param name="token">Stops the request, as the user does.</param>
    public async Task ReadStreamAsync(ModelRequestTracker requestTracker, CancellationToken token = default)
    {
        await foreach (var _ in this.ReadServerSentEventsAsync("scripted provider", "chat completion", BuildRequestAsync, streamEnd: null, requestTracker, token))
        {
        }
    }

    /// <summary>
    /// Asks for an answer and waits for all of it.
    /// </summary>
    public async Task<string> AskAsync(CancellationToken token = default)
    {
        var answer = new StringBuilder();
        await foreach (var chunk in this.StreamChatCompletion(Model.SYSTEM_MODEL, new ChatThread(), null!, token))
            answer.Append(chunk.Content);

        return answer.ToString();
    }

    public override IAsyncEnumerable<ContentStreamChunk> StreamChatCompletion(Model chatModel, ChatThread chatThread, SettingsManager settingsManager, CancellationToken token = default)
        => this.StreamChatCompletionInternal<ChatCompletionDeltaStreamLine, NoChatCompletionAnnotationStreamLine>("scripted provider", BuildRequestAsync, token);

    public override IAsyncEnumerable<ImageURL> StreamImageCompletion(Model imageModel, string promptPositive, string promptNegative = FilterOperator.String.Empty, ImageURL referenceImageURL = default, CancellationToken token = default) => throw new NotSupportedException();

    public override Task<TranscriptionResult> TranscribeAudioAsync(Model transcriptionModel, string audioFilePath, SettingsManager settingsManager, CancellationToken token = default) => throw new NotSupportedException();

    public override Task<IReadOnlyList<IReadOnlyList<float>>> EmbedTextAsync(Model embeddingModel, SettingsManager settingsManager, string? apiKeyProvisional, CancellationToken token = default, params List<string> texts) => throw new NotSupportedException();

    public override Task<ModelLoadResult> GetTextModels(string? apiKeyProvisional = null, CancellationToken token = default) => throw new NotSupportedException();

    public override Task<ModelLoadResult> GetImageModels(string? apiKeyProvisional = null, CancellationToken token = default) => throw new NotSupportedException();

    public override Task<ModelLoadResult> GetEmbeddingModels(string? apiKeyProvisional = null, CancellationToken token = default) => throw new NotSupportedException();

    public override Task<ModelLoadResult> GetTranscriptionModels(string? apiKeyProvisional = null, CancellationToken token = default) => throw new NotSupportedException();

    protected override ProviderRequestFailureReason ClassifyProviderRequestFailure(HttpStatusCode statusCode, string responseBody) => statusCode is HttpStatusCode.TooManyRequests && responseBody.Contains(OUT_OF_CREDITS, StringComparison.Ordinal)
        ? ProviderRequestFailureReason.INSUFFICIENT_QUOTA
        : base.ClassifyProviderRequestFailure(statusCode, responseBody);

    private static Task<HttpRequestMessage> BuildRequestAsync() => Task.FromResult(new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions"));
}