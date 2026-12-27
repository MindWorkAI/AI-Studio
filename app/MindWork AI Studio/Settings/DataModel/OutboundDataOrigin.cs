namespace AIStudio.Settings.DataModel;

/// <summary>
/// What kind of source brought the internal content into a chat which restricts where it may
/// still send data.
/// </summary>
public enum OutboundDataOrigin
{
    /// <summary>
    /// No source: the chat holds no internal content, so nothing restricts it.
    /// </summary>
    NONE = 0,

    /// <summary>
    /// A configured mailbox.
    /// </summary>
    MAILBOX,

    /// <summary>
    /// A search of the configured Confluence wiki.
    /// </summary>
    CONFLUENCE_WIKI,

    /// <summary>
    /// An internal web page: one read from a private or otherwise non-public address, such as one
    /// in the intranet or behind a VPN, or a page of the configured wiki, whatever its address.
    /// </summary>
    INTERNAL_WEB_PAGE,

    /// <summary>
    /// A configured data source, such as a local folder or an ERI server, whose passages reached the
    /// model: found by Semantic Search or by the classic RAG process.
    /// </summary>
    DATA_SOURCE,

    /// <summary>
    /// A preparation of the BeyondFacts Lab, which the chat of every one of its steps holds from the start: details,
    /// material, and work states which may be unpublished. The lab searches the web in agents of its own, which receive
    /// the public details about the event only, see BflResearchRunner.
    /// </summary>
    BEYOND_FACTS_LAB,

    /// <summary>
    /// A search of the files on the computer of the user, whose names reached the model, see FindFilesTool.
    /// </summary>
    LOCAL_FILES,
}