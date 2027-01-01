using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Models.Live;
using AIStudio.Provider.OpenAI;
using AIStudio.Settings;
using AIStudio.Tools.Rust;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;

namespace AIStudio.Provider.Anthropic;

public sealed class ProviderAnthropic() : BaseProvider(LLMProviders.ANTHROPIC, new Uri("https://api.anthropic.com/v1/"), ExternalHttpTrustPolicy.SYSTEM_TRUST_ONLY, LOGGER)
{
    private static readonly ILogger<ProviderAnthropic> LOGGER = Program.LOGGER_FACTORY.CreateLogger<ProviderAnthropic>();

    /// <summary>
    /// How long an answer may get, as long as the additional API parameters of the provider say nothing else.
    /// </summary>
    /// <remarks>
    /// Anthropic requires a limit for every request, and the thinking of the model counts towards it. Every model which
    /// Anthropic itself still serves accepts this value; Claude Opus 4.5 and Claude Haiku 4.5 accept no more. Only the
    /// tokens which a model really writes are charged. See https://platform.claude.com/docs/en/about-claude/models/overview,
    /// read on 2026-12-26.
    /// </remarks>
    private const int DEFAULT_MAX_TOKENS = 64_000;

    /// <summary>
    /// How Anthropic words that it cannot compile the schemas of a request.
    /// </summary>
    /// <remarks>
    /// The error type says no more than that the request is invalid, so the wording has to tell. The first one is what
    /// the API answers, seen on 2026-12-27; the second one is what the documentation names, see
    /// https://platform.claude.com/docs/en/build-with-claude/structured-outputs/schema-rules, read on the same day.
    /// </remarks>
    private static readonly string[] SCHEMAS_TOO_LARGE = ["compiled grammar is too large", "too complex for compilation"];

    /// <summary>
    /// The strict tools Anthropic refused since AI Studio was started, for all providers of this type.
    /// </summary>
    private static readonly AnthropicStrictToolRefusals STRICT_TOOL_REFUSALS = new();

    /// <summary>
    /// Whether Anthropic refused a request because its schemas are too large to compile.
    /// </summary>
    /// <param name="responseBody">What Anthropic answered.</param>
    internal static bool AreSchemasTooLarge(string responseBody) => SCHEMAS_TOO_LARGE.Any(wording => responseBody.Contains(wording, StringComparison.OrdinalIgnoreCase));

    #region Overrides of BaseProvider

    /// <inheritdoc />
    protected override ProviderRequestFailureReason ClassifyProviderRequestFailure(HttpStatusCode statusCode, string responseBody)
    {
        if (statusCode is HttpStatusCode.BadRequest && AreSchemasTooLarge(responseBody))
            return ProviderRequestFailureReason.TOOL_SCHEMAS_TOO_LARGE;

        return base.ClassifyProviderRequestFailure(statusCode, responseBody);
    }

    #endregion

    #region Implementation of IProvider

    /// <inheritdoc />
    public override string Id => LLMProviders.ANTHROPIC.SecretId;

    /// <inheritdoc />
    public override string InstanceName { get; set; } = "Anthropic";

    /// <inheritdoc />
    public override bool HasModelLoadingCapability => true;

    /// <inheritdoc />
    public override async IAsyncEnumerable<ContentStreamChunk> StreamChatCompletion(Model chatModel, ChatThread chatThread, SettingsManager settingsManager, [EnumeratorCancellation] CancellationToken token = default)
    {
        // Get the API key:
        var requestedSecret = await Program.RUST_SERVICE.GetAPIKey(this, SecretStoreType.LLM_PROVIDER);
        if(!requestedSecret.Success)
            yield break;
        
        // Parse the API parameters:
        var apiParameters = this.ParseAdditionalApiParameters("system");
        var maxTokens = DEFAULT_MAX_TOKENS;
        if (TryPopIntParameter(apiParameters, "max_tokens", out var parsedMaxTokens))
            maxTokens = parsedMaxTokens;

        // Build the list of messages:
        var messages = await chatThread.Blocks.BuildMessagesAsync(
            this.CreateSettingsProvider(chatModel),

            // Anthropic-specific role mapping:
            role => role switch
            {
                ChatRole.USER => "user",
                ChatRole.AI => "assistant",
                ChatRole.AGENT => "assistant",

                _ => "user",
            },
            
            // Anthropic uses the standard text sub-content:
            text => new SubContentText
            {
                Text = text,
            },
            
            // Anthropic-specific image sub-content, which takes the base64 and its type apart:
            image => new SubContentImage
            {
                Source = new SubContentBase64Image
                {
                    Data = image.Base64,
                    MediaType = image.MimeType,
                }
            },
            token
        );

        //
        // Prepare the tools we want to use. When the model may call one, the conversation runs
        // through the harness instead of going straight to the streaming path below. It streams
        // there as well, round by round -- what the harness adds is the tools in between.
        //
        var toolRegistry = Program.SERVICE_PROVIDER.GetService<ToolRegistry>();
        var toolExecutor = Program.SERVICE_PROVIDER.GetService<ToolExecutor>();
        var currentAssistantContent = chatThread.Blocks.LastOrDefault(x => x.Role is ChatRole.AI)?.Content as ContentText;
        currentAssistantContent?.BeginToolRun();

        var providerSettings = this.CreateSettingsProvider(chatModel);
        var offer = toolRegistry is null
            ? ToolOffer.EMPTY
            : await toolRegistry.GetOfferAsync(new ToolResolutionContext
                {
                    Provider = providerSettings,
                    Component = chatThread.RuntimeComponent,
                    ProviderConfidence = this.Provider.GetConfidence(settingsManager).Level,
                    ChatThread = chatThread,
                }, chatThread.RuntimeSelectedToolIds, chatThread.MayRunTools(settingsManager), token);

        var systemPrompt = chatThread.PrepareSystemPrompt(settingsManager, offer.ToolsAtStart.Select(x => x.Definition));
        if (toolExecutor is not null && chatThread.NeedsToolCallingLoop(offer))
        {
            var requestTracker = new ModelRequestTracker(this.Clock);
            var adapter = new AnthropicToolCallingAdapter(chatModel, providerSettings.GetModelProfile(), [..messages], systemPrompt, maxTokens, apiParameters, offer,
                (requestDto, streamEnd, requestToken) => this.StreamMessagesRequest(requestDto, requestedSecret, streamEnd, requestTracker, requestToken), STRICT_TOOL_REFUSALS, LOGGER);

            var loop = Program.SERVICE_PROVIDER.GetRequiredService<IToolCallingLoop>();
            var loopContext = new ToolCallingLoopContext
            {
                ChatThread = chatThread,
                Offer = offer,
                ToolExecutor = toolExecutor,
                Provider = this,
                ProviderSettings = this.CreateSettingsProvider(chatModel),
                CurrentAssistantContent = currentAssistantContent,
                ProviderInstanceName = this.InstanceName,
                ProviderType = this.Provider,
                ModelId = chatModel.Id,
                ToolApproval = ToolApprovalPolicy.From(settingsManager, toolRegistry),
                RequestTracker = requestTracker,
            };

            await foreach (var content in loop.RunAsync(adapter, loopContext, token))
                yield return content;

            yield break;
        }

        // Prepare the Anthropic HTTP chat request:
        var chatRequest = JsonSerializer.Serialize(new ChatRequest
        {
            Model = chatModel.Id,

            // Build the messages:
            Messages = [..messages],

            System = systemPrompt,
            MaxTokens = maxTokens,

            // Right now, we only support streaming completions:
            Stream = true,
            AdditionalApiParameters = apiParameters
        }, JSON_SERIALIZER_OPTIONS);

        async Task<HttpRequestMessage> RequestBuilder()
        {
            // Build the HTTP post request:
            var request = new HttpRequestMessage(HttpMethod.Post, "messages");

            // Set the authorization header:
            request.Headers.Add("x-api-key", await this.DecryptAPIKey(requestedSecret));

            // Set the Anthropic version:
            request.Headers.Add("anthropic-version", "2023-06-01");

            // Set the content:
            request.Content = new StringContent(chatRequest, Encoding.UTF8, "application/json");
            return request;
        }
        
        await foreach (var content in this.StreamChatCompletionInternal<ResponseStreamLine, NoChatCompletionAnnotationStreamLine>("Anthropic", RequestBuilder, token))
            yield return content;
    }

    /// <summary>
    /// Runs one round of a tool calling conversation against the messages API.
    /// </summary>
    /// <remarks>
    /// Nothing but the HTTP request is done here. The retries, the timeouts, and the error
    /// classification come from the shared stream reader, which the tool rounds used to go
    /// without; reading the events is the adapter's business.
    /// </remarks>
    private IAsyncEnumerable<ServerSentEvent> StreamMessagesRequest(ChatRequest requestDto, RequestedSecret requestedSecret, ServerSentEventStreamEnd streamEnd, ModelRequestTracker requestTracker, CancellationToken token)
    {
        async Task<HttpRequestMessage> RequestBuilder()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "messages");
            request.Headers.Add("x-api-key", await this.DecryptAPIKey(requestedSecret));
            request.Headers.Add("anthropic-version", "2023-06-01");
            request.Content = new StringContent(JsonSerializer.Serialize(requestDto, JSON_SERIALIZER_OPTIONS), Encoding.UTF8, "application/json");
            return request;
        }

        return this.ReadServerSentEventsAsync("Anthropic", "messages call", RequestBuilder, streamEnd, requestTracker, token);
    }

    #pragma warning disable CS1998 // Async method lacks 'await' operators and will run synchronously
    /// <inheritdoc />
    public override async IAsyncEnumerable<ImageURL> StreamImageCompletion(Model imageModel, string promptPositive, string promptNegative = FilterOperator.String.Empty, ImageURL referenceImageURL = default, [EnumeratorCancellation] CancellationToken token = default)
    {
        yield break;
    }
    #pragma warning restore CS1998 // Async method lacks 'await' operators and will run synchronously
    
    /// <inheritdoc />
    public override Task<TranscriptionResult> TranscribeAudioAsync(Model transcriptionModel, string audioFilePath, SettingsManager settingsManager, CancellationToken token = default)
    {
        return Task.FromResult(TranscriptionResult.Failure());
    }
    
    /// <inheritdoc />
    public override Task<IReadOnlyList<IReadOnlyList<float>>> EmbedTextAsync(Model embeddingModel, SettingsManager settingsManager, string? apiKeyProvisional, CancellationToken token = default, params List<string> texts)
    {
        throw this.CreateEmbeddingsNotSupportedException();
    }

    /// <inheritdoc />
    public override async Task<ModelLoadResult> GetTextModels(string? apiKeyProvisional = null, CancellationToken token = default)
    {
        var result = await this.LoadModels(SecretStoreType.LLM_PROVIDER, apiKeyProvisional, token);
        return result with
        {
            //
            // What the API reports is the whole list: every model Anthropic still serves, deprecated
            // ones included, and none it retired, see https://platform.claude.com/docs/en/api/models/list,
            // read on 2026-12-26. So never add a model by hand here. Before a request, AI Studio
            // looks the selected model up in this list, and a retired one would pass that check, only
            // to fail at Anthropic.
            //
            // The models are still asked what they are made for: the route says nothing about that,
            // and Claude has not always been only something to talk to.
            //
            Models = [..result.Models.Where(model => model.IsChatModel(this.Provider))]
        };
    }

    /// <inheritdoc />
    public override Task<ModelLoadResult> GetImageModels(string? apiKeyProvisional = null, CancellationToken token = default)
    {
        return Task.FromResult(ModelLoadResult.FromModels([]));
    }
    
    /// <inheritdoc />
    public override Task<ModelLoadResult> GetEmbeddingModels(string? apiKeyProvisional = null, CancellationToken token = default)
    {
        return Task.FromResult(ModelLoadResult.FromModels([]));
    }
    
    /// <inheritdoc />
    public override Task<ModelLoadResult> GetTranscriptionModels(string? apiKeyProvisional = null, CancellationToken token = default)
    {
        return Task.FromResult(ModelLoadResult.FromModels([]));
    }
    #endregion

    private Task<ModelLoadResult> LoadModels(SecretStoreType storeType, string? apiKeyProvisional, CancellationToken token)
    {
        return this.LoadModelsResponse<AnthropicModelsResponse>(
            storeType,
            "models?limit=100",
            modelResponse => modelResponse.Data.Select(model => new Model(model.Id, model.DisplayName)),
            apiKeyProvisional,
            failureReasonSelector: (response, _) => response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => ModelLoadFailureReason.INVALID_OR_MISSING_API_KEY,
                HttpStatusCode.Forbidden => ModelLoadFailureReason.AUTHENTICATION_OR_PERMISSION_ERROR,
                HttpStatusCode.TooManyRequests => ModelLoadFailureReason.TOO_MANY_REQUESTS,
                _ => ModelLoadFailureReason.PROVIDER_UNAVAILABLE,
            },
            requestConfigurator: (request, secretKey) =>
            {
                request.Headers.Add("x-api-key", secretKey);
                request.Headers.Add("anthropic-version", "2023-06-01");
            },
            listingFactory: modelResponse => modelResponse.Data.Select(model => ModelListing.For(model.Id, model.ContextWindowTokens)),
            jsonSerializerOptions: JSON_SERIALIZER_OPTIONS, token: token);
    }
}