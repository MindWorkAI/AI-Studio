namespace AIStudio.Tools;

/// <summary>
/// Where a file lies, as far as the user needs to know: in a folder of their own, or in a folder which AI Studio keeps
/// itself below its data directory.
/// </summary>
/// <remarks>
/// A path in the data directory means nothing to the user and holds the user name of the system, so the list of
/// attached files names such a folder instead of showing it, see AppFileLocationExtensions. The order of the members
/// is the order of the folders in that list: the folders of the user first.
/// </remarks>
public enum AppFileLocation
{
    /// <summary>A folder of the user, outside the data directory, or any path while the data directory is not known.</summary>
    OUTSIDE_DATA_DIRECTORY,

    /// <summary>The transcripts in the attachments folder of a stored chat.</summary>
    CHAT_TRANSCRIPTS,

    /// <summary>The documents the AI loaded from the web, in the attachments folder of a stored chat.</summary>
    CHAT_WEB_DOCUMENTS,

    /// <summary>The temporary folder of AI Studio, see TemporaryFiles, such as a transcript of a chat not stored yet.</summary>
    TEMPORARY_FOLDER,

    /// <summary>The folder of the plugins, such as an attachment which a chat template of a plugin brings along.</summary>
    PLUGIN_FOLDER,

    /// <summary>Any other folder below the data directory.</summary>
    DATA_DIRECTORY,
}