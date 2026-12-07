using System.Runtime.CompilerServices;

using AIStudio.Chat;
using AIStudio.Models;
using AIStudio.Models.Hosting;
using AIStudio.Models.Live;
using AIStudio.Provider.OpenAI;
using AIStudio.Settings;

namespace AIStudio.Provider.Hetzner;

public sealed class ProviderHetzner() : BaseProvider(LLMProviders.HETZNER, new Uri("https://inference.hetzner.com/v1/"), ExternalHttpTrustPolicy.SYSTEM_TRUST_ONLY, LOGGER)
{
    private static readonly ILogger<ProviderHetzner> LOGGER = Program.LOGGER_FACTORY.CreateLogger<ProviderHetzner>();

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