namespace AIStudio.Agents.Harnesses;

/// <summary>
/// The IDs of agent teams, their roles, and the stations of their flows, such as business_team.
/// </summary>
/// <remarks>
/// They end up in stored sessions, in the settings of organizations, where a dot parts the ID of a team from the one of a
/// role, and as roles in the calls of a model.
/// </remarks>
public static class AgentHarnessIds
{
    /// <summary>
    /// The team for office work, which comes with the app and is the default.
    /// </summary>
    public const string BUSINESS_TEAM = "business_team";

    /// <summary>
    /// What an ID has to look like, for the log.
    /// </summary>
    public const string RULE = "An ID begins with a letter and has up to 64 lowercase letters from a to z, digits, and underscores.";

    private const int MAXIMUM_LENGTH = 64;

    /// <summary>
    /// Whether a text may be an ID.
    /// </summary>
    /// <param name="id">The text.</param>
    public static bool IsValid(string id) => id.Length is > 0 and <= MAXIMUM_LENGTH && char.IsAsciiLetterLower(id[0]) && id.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '_');
}