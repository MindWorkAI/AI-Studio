namespace AIStudio.Agents.Harnesses;

/// <summary>
/// What a tool lets an agent do, as far as it matters to the user who starts a team.
/// </summary>
/// <remarks>
/// AI Studio shows them for each role, taken from the tools the role really has, so no team can claim less than its
/// roles may do. A tool without any right only computes, or looks something up inside AI Studio.
/// </remarks>
[Flags]
public enum AgentToolRights
{
    /// <summary>
    /// Nothing the user has to know about.
    /// </summary>
    NONE = 0,

    /// <summary>
    /// Reads what belongs to the user or their organization: files, mails, data sources, or the wiki.
    /// </summary>
    READS_PRIVATE_CONTENT = 1,

    /// <summary>
    /// Sends what the model wrote to services somebody else runs: a search engine, a web page, or a database of papers.
    /// </summary>
    SEARCHES_THE_WEB = 2,

    /// <summary>
    /// Creates files.
    /// </summary>
    CREATES_FILES = 4,

    /// <summary>
    /// Changes something which existed before, such as the mails in a mailbox.
    /// </summary>
    CHANGES_CONTENT = 8,
}