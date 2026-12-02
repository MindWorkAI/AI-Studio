using AIStudio.Chat;
using AIStudio.Settings;

namespace AIStudio.Assistants;

/// <summary>
/// Builds the threads in which assistants send their requests.
/// </summary>
/// <remarks>
/// The requests of an assistant and the dialog which shows the system prompt of the next one start
/// from the same threads, so that what the dialog shows cannot drift apart from what is sent. Who
/// runs a thread is set afterward, see AssistantBase.AssignRuntimeIdentity.
/// </remarks>
internal static class AssistantThreads
{
    /// <summary>
    /// The thread of a run of an assistant, whose answer the user sees and may continue in a chat.
    /// </summary>
    /// <param name="systemPrompt">The system prompt of the assistant.</param>
    /// <param name="includeDateTime">Whether the current date and time go in front of the system prompt.</param>
    /// <param name="providerId">The ID of the selected provider.</param>
    /// <param name="profileId">The ID of the selected profile, or that of Profile.NO_PROFILE where the assistant allows none.</param>
    /// <param name="workspaceId">The workspace of the thread, or Guid.Empty for none.</param>
    /// <param name="name">The name of the thread.</param>
    /// <returns>A new thread without content.</returns>
    public static ChatThread ForRun(string systemPrompt, bool includeDateTime, string providerId, string profileId, Guid workspaceId, string name) => new()
    {
        IncludeDateTime = includeDateTime,
        SelectedProvider = providerId,
        SelectedProfile = profileId,
        SystemPrompt = systemPrompt,
        WorkspaceId = workspaceId,
        ChatId = Guid.NewGuid(),
        Name = name,
        Blocks = [],
    };

    /// <summary>
    /// A thread which the user never sees, for one request among many, e.g., a section of a document.
    /// </summary>
    /// <remarks>
    /// It gets no tools, since the request carries all the model needs, no profile, and no date.
    /// </remarks>
    /// <param name="systemPrompt">The system prompt of the request.</param>
    /// <param name="providerId">The ID of the selected provider.</param>
    /// <param name="name">The name of the thread.</param>
    /// <returns>A new thread without content.</returns>
    public static ChatThread ForPrivateRequest(string systemPrompt, string providerId, string name) => new()
    {
        IncludeDateTime = false,
        SelectedProvider = providerId,
        SelectedProfile = Profile.NO_PROFILE.Id,
        SelectedToolIds = [],
        SystemPrompt = systemPrompt,
        WorkspaceId = Guid.Empty,
        ChatId = Guid.NewGuid(),
        Name = name,
        Blocks = [],
        RuntimeSelectedToolIds = [],
        RuntimeToolsAreAssistantManaged = true,
    };
}