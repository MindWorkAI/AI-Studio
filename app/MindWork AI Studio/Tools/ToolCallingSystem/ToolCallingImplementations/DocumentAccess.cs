namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;

/// <summary>
/// From where Read Web Page reads documents, such as PDFs, Word files, presentations, or spreadsheets.
/// </summary>
/// <remarks>
/// Stored and configured by name, so a member must never be renamed: an organization addresses
/// these in its configuration, and a user has one of them saved.<br/><br/>
/// The levels besides OFF carry the names of OutboundDataRestriction, and the options show its
/// names, see ToolSettingsOptionSources.DOCUMENT_ACCESS: a configured service means the same in
/// both settings, so an organization reads one wording for both.<br/><br/>
/// ONLY_CONFIGURED_SERVICES is the default. Much of what an organization knows lies in the
/// documents of its intranet and its wiki, while a public document is one more way for a stranger
/// to reach the model with text of their choosing.
/// </remarks>
public enum DocumentAccess
{
    /// <summary>
    /// Read no documents, only pages and text formats.
    /// </summary>
    OFF,

    /// <summary>
    /// Read internal documents only, those of the services configured in AI Studio: the configured
    /// wiki, whatever its address, and a non-public address, which only the allowed private hosts
    /// reach. See ReadWebPageTool.IsInternalAddress.
    /// </summary>
    ONLY_CONFIGURED_SERVICES,

    /// <summary>
    /// Read internal documents, and those whose address was given in the chat, the same addresses
    /// OutboundDataRestriction.ONLY_LINKS_FROM_CHAT lets a chat read as pages. See
    /// ChatThread.IsWebAddressGivenToTheModel: an address the user wrote or a tool returned counts,
    /// one the model chose itself does not. The address requested counts, not the one a redirect
    /// leads to, as with the free address choice.
    /// </summary>
    /// <remarks>
    /// While the free address choice is off, the tool reads given addresses only, so this level then
    /// reads the same documents as UNRESTRICTED. It differs once the model may choose addresses.
    /// </remarks>
    ONLY_LINKS_FROM_CHAT,

    /// <summary>
    /// Read documents from every address the tool may read.
    /// </summary>
    UNRESTRICTED,
}