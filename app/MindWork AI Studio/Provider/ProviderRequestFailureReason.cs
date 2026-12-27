namespace AIStudio.Provider;

public enum ProviderRequestFailureReason
{
    NONE,
    INSUFFICIENT_QUOTA,
    TOO_MANY_REQUESTS,

    /// <summary>
    /// The provider does not serve the requested model.
    /// </summary>
    /// <remarks>
    /// This applies to gateways which route to other providers: the model exists, but the one
    /// meant to answer for it does not offer it.
    /// </remarks>
    MODEL_NOT_SUPPORTED_BY_PROVIDER,

    /// <summary>
    /// No usable API key was available, or the provider rejected the one we sent.
    /// </summary>
    /// <remarks>
    /// Both cases lead to the same place for the user: the key stored for this provider is not
    /// one the provider works with, and the settings are where they fix it.
    /// </remarks>
    INVALID_OR_MISSING_API_KEY,

    /// <summary>
    /// The stored API key contains a character which an HTTP header cannot carry, so the request was never sent.
    /// </summary>
    /// <remarks>
    /// Such a key was stored before AI Studio checked keys, or reached the keyring some other way.
    /// The provider never saw it, so this is no rejection of its own: the user has to enter the key
    /// again, or ask whoever provides it.
    /// </remarks>
    INVALID_API_KEY_CHARACTERS,

    /// <summary>
    /// The key was accepted, but the account is not allowed to do what we asked for.
    /// </summary>
    /// <remarks>
    /// Typical causes are a key without the required scope, a model the account has no access
    /// to, and providers which refuse requests from the user's region.
    /// </remarks>
    AUTHENTICATION_OR_PERMISSION_ERROR,

    /// <summary>
    /// The provider could not be reached, or said that it cannot serve requests right now.
    /// </summary>
    PROVIDER_UNAVAILABLE,

    /// <summary>
    /// The provider does not know the requested model at all.
    /// </summary>
    MODEL_NOT_FOUND,

    /// <summary>
    /// The text we sent was longer than the model accepts.
    /// </summary>
    CONTEXT_LENGTH_EXCEEDED,

    /// <summary>
    /// The request offered the model some tools, and the model cannot use them.
    /// </summary>
    /// <remarks>
    /// AI Studio assumes that a model it has never heard of is able to call tools. Most of them
    /// are, and new ones keep appearing faster than any list can follow. The few which are not
    /// say so when they are asked, and this is that answer.
    /// </remarks>
    TOOLS_NOT_SUPPORTED,

    /// <summary>
    /// The provider could not compile the schemas of the strict tools, because together they are too large.
    /// </summary>
    /// <remarks>
    /// Deliberately without a user message of its own: the same request without strict mode goes through, so
    /// the user only learns about it when that fails as well, in the words of the provider.
    /// </remarks>
    TOOL_SCHEMAS_TOO_LARGE,

    /// <summary>
    /// The provider cannot create embeddings at all.
    /// </summary>
    EMBEDDINGS_NOT_SUPPORTED,

    /// <summary>
    /// The provider answered successfully, but with something we were not able to read.
    /// </summary>
    INVALID_RESPONSE,

    /// <summary>
    /// The provider ended the answer before the model was done with it, where only a complete answer is of use.
    /// </summary>
    /// <remarks>
    /// Wherever the user reads the answer itself, this is no failure: the answer stays as far as it got, with a notice
    /// below it, see EarlyAnswerEnd.
    /// </remarks>
    ANSWER_ENDED_EARLY,

    /// <summary>
    /// The request failed and we were not able to tell why.
    /// </summary>
    /// <remarks>
    /// Deliberately without a user message of its own: what the provider itself said about the
    /// failure tells the user more than a sentence which says nothing.
    /// </remarks>
    UNKNOWN,
}