using System.Net;
using System.Runtime.CompilerServices;

using AIStudio.Chat;
using AIStudio.Models;
using AIStudio.Models.Hosting;
using AIStudio.Models.Live;
using AIStudio.Provider.OpenAI;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Provider.Hetzner;

public sealed class ProviderHetzner() : BaseProvider(LLMProviders.HETZNER, new Uri("https://inference.hetzner.com/v1/"), ExternalHttpTrustPolicy.SYSTEM_TRUST_ONLY, LOGGER)
{
    /// <summary>
    /// What Hetzner says once an inference token has reached its spending limit.
    /// </summary>
    private const string SPENDING_LIMIT_REACHED = "token limit exceeded";

    private static readonly ILogger<ProviderHetzner> LOGGER = Program.LOGGER_FACTORY.CreateLogger<ProviderHetzner>();

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ProviderHetzner).Namespace, nameof(ProviderHetzner));

    /// <summary>
    /// Recognizes Hetzner's answer once an inference token has reached its spending limit.
    /// </summary>
    /// <remarks>
    /// Hetzner answers a full spending limit and too many requests alike, with the status 429 and
    /// "ResourceExhausted". Only the rest of the sentence tells them apart: "token limit exceeded"
    /// against "rate limit exceeded". Too many requests pass by themselves, so sending again later
    /// helps. A full spending limit stays full until the next month, and sending again would only
    /// keep the user waiting for minutes before they learn why.
    /// </remarks>
    /// <param name="value">A piece of the failed response: an error code, a message, or the body.</param>
    /// <returns>True, when this text says that the spending limit is reached.</returns>
    internal static bool HasReachedSpendingLimit(string? value) => value is not null && value.Contains(SPENDING_LIMIT_REACHED, StringComparison.OrdinalIgnoreCase);

    #region Overrides of BaseProvider

    /// <inheritdoc />
    protected override ProviderRequestFailureReason ClassifyProviderRequestFailure(HttpStatusCode statusCode, string responseBody)
    {
        if (statusCode is HttpStatusCode.TooManyRequests && HasReachedSpendingLimit(responseBody))
            return ProviderRequestFailureReason.INSUFFICIENT_QUOTA;

        return base.ClassifyProviderRequestFailure(statusCode, responseBody);
    }

    /// <inheritdoc />
    protected override ProviderRequestFailureReason ClassifyProviderRequestFailure(string? errorCode, string? errorType, string? errorMessage, string responseBody)
    {
        if (HasReachedSpendingLimit(errorCode) || HasReachedSpendingLimit(errorType) || HasReachedSpendingLimit(errorMessage))
            return ProviderRequestFailureReason.INSUFFICIENT_QUOTA;

        return base.ClassifyProviderRequestFailure(errorCode, errorType, errorMessage, responseBody);
    }

    /// <inheritdoc />
    protected override string GetProviderRequestFailureUserMessage(ProviderRequestFailureReason failureReason, ContextWindow contextWindow = default) => failureReason switch
    {
        ProviderRequestFailureReason.INSUFFICIENT_QUOTA => TA("Hetzner refuses further requests, because your inference token has reached its spending limit for this month. You can raise the limit of the token in the Hetzner Console."),
        _ => base.GetProviderRequestFailureUserMessage(failureReason, contextWindow)
    };

    #endregion

    #region Implementation of IProvider

    /// <inheritdoc />
    public override string Id => LLMProviders.HETZNER.SecretId;

    /// <inheritdoc />
    public override string InstanceName { get; set; } = "Hetzner";

    /// <inheritdoc />
    public override bool HasModelLoadingCapability => true;

    /// <inheritdoc />
    public override async IAsyncEnumerable<ContentStreamChunk> StreamChatCompletion(Model chatModel, ChatThread chatThread, SettingsManager settingsManager, [EnumeratorCancellation] CancellationToken token = default)
    {
        await foreach (var content in this.StreamOpenAICompatibleChatCompletion<ChatCompletionAPIRequest, ChatCompletionDeltaStreamLine, NoChatCompletionAnnotationStreamLine>(
                           "Hetzner",
                           chatModel,
                           chatThread,
                           settingsManager,
                           async (systemPrompt, apiParameters, tools) =>
                           {
                               var messages = await chatThread.Blocks.BuildMessagesUsingNestedImageUrlAsync(this.CreateSettingsProvider(chatModel));

                               return new ChatCompletionAPIRequest
                               {
                                   Model = chatModel.Id,
                                   Messages = [systemPrompt, ..messages],
                                   Stream = true,
                                   Tools = tools,
                                   AdditionalApiParameters = apiParameters
                               };
                           },
                           token: token))
            yield return content;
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
    public override async Task<IReadOnlyList<IReadOnlyList<float>>> EmbedTextAsync(Model embeddingModel, SettingsManager settingsManager, CancellationToken token = default, params List<string> texts)
    {
        var requestedSecret = await Program.RUST_SERVICE.GetAPIKey(this, SecretStoreType.EMBEDDING_PROVIDER);
        return await this.PerformStandardTextEmbeddingRequest(requestedSecret, embeddingModel, token: token, texts: texts);
    }

    /// <inheritdoc />
    public override Task<ModelLoadResult> GetTextModels(string? apiKeyProvisional = null, CancellationToken token = default)
    {
        return this.LoadModels(SecretStoreType.LLM_PROVIDER, model => model.IsChatModel(this.Provider), apiKeyProvisional, token);
    }

    /// <inheritdoc />
    public override Task<ModelLoadResult> GetImageModels(string? apiKeyProvisional = null, CancellationToken token = default)
    {
        return Task.FromResult(ModelLoadResult.FromModels([]));
    }

    /// <inheritdoc />
    public override Task<ModelLoadResult> GetEmbeddingModels(string? apiKeyProvisional = null, CancellationToken token = default)
    {
        return this.LoadModels(SecretStoreType.EMBEDDING_PROVIDER, model => model.IsEmbeddingModel(this.Provider), apiKeyProvisional, token);
    }

    /// <inheritdoc />
    public override Task<ModelLoadResult> GetTranscriptionModels(string? apiKeyProvisional = null, CancellationToken token = default)
    {
        return Task.FromResult(ModelLoadResult.FromModels([]));
    }

    #endregion

    /// <summary>
    /// Loads the models of one kind from Hetzner.
    /// </summary>
    /// <remarks>
    /// Hetzner serves chat and embedding models through one endpoint and states the window of each
    /// one. The windows are reported for every name in the list, the second names included: an
    /// instance somebody configured with one of those still needs to know its window.
    /// </remarks>
    /// <param name="storeType">The secret store to read the API key from.</param>
    /// <param name="isWantedKind">Decides whether a model belongs to the requested kind.</param>
    /// <param name="apiKeyProvisional">An API key which was not stored yet.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The models of the requested kind.</returns>
    private Task<ModelLoadResult> LoadModels(SecretStoreType storeType, Func<Model, bool> isWantedKind, string? apiKeyProvisional, CancellationToken token)
    {
        return this.LoadModelsResponse<HetznerModelsResponse>(
            storeType,
            "models",
            modelResponse => WithoutSecondNames(modelResponse.Data)
                .Select(model => new Model(model.Id, null))
                .Where(isWantedKind),
            apiKeyProvisional,
            listingFactory: modelResponse => modelResponse.Data.Select(model => ModelListing.For(model.Id, model.ContextWindowTokens)),
            token: token);
    }

    /// <summary>
    /// Leaves out the second names under which Hetzner lists some of its models.
    /// </summary>
    /// <remarks>
    /// Hetzner lists some models twice: once as the hub names them, "zai-org/GLM-5.3", and once as
    /// other gateways do, "z-ai/glm-5.3". Both names reach the same model. Two names are taken for
    /// one model when their organizations stand for the same vendor -- or are the same organization,
    /// where we know no vendor for it -- and the rest of the names differs in case only. Of each such
    /// group, the hub spelling stays: it is the one Hetzner documents as the model's ID, and the
    /// second names are written in lowercase throughout. Everything else keeps its place in the list.
    /// </remarks>
    /// <param name="models">The models as Hetzner listed them.</param>
    /// <returns>Every model once.</returns>
    internal static IEnumerable<HetznerModel> WithoutSecondNames(IEnumerable<HetznerModel> models) => models
        .GroupBy(model => PublisherAndModel(model.Id))
        .Select(names => names.OrderByDescending(model => model.Id.Any(char.IsUpper)).First());

    /// <summary>
    /// Says who published a model and which model it is, in a form in which a model's second name
    /// reads the same as its first.
    /// </summary>
    /// <param name="id">The model's ID as Hetzner listed it.</param>
    /// <returns>The publisher and the model, without case.</returns>
    private static string PublisherAndModel(string id)
    {
        var separatorIndex = id.IndexOf('/');
        if (separatorIndex is -1)
            return id.ToLowerInvariant();

        var organization = id[..separatorIndex];
        var vendor = HostNaming.VendorOfOrganization(organization);
        var publisher = vendor is ModelVendor.UNKNOWN ? organization.ToLowerInvariant() : vendor.ToString();
        return $"{publisher}/{id[(separatorIndex + 1)..].ToLowerInvariant()}";
    }
}