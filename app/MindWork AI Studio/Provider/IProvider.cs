using AIStudio.Chat;
using AIStudio.Settings;

namespace AIStudio.Provider;

/// <summary>
/// A common interface for all providers.
/// </summary>
public interface IProvider
{
    /// <summary>
    /// The provider type.
    /// </summary>
    public LLMProviders Provider { get; }
    
    /// <summary>
    /// The provider's ID.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// The ID of the configured provider instance.
    /// </summary>
    public string ConfiguredProviderId { get; }

    /// <summary>
    /// The provider's instance name. Useful for multiple instances of the same provider,
    /// e.g., to distinguish between different OpenAI API keys.
    /// </summary>
    public string InstanceName { get; }

    /// <summary>
    /// Whether messages to the user leave out which provider and which model this is, e.g., while the Model Comparison
    /// assistant must not reveal which model answers in a chat.
    /// </summary>
    /// <remarks>
    /// Set on the instance of one request, which Settings.Provider.CreateProvider creates anew every time, so that it
    /// never reaches another request. Messages read the names through NameForUser, TypeForUser, and ModelNameForUser.
    /// What a provider writes into its own error message can still name it; such a message reaches the user as it is.
    /// </remarks>
    public bool HidesIdentity { get; set; }

    /// <summary>
    /// The additional API parameters.
    /// </summary>
    public string AdditionalJsonApiParameters { get; }

    /// <summary>
    /// The tokenizer path associated with this provider configuration.
    /// </summary>
    public string TokenizerPath { get; }

    /// <summary>
    /// Whether this provider instance can load available models from the backend/API.
    /// This capability may differ by provider type, host, or modality.
    /// </summary>
    public bool HasModelLoadingCapability { get; }

    /// <summary>
    /// Describes this provider instance with the given model as configured provider settings.
    /// </summary>
    /// <remarks>
    /// Anything asking about model capabilities must go through this, because the expert
    /// capability overrides live on the settings object: a provider that builds its own settings
    /// instance without them silently ignores what the user configured.<br/><br/>
    /// Whoever decides something on behalf of a request asks with these as well, so that both come
    /// to the same answer. The RAG process, for instance, leaves the searching of the data sources
    /// to Semantic Search only when the request is going to offer that tool.
    /// </remarks>
    /// <param name="chatModel">The model to describe the provider with.</param>
    /// <returns>The settings of this provider instance with that model.</returns>
    public AIStudio.Settings.Provider CreateSettingsProvider(Model chatModel);

    /// <summary>
    /// Starts a chat completion stream.
    /// </summary>
    /// <param name="chatModel">The model to use for chat completion.</param>
    /// <param name="chatThread">The chat thread to continue.</param>
    /// <param name="settingsManager">The settings manager instance to use.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The chat completion stream.</returns>
    public IAsyncEnumerable<ContentStreamChunk> StreamChatCompletion(Model chatModel, ChatThread chatThread, SettingsManager settingsManager, CancellationToken token = default);
    
    /// <summary>
    /// Starts an image completion stream.
    /// </summary>
    /// <param name="imageModel">The model to use for image completion.</param>
    /// <param name="promptPositive">The positive prompt.</param>
    /// <param name="promptNegative">The negative prompt.</param>
    /// <param name="referenceImageURL">The reference image URL.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The image completion stream.</returns>
    public IAsyncEnumerable<ImageURL> StreamImageCompletion(Model imageModel, string promptPositive, string promptNegative = FilterOperator.String.Empty, ImageURL referenceImageURL = default, CancellationToken token = default);
    
    /// <summary>
    /// Transcribe an audio file.
    /// </summary>
    /// <param name="transcriptionModel">The model to use for transcription.</param>
    /// <param name="audioFilePath">The audio file path.</param>
    /// <param name="settingsManager">The settings manager instance to use.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>>The transcription result.</returns>
    public Task<TranscriptionResult> TranscribeAudioAsync(Model transcriptionModel, string audioFilePath, SettingsManager settingsManager, CancellationToken token = default);
        
    /// <summary>
    /// Embed a text file.
    /// </summary>
    /// <remarks>
    /// The cancellation token is not the last parameter, unlike everywhere else in this codebase:
    /// C# demands that a params parameter comes last, and every implementation inherits that order.
    /// </remarks>
    /// <param name="embeddingModel">The model to use for embedding.</param>
    /// <param name="settingsManager">The settings manager instance to use.</param>
    /// <param name="token">The cancellation token.</param>
    /// <param name="texts">A single string or a list of strings to embed.</param>
    /// <returns>>The embedded text as a single vector or as a list of vectors.</returns>
    public Task<IReadOnlyList<IReadOnlyList<float>>> EmbedTextAsync(Model embeddingModel, SettingsManager settingsManager, CancellationToken token = default, params List<string> texts);

    /// <summary>
    /// Embed texts with an API key the user is entering.
    /// </summary>
    /// <remarks>
    /// For a dialog which asks the embedding provider before the user saved it, e.g. whether it
    /// computes the vectors a data source has stored. The key goes through the same checks as a stored
    /// one. As for the other overload, the cancellation token cannot be the last parameter.
    /// </remarks>
    /// <param name="embeddingModel">The model to use for embedding.</param>
    /// <param name="settingsManager">The settings manager instance to use.</param>
    /// <param name="apiKeyProvisional">The API key the user is entering, an empty one for none, or null for the stored one.</param>
    /// <param name="token">The cancellation token.</param>
    /// <param name="texts">A single string or a list of strings to embed.</param>
    /// <returns>The embedded text as a single vector or as a list of vectors.</returns>
    public Task<IReadOnlyList<IReadOnlyList<float>>> EmbedTextAsync(Model embeddingModel, SettingsManager settingsManager, string? apiKeyProvisional, CancellationToken token = default, params List<string> texts);

    /// <summary>
    /// Load all possible text models that can be used with this provider.
    /// </summary>
    /// <param name="apiKeyProvisional">The provisional API key to use. Useful when the user is adding a new provider. When null, the stored API key is used.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The list of text models.</returns>
    public Task<ModelLoadResult> GetTextModels(string? apiKeyProvisional = null, CancellationToken token = default);

    /// <summary>
    /// Load all possible image models that can be used with this provider.
    /// </summary>
    /// <param name="apiKeyProvisional">The provisional API key to use. Useful when the user is adding a new provider. When null, the stored API key is used.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The list of image models.</returns>
    public Task<ModelLoadResult> GetImageModels(string? apiKeyProvisional = null, CancellationToken token = default);

    /// <summary>
    /// Load all possible embedding models that can be used with this provider.
    /// </summary>
    /// <param name="apiKeyProvisional">The provisional API key to use. Useful when the user is adding a new provider. When null, the stored API key is used.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The list of embedding models.</returns>
    public Task<ModelLoadResult> GetEmbeddingModels(string? apiKeyProvisional = null, CancellationToken token = default);
    
    /// <summary>
    /// Load all possible transcription models that can be used with this provider.
    /// </summary>
    /// <param name="apiKeyProvisional">The provisional API key to use. Useful when the user is adding a new provider. When null, the stored API key is used.</param>
    /// <param name="token">>The cancellation token.</param>
    /// <returns>>The list of transcription models.</returns>
    public Task<ModelLoadResult> GetTranscriptionModels(string? apiKeyProvisional = null, CancellationToken token = default);
}