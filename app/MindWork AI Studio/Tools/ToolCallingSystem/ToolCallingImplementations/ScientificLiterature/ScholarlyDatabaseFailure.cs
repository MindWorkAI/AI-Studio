namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Why a database of scientific literature did not answer a request.
/// </summary>
internal enum ScholarlyDatabaseFailure
{
    /// <summary>
    /// The database answered with an error, or in a way AI Studio does not understand.
    /// </summary>
    ERROR,

    /// <summary>
    /// The database could not be reached.
    /// </summary>
    UNREACHABLE,

    /// <summary>
    /// The database took too long.
    /// </summary>
    TIMED_OUT,

    /// <summary>
    /// The database refused access.
    /// </summary>
    ACCESS_REFUSED,

    /// <summary>
    /// The database wants fewer requests for now.
    /// </summary>
    ASKED_TO_WAIT,

    /// <summary>
    /// Too many requests of this app waited for the database, so this one was not sent.
    /// </summary>
    TOO_MANY_REQUESTS_WAITING,
}