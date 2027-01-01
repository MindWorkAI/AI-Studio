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

    /// <summary>
    /// The provider could not be reached, or the connection broke before its answer began.
    /// </summary>
    NO_CONNECTION,

    /// <summary>
    /// The connection broke while the answer arrived.
    /// </summary>
    STREAM_BROKE_OFF,

    /// <summary>
    /// The request took longer than the time limit of the app settings allows, all attempts together.
    /// </summary>
    TIME_LIMIT,
}