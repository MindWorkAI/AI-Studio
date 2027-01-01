namespace AIStudio.Provider;

/// <summary>
/// What kept a request to a model from getting a whole answer, see ModelRequestFailure.
/// </summary>
public enum ModelRequestFailureKind
{
    /// <summary>
    /// The answer is missing, and nobody said why.
    /// </summary>
    UNKNOWN = 0,

    /// <summary>
    /// The provider answered with an error, in place of the stream or within it.
    /// </summary>
    PROVIDER_ERROR,
}