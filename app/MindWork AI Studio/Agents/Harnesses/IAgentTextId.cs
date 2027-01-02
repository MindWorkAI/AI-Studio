namespace AIStudio.Agents.Harnesses;

/// <summary>
/// The ID of an agent team, of one of its roles, or of a station of its flow.
/// </summary>
/// <remarks>
/// Such an ID is a text which people can read, neither a number nor an enumeration: it stands in stored sessions and in
/// the settings of organizations, a model names a role by it, and a plugin may bring a team with IDs of its own.<br/><br/>
///
/// Each of the three has a type of its own, because a station often has the same ID as the role which works there. Mixing
/// up the two would go unnoticed until one of them gets another ID.<br/><br/>
///
/// An ID says nothing about whether it is valid, or whether there is anything with this ID: its text may come from a plugin
/// or from a stored session. AgentHarnessValidator checks both.
/// </remarks>
/// <typeparam name="TSelf">The type of the ID itself.</typeparam>
public interface IAgentTextId<TSelf> where TSelf : struct, IAgentTextId<TSelf>
{
    /// <summary>
    /// The text of the ID. Empty when there is none, never null.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Takes a text for an ID, without checking it.
    /// </summary>
    /// <param name="value">The text.</param>
    public static abstract TSelf Of(string value);
}