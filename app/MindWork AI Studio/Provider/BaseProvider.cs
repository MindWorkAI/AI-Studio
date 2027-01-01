using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Models;
using AIStudio.Models.Live;
using AIStudio.Provider.OpenAI;
using AIStudio.Provider.SelfHosted;
using AIStudio.Settings;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;
using AIStudio.Tools.MIME;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Validation;

using Host = AIStudio.Provider.SelfHosted.Host;

namespace AIStudio.Provider;

/// <summary>
/// The base class for all providers.
/// </summary>
public abstract class BaseProvider : IProvider, ISecretId
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(BaseProvider).Namespace, nameof(BaseProvider));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(BaseProvider).Namespace, nameof(BaseProvider));
    
    /// <summary>
    /// The HTTP client to use it for all requests.
    /// </summary>
    protected readonly HttpClient HttpClient;
    
    /// <summary>
    /// The logger to use.
    /// </summary>
    private readonly ILogger logger;

    /// <summary>
    /// Whether the requests of this provider carry the User-Agent of AI Studio, see AppUserAgent.
    /// </summary>
    private readonly bool sharesFeatureUsage;

    protected static readonly JsonSerializerOptions JSON_SERIALIZER_OPTIONS = ProviderJsonOptions.OPTIONS;

    /// <summary>
    /// The status with which Anthropic says that it is overloaded, and for which .NET has no name.
    /// </summary>
    private const HttpStatusCode OVERLOADED = (HttpStatusCode)529;

    /// <summary>
    /// Constructor for the base provider.
    /// </summary>
    /// <param name="provider">The provider enum value.</param>
    /// <param name="baseUri">The base URI for the provider.</param>
    /// <param name="trustPolicy">The trust policy for external HTTPS requests to this provider.</param>
    /// <param name="logger">The logger to use.</param>
    protected BaseProvider(LLMProviders provider, Uri baseUri, ExternalHttpTrustPolicy trustPolicy, ILogger logger)
    {
        this.logger = logger;
        this.Provider = provider;
        this.BaseUri = baseUri;
        this.HttpClient = ExternalHttpClientTimeout.CreateHttpClient(baseUri, trustPolicy);

        //
        // Decided once per provider, so that all requests of one provider agree. As the default header
        // of the client, the User-Agent reaches every request: transcriptions, embeddings, and model
        // lists name the app this way, while chat requests additionally name their component, see
        // StreamOpenAICompatibleChatCompletion. The settings are read the same way the client above
        // reads its timeout:
        //
        this.sharesFeatureUsage = AppUserAgent.IsAllowedFor(provider, Program.SERVICE_PROVIDER.GetRequiredService<SettingsManager>());
        if (this.sharesFeatureUsage)
            AppUserAgent.Apply(this.HttpClient);
    }
    
    #region Handling of IProvider, which all providers must implement
    
    /// <inheritdoc />
    public LLMProviders Provider { get; }

    /// <summary>
    /// The base URI for all relative provider requests.
    /// </summary>
    public Uri BaseUri { get; }
    
    /// <inheritdoc />
    public abstract string Id { get; }

    /// <inheritdoc />
    public string ConfiguredProviderId { get; init; } = string.Empty;
    
    /// <inheritdoc />
    public abstract string InstanceName { get; set; }

    /// <inheritdoc />
    public bool HidesIdentity { get; set; }

    /// <inheritdoc />
    public string AdditionalJsonApiParameters { get; init; } = string.Empty;

    internal ProviderCapabilityOverrides? CapabilityOverrides { get; set; }

    /// <summary>
    /// Whether this instance loads its model lists on its own, without anybody waiting for them.
    /// </summary>
    /// <remarks>
    /// The app loads model lists in the background to learn the context windows the providers state,
    /// e.g., right after it started. A provider which does not answer then is something nobody asked
    /// about, so a timeout goes to the log only instead of in front of the user. Everything else the
    /// load does, such as reporting the windows, stays the same.
    /// </remarks>
    internal bool LoadsModelsQuietly { get; set; }

    /// <summary>
    /// Tells the time and waits between two attempts of a request.
    /// </summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <inheritdoc />
    public string TokenizerPath { get; init; } = string.Empty;

    /// <inheritdoc />
    public abstract bool HasModelLoadingCapability { get; }

    /// <inheritdoc />
    public abstract IAsyncEnumerable<ContentStreamChunk> StreamChatCompletion(Model chatModel, ChatThread chatThread, SettingsManager settingsManager, CancellationToken token = default);
    
    /// <inheritdoc />
    public abstract IAsyncEnumerable<ImageURL> StreamImageCompletion(Model imageModel, string promptPositive, string promptNegative = FilterOperator.String.Empty, ImageURL referenceImageURL = default, CancellationToken token = default);
    
    /// <inheritdoc />
    public abstract Task<TranscriptionResult> TranscribeAudioAsync(Model transcriptionModel, string audioFilePath, SettingsManager settingsManager, CancellationToken token = default);
    
    /// <inheritdoc />
    public Task<IReadOnlyList<IReadOnlyList<float>>> EmbedTextAsync(Model embeddingModel, SettingsManager settingsManager, CancellationToken token = default, params List<string> texts) => this.EmbedTextAsync(embeddingModel, settingsManager, null, token, texts);

    /// <inheritdoc />
    public abstract Task<IReadOnlyList<IReadOnlyList<float>>> EmbedTextAsync(Model embeddingModel, SettingsManager settingsManager, string? apiKeyProvisional, CancellationToken token = default, params List<string> texts);

    /// <inheritdoc />
    public abstract Task<ModelLoadResult> GetTextModels(string? apiKeyProvisional = null, CancellationToken token = default);
    
    /// <inheritdoc />
    public abstract Task<ModelLoadResult> GetImageModels(string? apiKeyProvisional = null, CancellationToken token = default);
    
    /// <inheritdoc />
    public abstract Task<ModelLoadResult> GetEmbeddingModels(string? apiKeyProvisional = null, CancellationToken token = default);

    /// <inheritdoc />
    public abstract Task<ModelLoadResult> GetTranscriptionModels(string? apiKeyProvisional = null, CancellationToken token = default);
    
    #endregion
    
    /// <summary>
    /// Whether this provider was imported from an enterprise configuration plugin.
    /// </summary>
    public bool IsEnterpriseConfiguration { get; init; }

    #region Implementation of ISecretId

    public string SecretId => this.IsEnterpriseConfiguration ? $"{ISecretId.ENTERPRISE_KEY_PREFIX}::{this.Id}" : this.Id;

    public string SecretName => this.InstanceName;

    #endregion

    protected static ModelLoadResult SuccessfulModelLoadResult(IEnumerable<Model> models) => ModelLoadResult.FromModels(models);

    protected static ModelLoadResult FailedModelLoadResult(ModelLoadFailureReason failureReason, string? technicalDetails = null) => ModelLoadResult.Failure(failureReason, technicalDetails);

    /// <summary>
    /// The result of loading the models with a key which cannot be sent, so that nothing was requested.
    /// </summary>
    protected static ModelLoadResult UnusableAPIKeyModelLoadResult() => FailedModelLoadResult(ModelLoadFailureReason.INVALID_API_KEY_CHARACTERS, "The API key contains a character which an HTTP header cannot carry.");

    protected bool IsTimeoutException(Exception exception, CancellationToken token = default)
    {
        if (token.IsCancellationRequested)
            return false;

        return ExternalHttpClientTimeout.IsTimeoutException(exception, token);
    }

    protected Task SendTimeoutError(string action) => MessageBus.INSTANCE.SendError(new(
        AppIcons.TIMEOUT,
        string.Format(
            TA("The request to the LLM provider '{0}' (type={1}) timed out after {2} while {3}. Please try again or check whether the provider is still responding."),
            this.InstanceName,
            this.Provider,
            ExternalHttpClientTimeout.GetTimeoutDescription(),
            action)));

    /// <summary>
    /// Tells the user that loading the model list timed out, unless nobody is waiting for it.
    /// </summary>
    /// <remarks>
    /// Every model list goes through here when it times out, see LoadsModelsQuietly.
    /// </remarks>
    protected Task SendModelLoadTimeoutError() => this.LoadsModelsQuietly ? Task.CompletedTask : this.SendTimeoutError("loading the available models");

    /// <summary>
    /// Gets the API key for loading the models: the one the user is entering, or else the stored one.
    /// </summary>
    /// <remarks>
    /// Either is checked before it goes into a header. A key which the header cannot carry would
    /// otherwise fail in the HTTP stack, with a message nobody understands.
    /// </remarks>
    /// <param name="storeType">Where the stored key is kept.</param>
    /// <param name="apiKeyProvisional">The key the user is entering and did not store yet, or null for the stored one.</param>
    /// <param name="isTryingSecret">Whether a missing key is fine, so that the keyring logs no error for it.</param>
    /// <returns>The key without the whitespace around it, or whether it cannot be sent.</returns>
    protected async Task<ModelLoadingSecretKey> GetModelLoadingSecretKey(SecretStoreType storeType, string? apiKeyProvisional = null, bool isTryingSecret = false)
    {
        var key = apiKeyProvisional;
        if (key is null)
        {
            var requestedSecret = await Program.RUST_SERVICE.GetAPIKey(this, storeType, isTrying: isTryingSecret);
            if (!requestedSecret.Success)
                return ModelLoadingSecretKey.NONE;

            key = await requestedSecret.Secret.Decrypt(Program.ENCRYPTION);
        }

        var issue = APIKeyValidation.Check(key);
        if (!issue.IsProblem)
            return new(APIKeyValidation.Normalize(key), false);

        this.logger.LogWarning("The API key for loading the models of '{ProviderInstanceName}' (provider={ProviderType}) contains a character which an API key cannot contain ({IssueKind}). The models were not requested.", this.InstanceName, this.Provider, issue.Kind);
        return ModelLoadingSecretKey.UNUSABLE;
    }

    /// <summary>
    /// Gets the API key for an embedding request: the one the user is entering, or else the stored one.
    /// </summary>
    /// <remarks>
    /// A key the user is entering takes the way of a stored one, so that DecryptAPIKey checks it alike
    /// before it goes into a header. An empty one means no key, as for loading the models, cf.
    /// GetModelLoadingSecretKey: a self-hosted server then gets no header, and every other provider
    /// fails as without a key.
    /// </remarks>
    /// <param name="apiKeyProvisional">The key the user is entering and did not store yet, or null for the stored one.</param>
    /// <param name="isTryingSecret">Whether a missing stored key is fine, so that the keyring logs no error for it.</param>
    /// <returns>The key as the keyring would return it.</returns>
    protected async Task<RequestedSecret> GetEmbeddingSecret(string? apiKeyProvisional, bool isTryingSecret = false)
    {
        if (apiKeyProvisional is null)
            return await Program.RUST_SERVICE.GetAPIKey(this, SecretStoreType.EMBEDDING_PROVIDER, isTrying: isTryingSecret);

        if (string.IsNullOrWhiteSpace(apiKeyProvisional))
            return new RequestedSecret(false, new EncryptedText(string.Empty), string.Empty);

        return new RequestedSecret(true, await apiKeyProvisional.Encrypt(Program.ENCRYPTION), string.Empty);
    }

    /// <summary>
    /// Decrypts a stored API key for the header of a request.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every stored key which goes into a header goes through here, so that a key with a character
    /// the header cannot carry never reaches the HTTP stack: its messages about such keys mean
    /// nothing to the user, and some of them even quote the key. Such a key was stored before AI
    /// Studio checked keys, or it reached the keyring some other way. The request then fails with a
    /// ProviderRequestException, which tells the user to enter the key again. APIKeyHeaderTests
    /// checks that no provider decrypts a key on its own.
    /// </para>
    /// <para>
    /// A key which is empty without the whitespace around it fails as a missing key: a header with
    /// an empty key would only earn a rejection from the provider.
    /// </para>
    /// </remarks>
    /// <param name="requestedSecret">The stored key as the keyring returned it.</param>
    /// <returns>The key without the whitespace around it.</returns>
    protected async Task<string> DecryptAPIKey(RequestedSecret requestedSecret)
    {
        var key = await requestedSecret.Secret.Decrypt(Program.ENCRYPTION);
        var issue = APIKeyValidation.Check(key);
        if (issue.IsProblem)
        {
            this.logger.LogWarning("The stored API key of '{ProviderInstanceName}' (provider={ProviderType}) contains a character which an API key cannot contain ({IssueKind}). The request was not sent.", this.InstanceName, this.Provider, issue.Kind);
            throw new ProviderRequestException(ProviderRequestFailureReason.INVALID_API_KEY_CHARACTERS, this.GetProviderRequestFailureUserMessage(ProviderRequestFailureReason.INVALID_API_KEY_CHARACTERS));
        }

        var headerValue = APIKeyValidation.Normalize(key);
        if (headerValue.Length is 0)
            throw new ProviderRequestException(ProviderRequestFailureReason.INVALID_OR_MISSING_API_KEY, this.GetProviderRequestFailureUserMessage(ProviderRequestFailureReason.INVALID_OR_MISSING_API_KEY));

        return headerValue;
    }

    protected static ModelLoadFailureReason GetDefaultModelLoadFailureReason(HttpResponseMessage response) => response.StatusCode switch
    {
        HttpStatusCode.Unauthorized => ModelLoadFailureReason.INVALID_OR_MISSING_API_KEY,
        HttpStatusCode.Forbidden => ModelLoadFailureReason.AUTHENTICATION_OR_PERMISSION_ERROR,
        HttpStatusCode.TooManyRequests => ModelLoadFailureReason.TOO_MANY_REQUESTS,
        
        _ => ModelLoadFailureReason.PROVIDER_UNAVAILABLE,
    };

    protected ModelLoadFailureReason GetModelLoadFailureReason(HttpResponseMessage response, string responseBody) => this.ClassifyProviderRequestFailure(response.StatusCode, responseBody) switch
    {
        ProviderRequestFailureReason.INSUFFICIENT_QUOTA => ModelLoadFailureReason.INSUFFICIENT_QUOTA,
        ProviderRequestFailureReason.TOO_MANY_REQUESTS => ModelLoadFailureReason.TOO_MANY_REQUESTS,
        _ => GetDefaultModelLoadFailureReason(response),
    };

    protected async Task<ModelLoadResult> LoadModelsResponse<TResponse>(SecretStoreType storeType,
        string requestPath,
        Func<TResponse, IEnumerable<Model>> modelFactory,
        string? apiKeyProvisional = null,
        Func<HttpResponseMessage, string, ModelLoadFailureReason>? failureReasonSelector = null,
        Action<HttpRequestMessage, string>? requestConfigurator = null,
        JsonSerializerOptions? jsonSerializerOptions = null,
        bool isTryingSecret = false,
        Func<TResponse, IEnumerable<ModelListing>>? listingFactory = null,
        CancellationToken token = default)
    {
        var secretKey = await this.GetModelLoadingSecretKey(storeType, apiKeyProvisional, isTryingSecret);
        if (secretKey.IsUnusable)
            return UnusableAPIKeyModelLoadResult();

        if (string.IsNullOrWhiteSpace(secretKey.Key) && !isTryingSecret)
            return FailedModelLoadResult(ModelLoadFailureReason.INVALID_OR_MISSING_API_KEY, "No API key available for model loading.");

        using var request = new HttpRequestMessage(HttpMethod.Get, requestPath);
        if (requestConfigurator is not null)
            requestConfigurator(request, secretKey.Key ?? string.Empty);
        else if (!string.IsNullOrWhiteSpace(secretKey.Key))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secretKey.Key);

        try
        {
            using var response = await this.HttpClient.SendAsync(request, token);
            var responseBody = await response.Content.ReadAsStringAsync(token);
            if (!response.IsSuccessStatusCode)
            {
                var failureReason = failureReasonSelector?.Invoke(response, responseBody) ?? this.GetModelLoadFailureReason(response, responseBody);
                this.logger.LogError("Model loading request failed with status code {ResponseStatusCode} (message = '{ResponseReasonPhrase}', error body = '{ErrorBody}').", response.StatusCode, response.ReasonPhrase, responseBody);
                return FailedModelLoadResult(failureReason, $"Status={(int)response.StatusCode} {response.ReasonPhrase}; Body='{responseBody}'");
            }

            try
            {
                var parsedResponse = JsonSerializer.Deserialize<TResponse>(responseBody, jsonSerializerOptions ?? JSON_SERIALIZER_OPTIONS);
                if (parsedResponse is null)
                    return FailedModelLoadResult(ModelLoadFailureReason.INVALID_RESPONSE, "Model list response could not be deserialized.");

                //
                // What the list stated about the models, read before anything is filtered out of
                // it: a model left out below as an embedding model is still a model somebody may
                // have configured this instance with, and a list like this one is the only place
                // its window is ever stated. Only pass a whole list in here -- reporting a part of
                // one would tell the app that everything left out has stopped existing.
                //
                if (listingFactory is not null)
                    ListedModels.Shared.Report(this.ConfiguredProviderId, listingFactory(parsedResponse));

                return SuccessfulModelLoadResult(modelFactory(parsedResponse));
            }
            catch (Exception e)
            {
                return FailedModelLoadResult(ModelLoadFailureReason.INVALID_RESPONSE, e.Message);
            }
        }
        catch (Exception e) when (this.IsTimeoutException(e, token))
        {
            await this.SendModelLoadTimeoutError();
            this.logger.LogError(e, "Timed out while loading models from provider '{ProviderInstanceName}' (provider={ProviderType}).", this.InstanceName, this.Provider);
            return FailedModelLoadResult(ModelLoadFailureReason.PROVIDER_UNAVAILABLE, e.Message);
        }
    }

    /// <summary>
    /// Says what a failed request means for the user.
    /// </summary>
    /// <remarks>
    /// The window is only ever known where the caller knows which model the request was for, which
    /// is why it is optional rather than a second required argument: most failures say nothing
    /// about a length and need no number to explain themselves.
    /// </remarks>
    /// <param name="failureReason">Why the request failed.</param>
    /// <param name="contextWindow">What the model reads, where that is known.</param>
    /// <returns>The message to show, or an empty string when we have nothing to say.</returns>
    protected virtual string GetProviderRequestFailureUserMessage(ProviderRequestFailureReason failureReason, ContextWindow contextWindow = default) => failureReason switch
    {
        ProviderRequestFailureReason.TOO_MANY_REQUESTS => TA("The provider rejected the request because too many requests were sent. Please wait a moment and try again."),
        ProviderRequestFailureReason.INVALID_OR_MISSING_API_KEY => string.Format(TA("The API key for the provider '{0}' is missing or was rejected. Please check the key in the settings."), this.NameForUser),
        ProviderRequestFailureReason.INVALID_API_KEY_CHARACTERS => APIKeyValidation.GetUnusableKeyMessage(this.NameForUser),
        ProviderRequestFailureReason.AUTHENTICATION_OR_PERMISSION_ERROR => string.Format(TA("The provider '{0}' refused the request. Your account might not be allowed to use the selected model, or the provider might not serve your region."), this.NameForUser),
        ProviderRequestFailureReason.PROVIDER_UNAVAILABLE => string.Format(TA("The provider '{0}' could not be reached. Please check whether it is running and reachable, then try again."), this.NameForUser),
        ProviderRequestFailureReason.MODEL_NOT_FOUND => string.Format(TA("The provider '{0}' does not know the selected model. Please select another model."), this.NameForUser),
        //
        // Naming the number is the whole point of knowing it: "too long" leaves the user guessing
        // by how much, while the window turns the next step into arithmetic. Where nobody knows the
        // window, no number is invented -- the sentence below says the same thing without one.
        //
        // Written out in full rather than shortened the way the chat shortens it. The sentence ends
        // by asking the user to set a chunk size, and 32.77k is not a number anybody types into a
        // field. A provider which hides its identity names no number either, since the window tells models apart.
        //
        ProviderRequestFailureReason.CONTEXT_LENGTH_EXCEEDED when contextWindow.IsKnown && !this.HidesIdentity =>string.Format(TA("The text was longer than the selected model accepts, which is {0} tokens. Please select a model which takes longer texts, or reduce the chunk size of the data source."), contextWindow.DefaultTokens.ToString("N0", I18N.I.Culture)),
        ProviderRequestFailureReason.CONTEXT_LENGTH_EXCEEDED => TA("The text was longer than the selected model accepts. Please select a model which takes longer texts, or reduce the chunk size of the data source."),
        ProviderRequestFailureReason.TOOLS_NOT_SUPPORTED => string.Format(TA("The selected model is not able to use tools. Please select a model which can, or open the settings of the provider '{0}', show its expert settings, and switch the function calling capability off there."), this.NameForUser),
        ProviderRequestFailureReason.EMBEDDINGS_NOT_SUPPORTED => string.Format(TA("The provider '{0}' cannot create embeddings. Please select a provider which offers an embedding model."), this.NameForUser),
        ProviderRequestFailureReason.INVALID_RESPONSE => string.Format(TB("The provider '{0}' sent an answer AI Studio was not able to read."), this.NameForUser),
        _ => string.Empty,
    };

    /// <summary>
    /// Builds the failure a provider reports when it offers no embeddings at all.
    /// </summary>
    /// <remarks>
    /// Such a provider used to answer with an empty list, which the caller was not able to tell
    /// apart from a provider which simply produced nothing this time. Saying it outright is what
    /// lets the user go and pick a provider which can do the job.
    /// </remarks>
    protected ProviderRequestException CreateEmbeddingsNotSupportedException() => new(ProviderRequestFailureReason.EMBEDDINGS_NOT_SUPPORTED,
        this.GetProviderRequestFailureUserMessage(ProviderRequestFailureReason.EMBEDDINGS_NOT_SUPPORTED));

    /// <summary>
    /// Builds the failure of an embedding request the provider answered with an error.
    /// </summary>
    /// <remarks>
    /// Shared with the providers which talk to an embedding endpoint of their own: what the user
    /// needs to know does not depend on which route the request took.
    /// </remarks>
    protected ProviderRequestException CreateEmbeddingRequestException(HttpStatusCode statusCode, string reasonPhrase, string responseBody, Model embeddingModel)
    {
        //
        // What the rules know about this model, corrected by whatever this installation reported
        // about it. That is the same walk a configured chat provider takes, minus the expert
        // settings: an embedding provider has none, so there is nothing above the two to ask.
        //
        var stated = this.Provider.GetModelProfile(embeddingModel);
        var contextWindow = ListedModels.Shared.Of(this.ConfiguredProviderId, embeddingModel.Id).ApplyTo(stated).Context;

        var failureReason = this.ClassifyEmbeddingRequestFailure(statusCode, responseBody);
        var userMessage = this.GetProviderRequestFailureUserMessage(failureReason, contextWindow);

        // We know nothing about this failure, so we pass on what the provider said about it:
        if (string.IsNullOrWhiteSpace(userMessage))
        {
            var providerMessage = ReadProviderErrorMessage(responseBody);
            userMessage = string.IsNullOrWhiteSpace(providerMessage)
                ? string.Format(TB("The provider '{0}' rejected the embedding request with the status code {1}."), this.NameForUser, (int)statusCode)
                : string.Format(TB("The provider '{0}' reported an error: {1}"), this.NameForUser, providerMessage);
        }

        return new(failureReason, userMessage, statusCode, reasonPhrase, responseBody);
    }

    /// <summary>
    /// Builds the failure of an embedding request which did not get an answer at all.
    /// </summary>
    /// <param name="exception">What went wrong while the request was on its way.</param>
    /// <param name="isTimeout">Whether the provider took longer than we were willing to wait.</param>
    protected ProviderRequestException CreateEmbeddingRequestException(Exception exception, bool isTimeout)
    {
        if (isTimeout)
            return new(ProviderRequestFailureReason.PROVIDER_UNAVAILABLE, this.GetProviderRequestFailureUserMessage(ProviderRequestFailureReason.PROVIDER_UNAVAILABLE), responseBody: exception.Message);

        return new(ProviderRequestFailureReason.UNKNOWN, string.Format(TB("The embedding request to the provider '{0}' failed: {1}"), this.NameForUser, exception.Message), responseBody: exception.Message);
    }

    /// <summary>
    /// Classifies why an embedding request failed.
    /// </summary>
    /// <remarks>
    /// Kept apart from the chat classification on purpose. The chat path turns most failures into
    /// a message and carries on, so classifying more cases there would change what every user
    /// sees. The embedding path has no such fallback: it either produces vectors or it fails, and
    /// then the caller has to be able to say why.
    /// </remarks>
    private ProviderRequestFailureReason ClassifyEmbeddingRequestFailure(HttpStatusCode statusCode, string responseBody)
    {
        //
        // Whatever the shared classification recognizes wins: it knows what a provider says about
        // quota and rate limits, and several providers refine it for their own error format.
        //
        var sharedFailureReason = this.ClassifyProviderRequestFailure(statusCode, responseBody);
        if (sharedFailureReason is not ProviderRequestFailureReason.NONE)
            return sharedFailureReason;

        return statusCode switch
        {
            HttpStatusCode.Unauthorized => ProviderRequestFailureReason.INVALID_OR_MISSING_API_KEY,
            HttpStatusCode.Forbidden => ProviderRequestFailureReason.AUTHENTICATION_OR_PERMISSION_ERROR,
            HttpStatusCode.NotFound => ProviderRequestFailureReason.MODEL_NOT_FOUND,
            HttpStatusCode.RequestEntityTooLarge => ProviderRequestFailureReason.CONTEXT_LENGTH_EXCEEDED,
            HttpStatusCode.BadRequest when IsContextLengthFailure(responseBody) => ProviderRequestFailureReason.CONTEXT_LENGTH_EXCEEDED,
            HttpStatusCode.RequestTimeout or HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout => ProviderRequestFailureReason.PROVIDER_UNAVAILABLE,
            _ => ProviderRequestFailureReason.UNKNOWN,
        };
    }

    /// <summary>
    /// Recognizes the answer a provider gives when the text was longer than the model accepts.
    /// </summary>
    /// <remarks>
    /// There is no common error code for this. What the answers have in common is that they talk
    /// about the context and about tokens, which is the same hint the chat path goes by.
    /// </remarks>
    private static bool IsContextLengthFailure(string responseBody) =>
        responseBody.Contains("context", StringComparison.InvariantCultureIgnoreCase) &&
        responseBody.Contains("token", StringComparison.InvariantCultureIgnoreCase);

    protected virtual ProviderRequestFailureReason ClassifyProviderRequestFailure(HttpStatusCode statusCode, string responseBody)
    {
        if (statusCode is HttpStatusCode.BadRequest && IsToolsNotSupportedFailure(responseBody))
            return ProviderRequestFailureReason.TOOLS_NOT_SUPPORTED;

        if (statusCode is not HttpStatusCode.TooManyRequests)
            return ProviderRequestFailureReason.NONE;

        return ProviderRequestFailureReason.TOO_MANY_REQUESTS;
    }

    protected virtual ProviderRequestFailureReason ClassifyProviderRequestFailure(string? errorCode, string? errorType, string? errorMessage, string responseBody)
    {
        if (IsTooManyRequestsError(errorCode) || IsTooManyRequestsError(errorType) || IsTooManyRequestsError(errorMessage))
            return ProviderRequestFailureReason.TOO_MANY_REQUESTS;

        //
        // Some providers do not refuse the request outright, they open the stream and put the
        // refusal into the first event. It is the same failure, so it gets the same answer:
        //
        if (IsToolsNotSupportedFailure(errorMessage) || IsToolsNotSupportedFailure(responseBody))
            return ProviderRequestFailureReason.TOOLS_NOT_SUPPORTED;

        return ProviderRequestFailureReason.NONE;
    }

    //
    // The words a provider uses for the ability to call tools, and the words it uses to deny an
    // ability. Neither list is complete, and neither can be: every provider words this in its own
    // way. Ollama says "<model> does not support tools", Mistral "Function calling is not enabled
    // for this model", others again something else. What they have in common is one word from each
    // of these two lists.
    //
    private static readonly string[] TOOL_CALLING_WORDS = ["tool", "function call", "function_call", "function-call", "functions"];

    private static readonly string[] ABILITY_DENIALS = ["not support", "unsupported", "not enabled", "not available", "not allowed", "not capable", "no support", "not implemented"];

    //
    // How far apart the two words may stand and still be read as one statement. The distance is
    // what makes the check trustworthy: a provider which quotes the failed request back sends our
    // whole tool list along with the error, so the word "tool" is then in the body no matter what
    // actually went wrong. A denial elsewhere in such a body says nothing about tool calling.
    //
    private const int TOOL_DENIAL_MAX_DISTANCE = 60;

    /// <summary>
    /// Recognizes the answer a provider gives when the model cannot use the tools we offered it.
    /// </summary>
    /// <remarks>
    /// There is no error code for this either, which is why this reads the wording like the
    /// context length check above does. AI Studio needs to recognize it because it assumes tool
    /// calling for models it does not know: without this, the user would see nothing but the raw
    /// provider message and no hint at what to do about it.
    /// </remarks>
    /// <param name="responseBody">What the provider said about the failure.</param>
    /// <returns>True, when the provider denied the ability to call tools.</returns>
    private static bool IsToolsNotSupportedFailure(string? responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
            return false;

        foreach (var denial in ABILITY_DENIALS)
        {
            var denialIndex = responseBody.IndexOf(denial, StringComparison.OrdinalIgnoreCase);
            while (denialIndex is not -1)
            {
                if (MentionsToolCallingNearby(responseBody, denialIndex, denial.Length))
                    return true;

                // The same denial may appear again later in the body, next to the tool words:
                denialIndex = responseBody.IndexOf(denial, denialIndex + 1, StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }

    private static bool MentionsToolCallingNearby(string responseBody, int denialIndex, int denialLength)
    {
        var windowStart = Math.Max(0, denialIndex - TOOL_DENIAL_MAX_DISTANCE);
        var windowEnd = Math.Min(responseBody.Length, denialIndex + denialLength + TOOL_DENIAL_MAX_DISTANCE);
        var window = responseBody.AsSpan(windowStart, windowEnd - windowStart);

        foreach (var word in TOOL_CALLING_WORDS)
            if (window.Contains(word, StringComparison.OrdinalIgnoreCase))
                return true;

        return false;
    }

    private static bool IsTooManyRequestsError(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        return value.Equals("rate_limit_exceeded", StringComparison.OrdinalIgnoreCase) ||
               value.Equals("too_many_requests", StringComparison.OrdinalIgnoreCase) ||
               value.Equals("too_many_request", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("too many requests", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("rate limit", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("rate_limit", StringComparison.OrdinalIgnoreCase) ||
               value.Contains("throttl", StringComparison.OrdinalIgnoreCase);
    }

    private bool TryCreateProviderRequestExceptionFromStreamLine(string providerName, string line, out ProviderRequestException exception)
    {
        exception = new();

        if (!TryGetServerSentEventData(line, out var jsonData))
            return false;

        jsonData = jsonData.Trim();
        if (string.IsNullOrWhiteSpace(jsonData) || jsonData is "[DONE]")
            return false;

        try
        {
            using var document = JsonDocument.Parse(jsonData);
            var root = document.RootElement;
            if (!IsProviderStreamFailure(root))
                return false;

            var eventType = TryGetString(root, "type");
            TryGetProviderStreamError(root, out var errorCode, out var errorType, out var errorMessage);
            var failureReason = this.ClassifyProviderRequestFailure(errorCode, errorType, errorMessage, jsonData);
            var userMessage = this.GetProviderRequestFailureUserMessage(failureReason);
            if (string.IsNullOrWhiteSpace(userMessage))
            {
                userMessage = string.IsNullOrWhiteSpace(errorMessage)
                    ? string.Format(TB("The provider '{0}' reported an error while streaming the response."), this.NameForUser)
                    : string.Format(TB("The provider '{0}' reported an error: {1}"), this.NameForUser, errorMessage);
            }

            this.logger.LogError("The {ProviderName} stream returned an error for provider '{ProviderInstanceName}' (provider={ProviderType}). EventType={StreamEventType}, ErrorCode={ErrorCode}, ErrorType={ErrorType}, ErrorMessage='{ErrorMessage}', Body='{ErrorBody}'", providerName, this.InstanceName, this.Provider, eventType, errorCode, errorType, errorMessage, jsonData);
            exception = new ProviderRequestException(failureReason, userMessage, responseBody: jsonData);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryGetServerSentEventData(string line, out string data)
    {
        const string DATA_PREFIX = "data:";
        data = string.Empty;

        if (!line.StartsWith(DATA_PREFIX, StringComparison.InvariantCulture))
            return false;

        data = line[DATA_PREFIX.Length..];
        if (data.StartsWith(' '))
            data = data[1..];

        return true;
    }

    private static bool IsProviderStreamFailure(JsonElement root)
    {
        var eventType = TryGetString(root, "type");
        if (eventType is not null && (
                eventType.Equals("error", StringComparison.OrdinalIgnoreCase) ||
                eventType.Equals("response.error", StringComparison.OrdinalIgnoreCase) ||
                eventType.Equals("response.failed", StringComparison.OrdinalIgnoreCase)))
            return true;

        if (HasObjectProperty(root, "error"))
            return true;

        if (IsTooManyRequestsError(TryGetString(root, "code")) ||
            IsTooManyRequestsError(TryGetString(root, "type")) ||
            IsTooManyRequestsError(TryGetString(root, "message")))
            return true;

        if (TryGetString(root, "message") is not null &&
            (TryGetString(root, "code") is not null || TryGetString(root, "type") is not null) &&
            !root.TryGetProperty("choices", out _) &&
            !root.TryGetProperty("delta", out _))
            return true;

        if (!root.TryGetProperty("response", out var responseElement) || responseElement.ValueKind is not JsonValueKind.Object)
            return false;

        if (HasObjectProperty(responseElement, "error"))
            return true;

        var responseStatus = TryGetString(responseElement, "status");
        return responseStatus is not null && responseStatus.Equals("failed", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasObjectProperty(JsonElement element, string propertyName)
    {
        return element.ValueKind is JsonValueKind.Object &&
               element.TryGetProperty(propertyName, out var propertyElement) &&
               propertyElement.ValueKind is JsonValueKind.Object;
    }

    private static void TryGetProviderStreamError(JsonElement root, out string? errorCode, out string? errorType, out string? errorMessage)
    {
        errorCode = null;
        errorType = null;
        errorMessage = null;

        if (TryGetErrorElement(root, out var errorElement))
        {
            errorCode = TryGetString(errorElement, "code");
            errorType = TryGetString(errorElement, "type");
            errorMessage = TryGetString(errorElement, "message");
            return;
        }

        errorCode = TryGetString(root, "code");
        errorType = TryGetString(root, "type");

        //
        // Services built on FastAPI, such as Helmholtz Blablador, word their errors as "detail".
        // And some providers put the sentence straight into "error" instead of an object, e.g.
        // {"error": "Model not supported by provider novita"}. The object form was handled above,
        // so reading "error" here can only meet the plain sentence:
        //
        errorMessage = TryGetString(root, "message") ?? TryGetString(root, "detail") ?? TryGetString(root, "error");
    }

    /// <summary>
    /// Reads the error message a provider sent in the body of a failed response.
    /// </summary>
    /// <remarks>
    /// Providers word their errors differently, but they all put a sentence somewhere into the
    /// body. Passing that sentence on is what lets a user act on the problem instead of only
    /// learning that something went wrong. Open to the providers themselves as well, because some
    /// of them talk to an endpoint of their own rather than through the shared request methods,
    /// and their users deserve the same explanation.
    /// </remarks>
    /// <param name="responseBody">The body of the failed response.</param>
    /// <returns>The message, or an empty string when the body carries none.</returns>
    protected static string ReadProviderErrorMessage(string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
            return string.Empty;

        try
        {
            using var document = JsonDocument.Parse(responseBody);
            TryGetProviderStreamError(document.RootElement, out _, out _, out var errorMessage);
            return errorMessage ?? string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Reads which parameter of the request a provider blamed in the body of a failed response.
    /// </summary>
    /// <remarks>
    /// OpenAI and the APIs compatible with it name it in the field 'param' of their error object.
    /// </remarks>
    /// <param name="responseBody">The body of the failed response.</param>
    /// <returns>The name of the parameter, or null when the body names none.</returns>
    private static string? ReadProviderErrorParameter(string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
            return null;

        try
        {
            using var document = JsonDocument.Parse(responseBody);
            return TryGetErrorElement(document.RootElement, out var errorElement) ? TryGetString(errorElement, "param") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryGetErrorElement(JsonElement root, out JsonElement errorElement)
    {
        if (root.ValueKind is JsonValueKind.Object &&
            root.TryGetProperty("error", out errorElement) &&
            errorElement.ValueKind is JsonValueKind.Object)
            return true;

        if (root.ValueKind is JsonValueKind.Object &&
            root.TryGetProperty("response", out var responseElement) &&
            responseElement.ValueKind is JsonValueKind.Object &&
            responseElement.TryGetProperty("error", out errorElement) &&
            errorElement.ValueKind is JsonValueKind.Object)
            return true;

        errorElement = default;
        return false;
    }

    private static string? TryGetString(JsonElement element, string propertyName)
    {
        if (element.ValueKind is not JsonValueKind.Object ||
            !element.TryGetProperty(propertyName, out var propertyElement) ||
            propertyElement.ValueKind is not JsonValueKind.String)
            return null;

        return propertyElement.GetString();
    }

    /// <summary>
    /// Builds the message a user gets to see when the chat outgrew what the model reads.
    /// </summary>
    /// <remarks>
    /// Two answers mean this: one provider says so in the body of a bad request, another turns the
    /// request down with 413 instead. For the user they are the same thing, and saying it in one
    /// place is also what keeps both on one I18N key.<br/><br/>
    /// The message names the passages of the data sources along with the attachments: the classic
    /// RAG process sends them with every message, and while their budget leaves the rest of the
    /// window to everything else, a long chat may still fill it, see PassageBudget.
    /// </remarks>
    /// <param name="providerMessage">What the provider itself said about the failure.</param>
    /// <returns>The message to show.</returns>
    private string GetContextTooLargeUserMessage(string? providerMessage) => string.Format(TA("We tried to communicate with the LLM provider '{0}' (type={1}). The data of the chat, including all file attachments and the passages of your data sources, is probably too large for the selected model and provider. The provider message is: '{2}'"), this.NameForUser, this.TypeForUser,providerMessage);

    /// <summary>
    /// Sends a request, and sends it again after a while when the provider is overloaded or has a temporary problem.
    /// </summary>
    /// <remarks>
    /// Two cancellation tokens, so one of them cannot be the last parameter: the user token tells a stop by the
    /// user, while the request token also ends with the time limit, which holds for all attempts together. When and
    /// how often a request goes out again is decided by ProviderRetryPolicy.
    /// </remarks>
    /// <param name="requestBuilder">A function that builds the request.</param>
    /// <param name="requestTracker">Hears about every failed attempt and every wait, or null when nobody measures the request.</param>
    /// <param name="userCancellationToken">The user cancellation token.</param>
    /// <param name="requestCancellationToken">The token to use for the HTTP request.</param>
    /// <returns>The status object of the request.</returns>
    /// <exception cref="ProviderRequestException">The provider has no credits left for us, or its problem lasted longer than AI Studio waits.</exception>
    private async Task<HttpRateLimitedStreamResult> SendRequest(Func<Task<HttpRequestMessage>> requestBuilder, ModelRequestTracker? requestTracker, CancellationToken userCancellationToken = default, CancellationToken requestCancellationToken = default)
    {
        var effectiveCancellationToken = requestCancellationToken.CanBeCanceled ? requestCancellationToken : userCancellationToken;
        
        var startedAt = this.Clock.GetTimestamp();
        var failedAttempts = 0;
        var response = default(HttpResponseMessage);
        string? errorMessage;
        ProviderRequestFailureReason lastProviderRequestFailure;
        HttpStatusCode? lastResponseStatusCode = null;
        var lastResponseReasonPhrase = string.Empty;
        var lastErrorBody = string.Empty;
        await using var waitNotice = new ProviderWaitNotice(string.IsNullOrWhiteSpace(this.ConfiguredProviderId) ? $"{this.Provider}-{this.InstanceName}" : this.ConfiguredProviderId);
        while (true)
        {
            using var request = await requestBuilder();
            
            //
            // Send the request with the ResponseHeadersRead option.
            // This allows us to read the stream as soon as the headers are received.
            // This is important because we want to stream the responses.
            //
            // Please notice: We do not dispose the response here. The caller is responsible
            // for disposing the response object. This is important because the response
            // object is used to read the stream.
            HttpResponseMessage nextResponse;
            try
            {
                nextResponse = await this.HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, effectiveCancellationToken);
            }
            catch (Exception e) when (this.IsTimeoutException(e, userCancellationToken))
            {
                await this.SendTimeoutError("waiting for the chat response");
                this.logger.LogError(e, "Timed out while sending a streaming request to provider '{ProviderInstanceName}' (provider={ProviderType}).", this.InstanceName, this.Provider);
                requestTracker?.Fail(ModelRequestFailureKind.TIME_LIMIT);
                return new HttpRateLimitedStreamResult(false, true, e.Message, response);
            }

            if (nextResponse.IsSuccessStatusCode)
            {
                response = nextResponse;
                errorMessage = string.Empty;
                lastProviderRequestFailure = ProviderRequestFailureReason.NONE;
                break;
            }

            var errorBody = await nextResponse.Content.ReadAsStringAsync(effectiveCancellationToken);
            lastResponseStatusCode = nextResponse.StatusCode;
            lastResponseReasonPhrase = nextResponse.ReasonPhrase ?? string.Empty;
            lastErrorBody = errorBody;
            var providerRequestFailure = this.ClassifyProviderRequestFailure(nextResponse.StatusCode, errorBody);
            lastProviderRequestFailure = providerRequestFailure;
            if (providerRequestFailure is ProviderRequestFailureReason.INSUFFICIENT_QUOTA)
            {
                var userMessage = this.GetProviderRequestFailureUserMessage(providerRequestFailure);
                this.logger.LogError("Failed request with status code {ResponseStatusCode} (message = '{ResponseReasonPhrase}', error body = '{ErrorBody}').", nextResponse.StatusCode, nextResponse.ReasonPhrase, errorBody);
                throw new ProviderRequestException(providerRequestFailure, userMessage, nextResponse.StatusCode, nextResponse.ReasonPhrase ?? string.Empty, errorBody);
            }

            if (nextResponse.StatusCode is HttpStatusCode.Forbidden)
            {
                await MessageBus.INSTANCE.SendError(new(AppIcons.BLOCKED, string.Format(TA("We tried to communicate with the LLM provider '{0}' (type={1}). You might not be able to use this provider from your location. The provider message is: '{2}'"), this.NameForUser, this.TypeForUser,nextResponse.ReasonPhrase)));
                this.logger.LogError("Failed request with status code {ResponseStatusCode} (message = '{ResponseReasonPhrase}', error body = '{ErrorBody}').", nextResponse.StatusCode, nextResponse.ReasonPhrase, errorBody);
                errorMessage = nextResponse.ReasonPhrase;
                break;
            }
            
            //
            // Some providers answer an oversized request with 413 instead of describing the
            // problem in a 400 body. Handled here rather than below, because this is the one
            // failure in this loop which cannot get better by being sent again: without its own
            // branch it falls through to the retry delays, which resend the very same oversized
            // request for several minutes before the user learns anything at all.
            //
            if(nextResponse.StatusCode is HttpStatusCode.RequestEntityTooLarge)
            {
                //
                // The reason phrase of a 413 says no more than "Request Entity Too Large", and a
                // proxy which refuses the request before the provider sees it sends no body worth
                // reading. So we show what the body carries and fall back to the phrase:
                //
                var tooLargeMessage = ReadProviderErrorMessage(errorBody);
                if (string.IsNullOrWhiteSpace(tooLargeMessage))
                    tooLargeMessage = nextResponse.ReasonPhrase;

                await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, this.GetContextTooLargeUserMessage(tooLargeMessage)));
                this.logger.LogError("Failed request with status code {ResponseStatusCode} (message = '{ResponseReasonPhrase}', error body = '{ErrorBody}').", nextResponse.StatusCode, nextResponse.ReasonPhrase, errorBody);
                errorMessage = nextResponse.ReasonPhrase;
                break;
            }

            if(nextResponse.StatusCode is HttpStatusCode.BadRequest)
            {
                //
                // The provider explains the problem in the body, while the reason phrase says no
                // more than "Bad Request". We show that explanation and fall back to the phrase
                // only when the body carries none:
                //
                var badRequestMessage = ReadProviderErrorMessage(errorBody);
                if (string.IsNullOrWhiteSpace(badRequestMessage))
                    badRequestMessage = nextResponse.ReasonPhrase;

                //
                // Here, the caller may send the request again in another shape, so whether the user has to
                // know is not decided yet. The exception carries the message for the case that nothing helps:
                //
                var messageFormatMessage = string.Format(TB("We tried to communicate with the LLM provider '{0}' (type={1}). The required message format might be changed. The provider message is: '{2}'"), this.NameForUser, this.TypeForUser,badRequestMessage);
                if (providerRequestFailure is ProviderRequestFailureReason.TOOL_SCHEMAS_TOO_LARGE)
                {
                    this.logger.LogWarning("Failed request with status code {ResponseStatusCode} (message = '{ResponseReasonPhrase}', error body = '{ErrorBody}').", nextResponse.StatusCode, nextResponse.ReasonPhrase, errorBody);
                    throw new ProviderRequestException(providerRequestFailure, messageFormatMessage, nextResponse.StatusCode, nextResponse.ReasonPhrase ?? string.Empty, errorBody);
                }

                //
                // When we recognize what went wrong, we say what it means for the user instead of
                // guessing at the message format. The classification happened above already:
                //
                var classifiedMessage = this.GetProviderRequestFailureUserMessage(providerRequestFailure);
                if(!string.IsNullOrWhiteSpace(classifiedMessage))
                {
                    await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, classifiedMessage));
                }

                // Check if the error body contains "context" and "token" (case-insensitive),
                // which indicates that the context window is likely exceeded:
                else if(errorBody.Contains("context", StringComparison.InvariantCultureIgnoreCase) &&
                   errorBody.Contains("token", StringComparison.InvariantCultureIgnoreCase))
                {
                    await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, this.GetContextTooLargeUserMessage(badRequestMessage)));
                }
                else
                {
                    await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, messageFormatMessage));
                }

                this.logger.LogError("Failed request with status code {ResponseStatusCode} (message = '{ResponseReasonPhrase}', error body = '{ErrorBody}').", nextResponse.StatusCode, nextResponse.ReasonPhrase, errorBody);
                errorMessage = nextResponse.ReasonPhrase;
                break;
            }
            
            if(nextResponse.StatusCode is HttpStatusCode.NotFound)
            {
                await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, string.Format(TB("We tried to communicate with the LLM provider '{0}' (type={1}). Something was not found. The provider message is: '{2}'"), this.NameForUser, this.TypeForUser,nextResponse.ReasonPhrase)));
                this.logger.LogError("Failed request with status code {ResponseStatusCode} (message = '{ResponseReasonPhrase}', error body = '{ErrorBody}').", nextResponse.StatusCode, nextResponse.ReasonPhrase, errorBody);
                errorMessage = nextResponse.ReasonPhrase;
                break;
            }
            
            if(nextResponse.StatusCode is HttpStatusCode.Unauthorized)
            {
                await MessageBus.INSTANCE.SendError(new(AppIcons.KEY, string.Format(TB("We tried to communicate with the LLM provider '{0}' (type={1}). The API key might be invalid. The provider message is: '{2}'"), this.NameForUser, this.TypeForUser,nextResponse.ReasonPhrase)));
                this.logger.LogError("Failed request with status code {ResponseStatusCode} (message = '{ResponseReasonPhrase}', error body = '{ErrorBody}').", nextResponse.StatusCode, nextResponse.ReasonPhrase, errorBody);
                errorMessage = nextResponse.ReasonPhrase;
                break;
            }
            
            //
            // Everything else the provider answers in the 400 range is about this request itself,
            // and sending the very same request again cannot change that answer. Only 408 and 429
            // say "later" rather than "no", and waiting them out is what the delay below exists
            // for. This branch comes last on purpose: every status code we have a better sentence
            // for is handled above, and only what is left over ends up with this general wording.
            //
            if(nextResponse.StatusCode is not (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests) && (int)nextResponse.StatusCode is >= 400 and < 500)
            {
                //
                // What the provider said about it, falling back to the reason phrase. The status
                // code is named as well: this is the branch for refusals we have no wording of our
                // own for, and then the number is what the user can ask the provider about.
                //
                var refusalMessage = ReadProviderErrorMessage(errorBody);
                if (string.IsNullOrWhiteSpace(refusalMessage))
                    refusalMessage = nextResponse.ReasonPhrase;

                await MessageBus.INSTANCE.SendError(new(AppIcons.PROVIDER_ERROR, string.Format(TB("We tried to communicate with the LLM provider '{0}' (type={1}). The provider turned the request down with the status code {2} and would turn it down again, so we stopped trying. The provider message is: '{3}'"), this.NameForUser, this.TypeForUser,(int)nextResponse.StatusCode, refusalMessage)));
                this.logger.LogError("Failed request with status code {ResponseStatusCode} (message = '{ResponseReasonPhrase}', error body = '{ErrorBody}').", nextResponse.StatusCode, nextResponse.ReasonPhrase, errorBody);
                errorMessage = nextResponse.ReasonPhrase;
                break;
            }

            // What is left over may work again in a moment:
            failedAttempts++;
            var remainingTime = this.HttpClient.Timeout - this.Clock.GetElapsedTime(startedAt);
            var decision = ProviderRetryPolicy.Decide(nextResponse.StatusCode, nextResponse.Headers.RefusesRetry, nextResponse.Headers.GetRequestedWait(this.Clock), failedAttempts, remainingTime, Random.Shared.NextDouble());
            if (decision.Wait is not { } wait)
            {
                this.logger.LogError("The request to provider '{ProviderInstanceName}' (provider={ProviderType}) failed for good after {FailedAttempts} attempts with status code {ResponseStatusCode} (message = '{ResponseReasonPhrase}', error body = '{ErrorBody}').", this.InstanceName, this.Provider, failedAttempts, nextResponse.StatusCode, nextResponse.ReasonPhrase, errorBody);
                throw this.CreateTemporaryFailureException(nextResponse, errorBody, decision.AvailableIn);
            }

            await waitNotice.ShowAsync(this.DescribeWait(nextResponse, errorBody));

            // Nobody reads this answer anymore, and it would hold its connection for the whole wait:
            nextResponse.Dispose();
            requestTracker?.FailAttempt(nextResponse.StatusCode);
            await this.WaitBeforeNextAttemptAsync(nextResponse.StatusCode, failedAttempts, wait, effectiveCancellationToken);
            requestTracker?.StartNextAttempt();
        }
        
        //
        // Whether this request got an answer at all. The response is set in the success branch and
        // nowhere else, so its absence is what "we have nothing to hand on" means. Going by the
        // error message instead was wrong in both directions: a provider which sends no reason
        // phrase left that message empty, and this method then reported success without a response
        // for the caller to read; and an attempt which succeeded as the last one the loop allows
        // was reported as a failure although its answer was right there.
        //
        if(response is null)
        {
            if (lastProviderRequestFailure is not ProviderRequestFailureReason.NONE)
            {
                var userMessage = this.GetProviderRequestFailureUserMessage(lastProviderRequestFailure);
                this.logger.LogError("The request to provider '{ProviderInstanceName}' (provider={ProviderType}) failed with status code {ResponseStatusCode} (message = '{ResponseReasonPhrase}', error body = '{ErrorBody}'): {ErrorMessage}", this.InstanceName, this.Provider, lastResponseStatusCode, lastResponseReasonPhrase, lastErrorBody, userMessage);
                throw new ProviderRequestException(lastProviderRequestFailure, userMessage, lastResponseStatusCode, lastResponseReasonPhrase, lastErrorBody);
            }

            // The branch which ended the loop told the user already what went wrong:
            requestTracker?.Fail(ModelRequestFailureKind.PROVIDER_ERROR, lastResponseStatusCode);
            return new HttpRateLimitedStreamResult(false, true, errorMessage ?? "No provider message available", response);
        }

        return new HttpRateLimitedStreamResult(true, false, string.Empty, response);
    }

    /// <summary>
    /// Waits until a request goes out again which the provider could not answer.
    /// </summary>
    /// <remarks>
    /// The only place where a request waits for its provider.
    /// </remarks>
    /// <param name="statusCode">The status the provider answered with.</param>
    /// <param name="failedAttempts">How many attempts failed so far.</param>
    /// <param name="wait">How long to wait.</param>
    /// <param name="token">Ends the wait, e.g., when the user stops the answer.</param>
    private async Task WaitBeforeNextAttemptAsync(HttpStatusCode statusCode, int failedAttempts, TimeSpan wait, CancellationToken token)
    {
        this.logger.LogWarning("The provider '{ProviderInstanceName}' (provider={ProviderType}) answered attempt {FailedAttempts} of {MaxAttempts} with status code {ResponseStatusCode}. The request goes out again in {WaitSeconds:0.0} seconds.", this.InstanceName, this.Provider, failedAttempts, ProviderRetryPolicy.MAX_ATTEMPTS, statusCode, wait.TotalSeconds);
        await Task.Delay(wait, this.Clock, token);
    }

    /// <summary>
    /// Tells the user why a request waits for its provider.
    /// </summary>
    /// <param name="response">The answer of the provider.</param>
    /// <param name="errorBody">The body of that answer.</param>
    private string DescribeWait(HttpResponseMessage response, string errorBody) => response.StatusCode switch
    {
        HttpStatusCode.ServiceUnavailable or OVERLOADED => string.Format(TB("The provider '{0}' is overloaded right now. AI Studio keeps trying by itself for a few minutes."), this.NameForUser),
        HttpStatusCode.TooManyRequests => string.Format(TB("The provider '{0}' accepts no more requests right now. AI Studio keeps trying by itself for a few minutes."), this.NameForUser),

        _ => string.Format(TB("The provider '{0}' reported a problem: '{1}'. AI Studio keeps trying by itself for a few minutes."), this.NameForUser, ReadTemporaryFailureMessage(response, errorBody)),
    };

    /// <summary>
    /// Builds the failure of a request whose provider is overloaded or has a problem, once AI Studio waits no longer.
    /// </summary>
    /// <param name="response">The last answer of the provider.</param>
    /// <param name="errorBody">The body of that answer.</param>
    /// <param name="availableIn">When the provider accepts requests again, in case it said so and the time is too far ahead.</param>
    private ProviderRequestException CreateTemporaryFailureException(HttpResponseMessage response, string errorBody, TimeSpan? availableIn)
    {
        var failureReason = response.StatusCode is HttpStatusCode.TooManyRequests ? ProviderRequestFailureReason.TOO_MANY_REQUESTS : ProviderRequestFailureReason.PROVIDER_UNAVAILABLE;
        var userMessage = response.StatusCode switch
        {
            _ when availableIn is { } time => string.Format(TA("The provider '{0}' accepts requests again only from {1} on. Please try again then, or select another provider."), this.NameForUser, this.DescribeTimeIn(time)),
            HttpStatusCode.TooManyRequests => this.GetProviderRequestFailureUserMessage(failureReason),
            HttpStatusCode.ServiceUnavailable or OVERLOADED => string.Format(TB("We tried to communicate with the LLM provider '{0}' (type={1}). The provider is overloaded. The message is: '{2}'"), this.NameForUser, this.TypeForUser, ReadTemporaryFailureMessage(response, errorBody)),

            _ => string.Format(TB("We tried to communicate with the LLM provider '{0}' (type={1}). The server might be down or having issues. The provider message is: '{2}'"), this.NameForUser, this.TypeForUser, ReadTemporaryFailureMessage(response, errorBody)),
        };

        return new(failureReason, userMessage, response.StatusCode, response.ReasonPhrase ?? string.Empty, errorBody);
    }

    /// <summary>
    /// What the provider said about its problem. Its status has to do when it said nothing, and no name exists for some of them.
    /// </summary>
    private static string ReadTemporaryFailureMessage(HttpResponseMessage response, string errorBody)
    {
        var message = ReadProviderErrorMessage(errorBody);
        if (string.IsNullOrWhiteSpace(message))
            message = response.ReasonPhrase;

        return string.IsNullOrWhiteSpace(message) ? $"HTTP {(int)response.StatusCode}" : message;
    }

    /// <summary>
    /// Names a point in time as the user reads it. It counts up to the next full minute, so that nobody tries again a few seconds early.
    /// </summary>
    private string DescribeTimeIn(TimeSpan duration)
    {
        var time = this.Clock.GetUtcNow() + duration;
        var beyondFullMinute = TimeSpan.FromTicks(time.Ticks % TimeSpan.TicksPerMinute);
        if (beyondFullMinute > TimeSpan.Zero)
            time += TimeSpan.FromMinutes(1) - beyondFullMinute;

        return time.ToLocalTime().ToString("g", I18N.I.Culture);
    }

    /// <summary>
    /// Reads a server-sent event stream from the provider, line by line.
    /// </summary>
    /// <remarks>
    /// Everything on the way to a line is here: the retries, the timeouts, the cancellation, and
    /// the messages the user gets to see when any of it fails. What a line means is not here --
    /// that differs per wire format, and reading it is the caller's business.
    /// </remarks>
    /// <param name="providerName">The name of the provider, for logging and error reporting.</param>
    /// <param name="operationName">What is being streamed, for logging: a chat completion, say, or a responses call.</param>
    /// <param name="requestBuilder">A function that builds the request.</param>
    /// <param name="streamEnd">
    /// Marked once the provider closed the stream, and left alone when a stop, a timeout, or a
    /// broken connection cut it off. Null for a caller to whom both are the same.
    /// </param>
    /// <param name="requestTracker">
    /// Hears about the failed attempts, and why the stream ended without an exception. A stop by the user is no failure, so
    /// it does not hear about one. Null when nobody measures the request.
    /// </param>
    /// <param name="token">The cancellation token to use.</param>
    /// <returns>The events of the stream, in the order they arrived.</returns>
    protected async IAsyncEnumerable<ServerSentEvent> ReadServerSentEventsAsync(string providerName, string operationName, Func<Task<HttpRequestMessage>> requestBuilder, ServerSentEventStreamEnd? streamEnd, ModelRequestTracker? requestTracker, [EnumeratorCancellation] CancellationToken token = default)
    {
        StreamReader? streamReader = null;
        using var timeoutTokenSource = ExternalHttpClientTimeout.CreateTimeoutTokenSource(token);
        var timeoutToken = timeoutTokenSource.Token;
        try
        {
            // Send the request, several times when the provider is overloaded:
            var responseData = await this.SendRequest(requestBuilder, requestTracker, token, timeoutToken);
            if(responseData.IsFailedAfterAllRetries)
            {
                this.logger.LogError("The {ProviderName} {OperationName} failed: {ErrorMessage}", providerName, operationName, responseData.ErrorMessage);
                yield break;
            }
            
            // Open the response stream:
            var providerStream = await responseData.Response!.Content.ReadAsStreamAsync(timeoutToken);

            // Add a stream reader to read the stream, line by line:
            streamReader = new StreamReader(providerStream);
        }
        catch(ProviderRequestException)
        {
            throw;
        }
        catch(Exception e)
        {
            if (token.IsCancellationRequested)
            {
                this.logger.LogWarning("The user canceled the {OperationName} request for {ProviderName} '{ProviderInstanceName}' before the response stream was opened.", operationName, providerName, this.InstanceName);
            }
            else if (this.IsTimeoutException(e, token))
            {
                await this.SendTimeoutError("opening the chat response stream");
                this.logger.LogError(e, "Timed out while opening the {OperationName} stream from {ProviderName} '{ProviderInstanceName}'.", operationName, providerName, this.InstanceName);
                requestTracker?.Fail(ModelRequestFailureKind.TIME_LIMIT);
            }
            else
            {
                await MessageBus.INSTANCE.SendError(new(AppIcons.ANSWER_STREAM, string.Format(TB("Tried to communicate with the LLM provider '{0}'. There were some problems with the request. The provider message is: '{1}'"), this.NameForUser, e.Message)));
                this.logger.LogError(e, "Failed to stream the {OperationName} from {ProviderName} '{ProviderInstanceName}': {ErrorMessage}", operationName, providerName, this.InstanceName, e.Message);
                requestTracker?.Fail(IsConnectionFailure(e) ? ModelRequestFailureKind.NO_CONNECTION : ModelRequestFailureKind.UNKNOWN);
            }
        }

        if (streamReader is null)
            yield break;

        try
        {
            //
            // Read the stream, line by line, until it ends. We never ask the reader whether the
            // stream ended: that would wait for the next data without any timeout, and it would
            // hold a thread meanwhile. Reading the next line tells the same, see below.
            //
            while (true)
            {
                // Check if the token is canceled:
                if (token.IsCancellationRequested)
                {
                    this.logger.LogWarning("The user canceled the {OperationName} for {ProviderName} '{ProviderInstanceName}'.", operationName, providerName, this.InstanceName);
                    yield break;
                }

                //
                // Read the next line:
                //
                string? line;
                try
                {
                    line = await streamReader.ReadLineAsync(timeoutToken);
                }
                catch (Exception e)
                {
                    if (token.IsCancellationRequested)
                    {
                        this.logger.LogWarning("The user canceled the {OperationName} stream for {ProviderName} '{ProviderInstanceName}' while reading the next chunk.", operationName, providerName, this.InstanceName);
                    }
                    else if (this.IsTimeoutException(e, token))
                    {
                        await this.SendTimeoutError("reading the chat response stream");
                        this.logger.LogError(e, "Timed out while reading the {OperationName} stream from {ProviderName} '{ProviderInstanceName}'.", operationName, providerName, this.InstanceName);
                        requestTracker?.Fail(ModelRequestFailureKind.TIME_LIMIT);
                    }
                    else
                    {
                        await MessageBus.INSTANCE.SendError(new(AppIcons.ANSWER_STREAM, string.Format(TB("Tried to stream the LLM provider '{0}' answer. Was not able to read the stream. The message is: '{1}'"), this.NameForUser, e.Message)));
                        this.logger.LogError(e, "Failed to read the stream from {ProviderName} '{ProviderInstanceName}': {ErrorMessage}", providerName, this.InstanceName, e.Message);
                        requestTracker?.Fail(ModelRequestFailureKind.STREAM_BROKE_OFF);
                    }

                    break;
                }

                //
                // The provider closed the stream. This is the only way to its end: every other
                // way out of this loop cuts it off.
                //
                if (line is null)
                {
                    streamEnd?.MarkReached();
                    break;
                }

                // Skip empty lines:
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                if (this.TryCreateProviderRequestExceptionFromStreamLine(providerName, line, out var providerRequestException))
                    throw providerRequestException;

                //
                // Only data lines carry a payload. Every other line goes out as it is, because
                // some of them still say something the caller has to act on.
                //
                TryGetServerSentEventData(line, out var data);
                yield return new ServerSentEvent(line, data);
            }
        }
        finally
        {
            streamReader.Dispose();
        }
    }

    /// <summary>
    /// Streams the chat completion from the provider using the Chat Completion API.
    /// </summary>
    /// <remarks>
    /// The thinking which a server leaves in the answer does not come along, cf. InlineThinkingSeparator. When the
    /// provider ended the answer early, the last chunk says why, cf. ContentStreamExtensions.
    /// </remarks>
    /// <param name="providerName">The name of the provider.</param>
    /// <param name="requestBuilder">A function that builds the request.</param>
    /// <param name="token">The cancellation token to use.</param>
    /// <typeparam name="TDelta">The type of the delta lines inside the stream.</typeparam>
    /// <typeparam name="TAnnotation">The type of the annotation lines inside the stream.</typeparam>
    /// <returns>The stream of content chunks.</returns>
    protected IAsyncEnumerable<ContentStreamChunk> StreamChatCompletionInternal<TDelta, TAnnotation>(string providerName, Func<Task<HttpRequestMessage>> requestBuilder, CancellationToken token = default) where TDelta : IResponseStreamLine where TAnnotation : IAnnotationStreamLine
        => InlineThinkingSeparator.SeparateAsync(ReadChatCompletionStream<TDelta, TAnnotation>(this.ReadServerSentEventsAsync(providerName, "chat completion", requestBuilder, streamEnd: null, requestTracker: null, token), token), token).WithEarlyEndLast(this.logger, this.InstanceName, this.Provider, token);

    /// <summary>
    /// Reads the chat completion from the provider using the Chat Completion API, as the provider sends it.
    /// </summary>
    /// <param name="serverSentEvents">The events of the stream, cf. ReadServerSentEventsAsync.</param>
    /// <param name="token">The cancellation token to use.</param>
    /// <typeparam name="TDelta">The type of the delta lines inside the stream.</typeparam>
    /// <typeparam name="TAnnotation">The type of the annotation lines inside the stream.</typeparam>
    /// <returns>The stream of content chunks.</returns>
    internal static async IAsyncEnumerable<ContentStreamChunk> ReadChatCompletionStream<TDelta, TAnnotation>(IAsyncEnumerable<ServerSentEvent> serverSentEvents, [EnumeratorCancellation] CancellationToken token = default) where TDelta : IResponseStreamLine where TAnnotation : IAnnotationStreamLine
    {
        // Check if annotations are supported:
        var annotationSupported = typeof(TAnnotation) != typeof(NoResponsesAnnotationStreamLine) && typeof(TAnnotation) != typeof(NoChatCompletionAnnotationStreamLine);
        
        await foreach (var serverSentEvent in serverSentEvents.WithCancellation(token))
        {
            // Skip lines without a payload. According to the specification,
            // we only want to read the data lines:
            if (serverSentEvent.Data.Length is 0)
                continue;

            // Check if the line is the end of the stream:
            if (serverSentEvent.Data is "[DONE]")
                yield break;

            //
            // Process annotation lines:
            //
            if (annotationSupported && serverSentEvent.Line.Contains("""
                                                                     "annotations":[
                                                                     """, StringComparison.InvariantCulture))
            {
                TAnnotation? providerResponse;
                
                try
                {
                    // Deserialize the JSON data:
                    providerResponse = JsonSerializer.Deserialize<TAnnotation>(serverSentEvent.Data, JSON_SERIALIZER_OPTIONS);

                    if (providerResponse is null)
                        continue;
                }
                catch
                {
                    // Skip invalid JSON data:
                    continue;
                }

                // The same line may say why the answer ended early, which only the type of the delta lines knows:
                var earlyEnd = ReadEarlyEnd<TDelta>(serverSentEvent.Data);

                // Skip empty responses:
                if (!providerResponse.ContainsSources() && earlyEnd is null)
                    continue;

                // Yield the response:
                yield return new(string.Empty, providerResponse.GetSources()) { EarlyEnd = earlyEnd };
            }
            
            //
            // Process delta lines:
            //
            else
            {
                TDelta? providerResponse;
                try
                {
                    // Deserialize the JSON data:
                    providerResponse = JsonSerializer.Deserialize<TDelta>(serverSentEvent.Data, JSON_SERIALIZER_OPTIONS);

                    if (providerResponse is null)
                        continue;
                }
                catch
                {
                    // Skip invalid JSON data:
                    continue;
                }

                //
                // The line stating what the request cost carries no content of its own: providers
                // send it as the last line of the stream, with no choices at all. It is handled
                // before the check below, which would otherwise drop it as an empty response. The
                // same goes for the line which says why the answer ended early.
                //
                var usage = providerResponse.GetUsage();
                var earlyEnd = providerResponse.GetEarlyEnd();
                if (usage.IsKnown || earlyEnd is not null)
                {
                    var chunk = providerResponse.ContainsContent() ? providerResponse.GetContent() : new(string.Empty, []);
                    yield return chunk with { Usage = usage, EarlyEnd = earlyEnd };
                    continue;
                }

                // Skip empty responses:
                if (!providerResponse.ContainsContent())
                    continue;

                // Yield the response:
                yield return providerResponse.GetContent();
            }
        }
    }

    /// <summary>
    /// Reads why the answer ended early from a line which was read as something else already.
    /// </summary>
    /// <param name="data">The payload of the line.</param>
    /// <typeparam name="TDelta">The type of the delta lines inside the stream.</typeparam>
    /// <returns>The early end, or null when the line states none.</returns>
    private static EarlyAnswerEnd? ReadEarlyEnd<TDelta>(string data) where TDelta : IResponseStreamLine
    {
        try
        {
            return JsonSerializer.Deserialize<TDelta>(data, JSON_SERIALIZER_OPTIONS)?.GetEarlyEnd();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Streams the chat completion from the provider using the Responses API.
    /// </summary>
    /// <remarks>
    /// The thinking which a server leaves in the answer does not come along, cf. InlineThinkingSeparator. When the
    /// provider ended the answer early, the last chunk says why, cf. ContentStreamExtensions.
    /// </remarks>
    /// <param name="providerName">The name of the provider.</param>
    /// <param name="requestBuilder">A function that builds the request.</param>
    /// <param name="token">The cancellation token to use.</param>
    /// <typeparam name="TDelta">The type of the delta lines inside the stream.</typeparam>
    /// <typeparam name="TAnnotation">The type of the annotation lines inside the stream.</typeparam>
    /// <returns>The stream of content chunks.</returns>
    protected IAsyncEnumerable<ContentStreamChunk> StreamResponsesInternal<TDelta, TAnnotation>(string providerName, Func<Task<HttpRequestMessage>> requestBuilder, CancellationToken token = default) where TDelta : IResponseStreamLine where TAnnotation : IAnnotationStreamLine
        => InlineThinkingSeparator.SeparateAsync(ReadResponsesStream<TDelta, TAnnotation>(this.ReadServerSentEventsAsync(providerName, "responses call", requestBuilder, streamEnd: null, requestTracker: null, token), token), token).WithEarlyEndLast(this.logger, this.InstanceName, this.Provider, token);

    /// <summary>
    /// Reads the chat completion from the provider using the Responses API, as the provider sends it.
    /// </summary>
    /// <param name="serverSentEvents">The events of the stream, cf. ReadServerSentEventsAsync.</param>
    /// <param name="token">The cancellation token to use.</param>
    /// <typeparam name="TDelta">The type of the delta lines inside the stream.</typeparam>
    /// <typeparam name="TAnnotation">The type of the annotation lines inside the stream.</typeparam>
    /// <returns>The stream of content chunks.</returns>
    internal static async IAsyncEnumerable<ContentStreamChunk> ReadResponsesStream<TDelta, TAnnotation>(IAsyncEnumerable<ServerSentEvent> serverSentEvents, [EnumeratorCancellation] CancellationToken token = default) where TDelta : IResponseStreamLine where TAnnotation : IAnnotationStreamLine
    {
        // Check if annotations are supported:
        var annotationSupported = typeof(TAnnotation) != typeof(NoResponsesAnnotationStreamLine) && typeof(TAnnotation) != typeof(NoChatCompletionAnnotationStreamLine);
        
        var isCompleted = false;
        var isIncomplete = false;
        await foreach (var serverSentEvent in serverSentEvents.WithCancellation(token))
        {
            // Check if the line announces the end of the stream. This one is read off the raw
            // line rather than off a payload, because it has none:
            if (serverSentEvent.Line.StartsWith("event: response.completed", StringComparison.InvariantCulture))
            {
                isCompleted = true;
                continue;
            }

            // A response which the model did not finish ends with an event of its own:
            if (serverSentEvent.Line.StartsWith("event: response.incomplete", StringComparison.InvariantCulture))
            {
                isIncomplete = true;
                continue;
            }
            
            // Skip lines without a payload:
            if (serverSentEvent.Data.Length is 0)
                continue;

            //
            // The payload after the announcement is the whole response, and the only line which
            // states what the request cost and why the response is incomplete. The stream ends here
            // whether that can be read or not, which keeps the end independent of how a gateway
            // orders the fields of the payload.
            //
            if (isCompleted || isIncomplete)
            {
                ResponsesCompletedStreamLine? closingLine = null;
                try
                {
                    closingLine = JsonSerializer.Deserialize<ResponsesCompletedStreamLine>(serverSentEvent.Data, JSON_SERIALIZER_OPTIONS);
                }
                catch
                {
                    // Invalid JSON data states nothing. Whether the answer is complete, the announcement said already.
                }

                var usage = closingLine?.GetUsage() ?? TokenUsage.UNKNOWN;
                var earlyEnd = ResponsesIncompleteReason.ToEarlyAnswerEnd(closingLine?.Response, isIncomplete);
                if (usage.IsKnown || earlyEnd is not null)
                    yield return new(string.Empty, [], Usage: usage) { EarlyEnd = earlyEnd };

                yield break;
            }

            //
            // Find delta lines:
            //
            if (serverSentEvent.Data.StartsWith("""
                                                {"type":"response.output_text.delta"
                                                """, StringComparison.InvariantCulture))
            {
                TDelta? providerResponse;
                try
                {
                    // Deserialize the JSON data:
                    providerResponse = JsonSerializer.Deserialize<TDelta>(serverSentEvent.Data, JSON_SERIALIZER_OPTIONS);

                    if (providerResponse is null)
                        continue;
                }
                catch
                {
                    // Skip invalid JSON data:
                    continue;
                }

                // Skip empty responses:
                if (!providerResponse.ContainsContent())
                    continue;

                // Yield the response:
                yield return providerResponse.GetContent();
            }
            
            //
            // Find annotation added lines:
            //
            else if (annotationSupported && serverSentEvent.Data.StartsWith(
                         """
                         {"type":"response.output_text.annotation.added"
                         """, StringComparison.InvariantCulture))
            {
                TAnnotation? providerResponse;
                try
                {
                    // Deserialize the JSON data:
                    providerResponse = JsonSerializer.Deserialize<TAnnotation>(serverSentEvent.Data, JSON_SERIALIZER_OPTIONS);

                    if (providerResponse is null)
                        continue;
                }
                catch
                {
                    // Skip invalid JSON data:
                    continue;
                }

                // Skip empty responses:
                if (!providerResponse.ContainsSources())
                    continue;

                // Yield the response:
                yield return new(string.Empty, providerResponse.GetSources());
            }

            //
            // Find the lines which say that the model reasons: the opening of a reasoning item,
            // which is all the API tells about reasoning it keeps to itself, and the reasoning
            // which does arrive as text. None of it is shown; the chunk only says that it happens.
            //
            else if (serverSentEvent.Data.StartsWith(
                         """
                         {"type":"response.reasoning
                         """, StringComparison.InvariantCulture) ||
                     (serverSentEvent.Data.StartsWith(
                          """
                          {"type":"response.output_item.added"
                          """, StringComparison.InvariantCulture) &&
                      serverSentEvent.Data.Contains(
                          """
                          "type":"reasoning"
                          """, StringComparison.InvariantCulture)))
            {
                yield return new(string.Empty, []) { IsReasoning = true };
            }
        }
    }

    /// <summary>
    /// Streams the chat completion from an OpenAI-compatible provider using the Chat Completion API.
    /// </summary>
    /// <param name="providerName">The provider name for logging and error reporting.</param>
    /// <param name="chatModel">The selected chat model.</param>
    /// <param name="chatThread">The current chat thread.</param>
    /// <param name="settingsManager">The settings manager.</param>
    /// <param name="requestFactory">Builds the provider-specific request body.</param>
    /// <param name="storeType">The secret store type.</param>
    /// <param name="isTryingSecret">Whether the API key is optional.</param>
    /// <param name="systemPromptRole">The system prompt role to use.</param>
    /// <param name="requestPath">The request path, relative to the provider base URL.</param>
    /// <param name="headersAction">Optional additional headers to add.</param>
    /// <param name="mayAskForSequentialToolCalls">Whether a request which offers tools may ask for one call at a time. False for a provider which rejects the parallel_tool_calls parameter.</param>
    /// <param name="enforcesStrictToolSchemas">Whether the provider binds the model's tool calls to a strict schema. Only then are tools offered in strict mode; everywhere else a strict schema would only tell the model that every argument is required.</param>
    /// <param name="token">The cancellation token.</param>
    /// <typeparam name="TRequest">The request DTO type.</typeparam>
    /// <typeparam name="TDelta">The delta stream line type.</typeparam>
    /// <typeparam name="TAnnotation">The annotation stream line type.</typeparam>
    /// <returns>The streamed content chunks.</returns>
    protected async IAsyncEnumerable<ContentStreamChunk> StreamOpenAICompatibleChatCompletion<TRequest, TDelta, TAnnotation>(
        string providerName,
        Model chatModel,
        ChatThread chatThread,
        SettingsManager settingsManager,
        Func<TextMessage, IDictionary<string, object>, IList<object>?, Task<TRequest>> requestFactory,
        SecretStoreType storeType = SecretStoreType.LLM_PROVIDER,
        bool isTryingSecret = false,
        string systemPromptRole = "system",
        string requestPath = "chat/completions",
        Action<HttpRequestHeaders>? headersAction = null,
        bool mayAskForSequentialToolCalls = true,
        bool enforcesStrictToolSchemas = false,
        [EnumeratorCancellation] CancellationToken token = default)
        where TRequest : ChatCompletionAPIRequest
        where TDelta : IResponseStreamLine
        where TAnnotation : IAnnotationStreamLine
    {
        // Get the API key:
        var requestedSecret = await Program.RUST_SERVICE.GetAPIKey(this, storeType, isTrying: isTryingSecret);
        if(!requestedSecret.Success && !isTryingSecret)
            yield break;

        // Parse the API parameters:
        var apiParameters = this.ParseAdditionalApiParameters("parallel_tool_calls");

        //
        // Where the User-Agent is shared, a chat request also names the component which sent it. This
        // covers both ways to the provider below: the single request, and every round of a tool run.
        //
        Action<HttpRequestHeaders>? requestHeadersAction = this.sharesFeatureUsage
            ? headers =>
            {
                headersAction?.Invoke(headers);
                AppUserAgent.ApplyComponent(headers, chatThread);
            }
            : headersAction;

        var toolRegistry = Program.SERVICE_PROVIDER.GetService<ToolRegistry>();
        var toolExecutor = Program.SERVICE_PROVIDER.GetService<ToolExecutor>();
        var currentAssistantContent = chatThread.Blocks.LastOrDefault(x => x.Role is ChatRole.AI)?.Content as ContentText;
        currentAssistantContent?.BeginToolRun();

        TextMessage systemPrompt;
        if (toolRegistry is not null && toolExecutor is not null)
        {
            var providerSettings = this.CreateSettingsProvider(chatModel);
            var offer = await toolRegistry.GetOfferAsync(
                new ToolResolutionContext
                {
                    Provider = providerSettings,
                    Component = chatThread.RuntimeComponent,
                    ProviderConfidence = this.Provider.GetConfidence(settingsManager).Level,
                    ChatThread = chatThread,
                },
                chatThread.RuntimeSelectedToolIds,
                chatThread.MayRunTools(settingsManager),
                token);

            systemPrompt = new TextMessage
            {
                Role = systemPromptRole,
                Content = chatThread.PrepareSystemPrompt(settingsManager, offer.ToolsAtStart.Select(x => x.Definition)),
            };

            if (chatThread.NeedsToolCallingLoop(offer))
            {
                var requestTracker = new ModelRequestTracker(this.Clock);
                var adapter = new ChatCompletionToolCallingAdapter<TRequest>(requestFactory, systemPrompt, apiParameters, offer, enforcesStrictToolSchemas, mayAskForSequentialToolCalls,
                    (requestDto, streamEnd, requestToken) => this.StreamChatCompletionRequest(requestDto, providerName, requestPath, requestedSecret, requestHeadersAction, streamEnd, requestTracker, requestToken),
                    ChatCompletionSourceReader.Read<TDelta, TAnnotation>,
                    this.logger);

                var loop = Program.SERVICE_PROVIDER.GetRequiredService<IToolCallingLoop>();
                var loopContext = new ToolCallingLoopContext
                {
                    ChatThread = chatThread,
                    Offer = offer,
                    ToolExecutor = toolExecutor,
                    Provider = this,
                    ProviderSettings = providerSettings,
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

        }
        else
        {
            systemPrompt = new TextMessage
            {
                Role = systemPromptRole,
                Content = chatThread.PrepareSystemPrompt(settingsManager),
            };
        }

        // Prepare the provider HTTP chat request:
        var providerChatRequest = JsonSerializer.Serialize(await requestFactory(systemPrompt, apiParameters, null), JSON_SERIALIZER_OPTIONS);

        async Task<HttpRequestMessage> RequestBuilder()
        {
            // Build the HTTP post request:
            var request = new HttpRequestMessage(HttpMethod.Post, requestPath);

            // Set the authorization header:
            if (requestedSecret.Success)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await this.DecryptAPIKey(requestedSecret));

            // Set provider-specific headers:
            requestHeadersAction?.Invoke(request.Headers);

            // Set the content:
            request.Content = new StringContent(providerChatRequest, Encoding.UTF8, "application/json");
            return request;
        }

        await foreach (var content in this.StreamChatCompletionInternal<TDelta, TAnnotation>(providerName, RequestBuilder, token))
            yield return content;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The ID and whether the provider is self-hosted come along, because the data source checks
    /// trust a provider by them: Semantic Search decides with these settings which data sources
    /// it offers, while the classic RAG process asks this provider itself. Without them, a
    /// self-hosted provider, or one the organization trusts, could search a data source which asks
    /// for such a provider in one process but not in the other.<br/><br/>
    /// With the ID, the settings also know what the provider's own model list reported, e.g., the
    /// context window of a self-hosted model, see ProviderExtensions.GetAutomaticModelProfile. So
    /// the tools of a request and the way images are passed on see the model as the configured
    /// provider does.<br/><br/>
    /// The tokenizer comes along as well, so that the classic RAG process counts its passages for
    /// the model as the chat counts the conversation, see PassageBudget.
    /// </remarks>
    public AIStudio.Settings.Provider CreateSettingsProvider(Model chatModel) => new()
    {
        Id = this.ConfiguredProviderId,
        UsedLLMProvider = this.Provider,
        IsSelfHosted = this.Provider is LLMProviders.SELF_HOSTED,
        Model = chatModel,
        InstanceName = this.InstanceName,
        CapabilityOverrides = this.CapabilityOverrides,
        TokenizerPath = this.TokenizerPath,
    };

    /// <summary>
    /// Runs one round of a tool calling conversation against a Chat Completions endpoint.
    /// </summary>
    /// <remarks>
    /// Nothing but the HTTP request is done here. Reading the events is the adapter's business,
    /// and everything on the way to them -- the retries, the timeouts, the error classification --
    /// belongs to the shared stream reader, which the tool rounds used to go without.
    /// </remarks>
    private IAsyncEnumerable<ServerSentEvent> StreamChatCompletionRequest(ChatCompletionAPIRequest requestDto, string providerName, string requestPath,
        RequestedSecret requestedSecret, Action<HttpRequestHeaders>? headersAction, ServerSentEventStreamEnd streamEnd, ModelRequestTracker requestTracker, CancellationToken token)
    {
        async Task<HttpRequestMessage> RequestBuilder()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, requestPath);
            if (requestedSecret.Success)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await this.DecryptAPIKey(requestedSecret));

            headersAction?.Invoke(request.Headers);
            request.Content = new StringContent(JsonSerializer.Serialize(requestDto, JSON_SERIALIZER_OPTIONS), Encoding.UTF8, "application/json");
            return request;
        }

        return this.ReadServerSentEventsAsync(providerName, "chat completion", RequestBuilder, streamEnd, requestTracker, token);
    }

    /// <summary>
    /// Builds the message a user gets to see when a transcription request failed.
    /// </summary>
    /// <remarks>
    /// AI Studio always sends WebM/Opus. Some providers run their speech recognition behind a
    /// decoder which reads WAV only, and they answer with a bad request whose body says that it
    /// could not decode the file. Nobody can do anything about that inside AI Studio, so we name
    /// the likely cause and point at the provider instead of showing the raw message.
    /// </remarks>
    /// <param name="statusCode">The status code the provider answered with.</param>
    /// <param name="responseBody">The body the provider answered with.</param>
    /// <returns>The message to show, or an empty string when we have nothing to say.</returns>
    private string GetTranscriptionFailureUserMessage(HttpStatusCode statusCode, string responseBody)
    {
        var failureReason = this.ClassifyProviderRequestFailure(statusCode, responseBody);
        var classifiedMessage = this.GetProviderRequestFailureUserMessage(failureReason);
        if (!string.IsNullOrWhiteSpace(classifiedMessage))
            return classifiedMessage;

        if (IsUndecodableFormatFailure(statusCode, responseBody))
            return string.Format(TA("The provider '{0}' was not able to read the audio file. It probably does not support the WebM/Opus format which AI Studio sends. Please contact the provider about it."), this.NameForUser);

        var providerMessage = ReadProviderErrorMessage(responseBody);
        if (!string.IsNullOrWhiteSpace(providerMessage))
            return string.Format(TB("The provider '{0}' reported an error: {1}"), this.NameForUser, providerMessage);

        return string.Empty;
    }

    private static bool IsUndecodableFormatFailure(HttpStatusCode statusCode, string responseBody) => statusCode is HttpStatusCode.BadRequest && responseBody.Contains("not decode", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a transcription provider refused the media file itself rather than the request.
    /// </summary>
    /// <remarks>
    /// The provider gives the same answer for the same file every time, so sending it again only
    /// repeats the upload. That holds for a file which is too large or of a type the provider does
    /// not accept, and for a bad request which names the file as the faulty parameter, as OpenAI and
    /// the APIs compatible with it do, e.g., for a damaged recording. A provider which cannot decode
    /// WebM/Opus at all is the exception: it refuses every file the same way, and the user fixes
    /// that by choosing another provider, not by changing the file. Everything else, such as rate
    /// limits, keys, models, and outages, may pass.
    /// </remarks>
    /// <param name="statusCode">The status code the provider answered with.</param>
    /// <param name="responseBody">The body the provider answered with.</param>
    /// <returns>True, when the provider would refuse the unchanged file again.</returns>
    internal static bool IsMediaFileRejection(HttpStatusCode statusCode, string responseBody)
    {
        if (statusCode is HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.UnsupportedMediaType)
            return true;

        return statusCode is HttpStatusCode.BadRequest
               && !IsUndecodableFormatFailure(statusCode, responseBody)
               && string.Equals(ReadProviderErrorParameter(responseBody), "file", StringComparison.OrdinalIgnoreCase);
    }

    protected async Task<TranscriptionResult> PerformStandardTranscriptionRequest(RequestedSecret requestedSecret, Model transcriptionModel, string audioFilePath, Host host = Host.NONE, CancellationToken token = default)
    {
        try
        {
            using var form = new MultipartFormDataContent();
            var mimeType = Builder.FromFilename(audioFilePath);
        
            await using var fileStream = File.OpenRead(audioFilePath);
            using var fileContent = new StreamContent(fileStream);
            
            // Set the content type based on the file extension:
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
            
            // Add the file content to the form data:
            form.Add(fileContent, "file", Path.GetFileName(audioFilePath));

            //
            // Add the model name to the form data. Ensure that a model name is always provided.
            // Otherwise, the StringContent constructor will throw an exception.
            //
            var modelName = transcriptionModel.Id;
            if (string.IsNullOrWhiteSpace(modelName))
                modelName = "placeholder";
            
            form.Add(new StringContent(modelName), "model");

            //
            // Ask for the plain JSON format explicitly. We only ever read the 'text' field, so the
            // additional data of 'verbose_json' would be wasted anyway. More importantly, gateways
            // fill in a format of their own when the client names none: LiteLLM asks for
            // 'verbose_json' to get the duration it needs for its cost tracking, and the newer
            // transcription models of OpenAI reject that format.
            //
            form.Add(new StringContent("json"), "response_format");

            using var request = new HttpRequestMessage(HttpMethod.Post, host.TranscriptionURL);
            request.Content = form;

            // Handle the authorization header based on the provider:
            switch (this.Provider)
            {
                case LLMProviders.SELF_HOSTED:
                    if(requestedSecret.Success)
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await this.DecryptAPIKey(requestedSecret));
                    
                    break;
                
                case LLMProviders.FIREWORKS:
                    if(!requestedSecret.Success)
                    {
                        this.logger.LogError("No valid API key available for transcription request.");
                        return TranscriptionResult.Failure();
                    }
                    
                    //
                    // Fireworks gets the bare key, without the scheme 'Bearer'. Headers.Add would parse the key as
                    // an Authorization header, refuse one with a character such as '/' or '=', and quote the whole
                    // key in its exception. DecryptAPIKey already made sure that the key holds only printable ASCII,
                    // so it goes out as it is:
                    //
                    request.Headers.TryAddWithoutValidation("Authorization", await this.DecryptAPIKey(requestedSecret));
                    break;
                
                default:
                    if(!requestedSecret.Success)
                    {
                        this.logger.LogError("No valid API key available for transcription request.");
                        return TranscriptionResult.Failure();
                    }
                    
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await this.DecryptAPIKey(requestedSecret));
                    break;
            }

            this.logger.LogInformation("Uploading transcription media '{FileName}' with content type '{ContentType}' and {FileSize} bytes.",
                Path.GetFileName(audioFilePath),
                mimeType.TextRepresentation,
                fileStream.Length);
            using var response = await this.HttpClient.SendAsync(request, token);
            var responseBody = await response.Content.ReadAsStringAsync(token);
        
            if (!response.IsSuccessStatusCode)
            {
                this.logger.LogError("Transcription request failed with status code {ResponseStatusCode} and body: '{ResponseBody}'.", response.StatusCode, responseBody);
                var failureMessage = this.GetTranscriptionFailureUserMessage(response.StatusCode, responseBody);
                return IsMediaFileRejection(response.StatusCode, responseBody)
                    ? TranscriptionResult.Rejection(failureMessage)
                    : TranscriptionResult.Failure(failureMessage);
            }

            var transcriptionResponse = JsonSerializer.Deserialize<TranscriptionResponse>(responseBody, JSON_SERIALIZER_OPTIONS);
            if(transcriptionResponse is null)
            {
                this.logger.LogError("Was not able to deserialize the transcription response.");
                return TranscriptionResult.Failure();
            }

            return TranscriptionResult.FromText(transcriptionResponse.Text);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (ProviderRequestException e)
        {
            // We know what went wrong, e.g., a stored key which cannot be sent, and the user gets to read it:
            return TranscriptionResult.Failure(e.UserMessage);
        }
        catch (Exception e)
        {
            var isTimeout = this.IsTimeoutException(e, token);
            if (isTimeout)
                await this.SendTimeoutError("transcribing audio");

            this.logger.LogError(e, "Failed to perform transcription request: '{Message}'.", e.Message);
            if (!isTimeout && IsConnectionFailure(e))
                return TranscriptionResult.Failure(string.Format(TA("AI Studio could not send the media file to the provider '{0}', because the connection to it failed. Please try again."), this.NameForUser));

            return TranscriptionResult.Failure();
        }
    }

    /// <summary>
    /// Whether a request failed because the connection failed, before the provider answered.
    /// </summary>
    /// <remarks>
    /// This holds when the server cannot be reached and when the connection breaks off while the media file is on its
    /// way, e.g., when the provider closes it. The file has nothing to do with it, and the same file may go through on
    /// the next try. Without this distinction, the user reads that the provider could not transcribe the file.
    /// </remarks>
    /// <param name="exception">What the request threw.</param>
    /// <returns>True, when the connection failed without an answer of the provider.</returns>
    internal static bool IsConnectionFailure(Exception exception) => exception is HttpRequestException { StatusCode: null };
    
    /// <remarks>
    /// The cancellation token is not the last parameter, unlike everywhere else in this codebase:
    /// C# demands that a params parameter comes last.
    /// </remarks>
    protected async Task<IReadOnlyList<IReadOnlyList<float>>> PerformStandardTextEmbeddingRequest(RequestedSecret requestedSecret, Model embeddingModel, Host host = Host.NONE, CancellationToken token = default, params List<string> texts)
    {
        try
        {
            //
            // Add the model name to the form data. Ensure that a model name is always provided.
            // Otherwise, the StringContent constructor will throw an exception.
            //
            var modelName = embeddingModel.Id;
            if (string.IsNullOrWhiteSpace(modelName))
                modelName = "placeholder";
            
            // Prepare the HTTP embedding request:
            var payload = new EmbeddingRequest(modelName, texts);
            var embeddingRequest = JsonSerializer.Serialize(payload, JSON_SERIALIZER_OPTIONS);
            using var request = new HttpRequestMessage(HttpMethod.Post, host.EmbeddingURL);

            // Handle the authorization header based on the provider:
            switch (this.Provider)
            {
                case LLMProviders.SELF_HOSTED:
                    if(requestedSecret.Success)
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await this.DecryptAPIKey(requestedSecret));
                    
                    break;
                
                default:
                    if(!requestedSecret.Success)
                    {
                        this.logger.LogError("No valid API key available for embedding request.");
                        throw new ProviderRequestException(ProviderRequestFailureReason.INVALID_OR_MISSING_API_KEY, this.GetProviderRequestFailureUserMessage(ProviderRequestFailureReason.INVALID_OR_MISSING_API_KEY));
                    }

                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await this.DecryptAPIKey(requestedSecret));
                    break;
            }
            
            // Set the content:
            request.Content = new StringContent(embeddingRequest, Encoding.UTF8, "application/json");
            using var response = await this.HttpClient.SendAsync(request, token);
            var responseBody = await response.Content.ReadAsStringAsync(token);
        
            if (!response.IsSuccessStatusCode)
            {
                this.logger.LogError("Embedding request failed with status code {ResponseStatusCode} and body: '{ResponseBody}'.", response.StatusCode, responseBody);

                //
                // Thrown instead of shown: the caller knows whether this is one file out of
                // thousands being indexed in the background or the one thing the user just asked
                // for, and only it can decide how often the user should hear about it.
                //
                throw this.CreateEmbeddingRequestException(response.StatusCode, response.ReasonPhrase ?? string.Empty, responseBody, embeddingModel);
            }

            var embeddingResponse = JsonSerializer.Deserialize<EmbeddingResponse>(responseBody, JSON_SERIALIZER_OPTIONS);
            if (embeddingResponse is { Data: not null })
            {
                return embeddingResponse.Data
                    .Select(d => d.Embedding?.ToArray() ?? [])
                    .Cast<IReadOnlyList<float>>()
                    .ToArray();
            }
            else
            {
                this.logger.LogError("Was not able to deserialize the embedding response.");
                throw new ProviderRequestException(ProviderRequestFailureReason.INVALID_RESPONSE, this.GetProviderRequestFailureUserMessage(ProviderRequestFailureReason.INVALID_RESPONSE));
            }
        }
        catch (ProviderRequestException)
        {
            // Already classified and carrying its user message. Wrapping it again would only
            // replace what we know with the fact that something went wrong:
            throw;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            //
            // The caller stopped the work, e.g. because the user removed the data source while it
            // was being indexed. That is not a failure of the provider and must not be recorded
            // as one:
            //
            throw;
        }
        catch (Exception e)
        {
            var isTimeout = this.IsTimeoutException(e, token);
            if (isTimeout)
                await this.SendTimeoutError("creating embeddings");

            this.logger.LogError("Failed to perform embedding request: '{Message}'.", e.Message);
            throw this.CreateEmbeddingRequestException(e, isTimeout);
        }
    }
    
    /// <summary>
    /// Parse and convert API parameters from a provided JSON string into a dictionary,
    /// optionally merging additional parameters and removing specific keys.
    /// </summary>
    /// <param name="keysToRemove">Optional list of keys to remove from the final dictionary
    /// (case-insensitive). The parameters stream, model, and messages are removed by default.</param>
    protected IDictionary<string, object> ParseAdditionalApiParameters(
        params string[] keysToRemove)
    {
        if (!AdditionalApiParametersParser.TryParse(this.AdditionalJsonApiParameters, out var apiParameters, out var errorMessage))
        {
            this.logger.LogError("Failed to parse additional API parameters: {ExceptionMessage}", errorMessage);
            return new Dictionary<string, object>();
        }

        // Some keys are always removed because AI Studio sets them itself.
        var reservedKeys = keysToRemove.Concat(["stream", "model", "messages"]);
        return AdditionalApiParametersParser.RemoveKeys(apiParameters, reservedKeys);
    }
    
    protected static bool TryPopIntParameter(IDictionary<string, object> parameters, string key, out int value)
    {
        value = 0;
        if (!TryPopParameter(parameters, key, out var raw) || raw is null)
            return false;
        
        switch (raw)
        {
            case int i:
                value = i;
                return true;
            
            case long l and >= int.MinValue and <= int.MaxValue:
                value = (int)l;
                return true;
            
            case double d and >= int.MinValue and <= int.MaxValue:
                value = (int)d;
                return true;
            
            case decimal m and >= int.MinValue and <= int.MaxValue:
                value = (int)m;
                return true;
        }
        
        return false;
    }
    
    protected static bool TryPopBoolParameter(IDictionary<string, object> parameters, string key, out bool value)
    {
        value = false;
        if (!TryPopParameter(parameters, key, out var raw) || raw is null)
            return false;
        
        switch (raw)
        {
            case bool b:
                value = b;
                return true;
            
            case string s when bool.TryParse(s, out var parsed):
                value = parsed;
                return true;
            
            case int i:
                value = i != 0;
                return true;
            
            case long l:
                value = l != 0;
                return true;
            
            case double d:
                value = Math.Abs(d) > double.Epsilon;
                return true;
            
            case decimal m:
                value = m != 0;
                return true;
        }
        
        return false;
    }
    
    private static bool TryPopParameter(IDictionary<string, object> parameters, string key, out object? value)
    {
        value = null;
        if (parameters.Count == 0)
            return false;
        
        var foundKey = parameters.Keys.FirstOrDefault(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
        if (foundKey is null)
            return false;
        
        value = parameters[foundKey];
        parameters.Remove(foundKey);
        return true;
    }

}