using System.Text.Json.Serialization;

using AIStudio.Agents.Harnesses;
using AIStudio.Chat;
using AIStudio.Tools.FileSearch;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// One task which the user gave to the agent team, and how far it has got.
/// </summary>
/// <remarks>
/// This is the file session.json. Everything which grows with the work lies next to it: the events, the chats of the
/// runs, the materials, and the result, see AgentStorage. Hence, the file stays small enough to be stored often.<br/><br/>
///
/// Older versions of AI Studio read sessions which a newer one stored, since organizations update late. They show such a
/// session, but never store it again, see IsReadOnly. What they have to take an unknown value for stands in
/// AgentEnumConverterFactory.
/// </remarks>
public sealed class AgentSession
{
    /// <summary>
    /// The version of the format in which this version of AI Studio writes a session, with everything in its folder.
    /// </summary>
    /// <remarks>
    /// Whoever changes the format raises it, also when a property is merely added: an older version would lose that
    /// property when it stores the file again, so it only reads what has a higher version.
    /// </remarks>
    public const int CURRENT_FORMAT_VERSION = 1;

    /// <summary>
    /// The names of the folders in which the session lies. They are not part of the file, so a copied folder is a session of its own.
    /// </summary>
    [JsonIgnore]
    public AgentSessionKey Key { get; set; } = new(AgentWorkspace.DEFAULT_WORKSPACE_ID, Guid.NewGuid());

    /// <summary>
    /// The version of the format the file was written in.
    /// </summary>
    [JsonRequired]
    public int FormatVersion { get; set; } = CURRENT_FORMAT_VERSION;

    /// <summary>
    /// Whether a newer version of AI Studio stored the session, so that this one may show and delete it, but not write into it.
    /// </summary>
    [JsonIgnore]
    public bool IsReadOnly => this.FormatVersion > CURRENT_FORMAT_VERSION;

    /// <summary>
    /// What the list of the sessions shows.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// What the user wants to have done, in the words of the user.
    /// </summary>
    public string Task { get; set; } = string.Empty;

    /// <summary>
    /// The ID of the team which does the task.
    /// </summary>
    public string HarnessId { get; set; } = string.Empty;

    /// <summary>
    /// The name the team had when the session was created, for when nobody knows the team any more, e.g., since its plugin is gone.
    /// </summary>
    public string HarnessName { get; set; } = string.Empty;

    /// <summary>
    /// How the team works, without the roles which could not work when the session was created, see AgentTeamReadiness.
    /// </summary>
    /// <remarks>
    /// The user agreed to this flow, so the session keeps to it, whatever becomes of the team later. A session without one
    /// can only be read.
    /// </remarks>
    public AgentFlow Flow { get; set; } = new();

    /// <summary>
    /// How far the work has got.
    /// </summary>
    public AgentSessionStatus Status { get; set; }

    /// <summary>
    /// When the session was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// When the session was stored last.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// How the team wants to do the task, or null before it has a plan.
    /// </summary>
    public AgentPlan? Plan { get; set; }

    /// <summary>
    /// The ID of the provider which each role uses, by the ID of the role. A role which is missing uses the provider of the settings.
    /// </summary>
    public Dictionary<string, string> ProviderIdByRole { get; set; } = [];

    /// <summary>
    /// What the team may use at most.
    /// </summary>
    public AgentSessionBudget Budget { get; set; } = new();

    /// <summary>
    /// What the task demands of everybody who reads it, because of where it was written, e.g., in a chat which read mails.
    /// </summary>
    /// <remarks>
    /// Each run has restrictions of its own on top of them, which stay with its chat and the materials it wrote. A file
    /// which lost this property counts as unreadable instead of as public.
    /// </remarks>
    [JsonRequired]
    public ChatRestrictions Restrictions { get; set; } = ChatRestrictions.NONE;

    /// <summary>
    /// The folders of the user which the team may read for this task, next to those of the settings.
    /// </summary>
    /// <remarks>
    /// Only for reading: AgentStorage takes every other access away whenever it reads or writes a session. The team
    /// writes into a folder of the session itself.
    /// </remarks>
    public List<ChatFolder> Folders { get; set; } = [];
}