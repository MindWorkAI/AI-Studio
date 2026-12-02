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

    /// <summary>
    /// A thread which the user never sees, for one file of a batch.
    /// </summary>
    /// <remarks>
    /// Like a private request, it gets no profile and no date. Unlike one, it gets the tools the user
    /// picked for the job: the batch builds its own throwaway thread per file instead of going through
    /// the thread of the assistant, so it has to hand the tools over itself. They always count as
    /// managed by the assistant, since a batch run takes its tools from the selected policy or from its
    /// own field, never from the tool selection in the footer.
    /// </remarks>
    /// <param name="systemPrompt">The system prompt of the batch.</param>
    /// <param name="providerId">The ID of the selected provider.</param>
    /// <param name="name">The name of the thread.</param>
    /// <param name="selectedToolIds">The tools the user picked for the job.</param>
    /// <param name="runnableToolIds">The tools among them which the request may run, see AssistantBase.GetRunnableToolIds.</param>
    /// <returns>A new thread without content.</returns>
    public static ChatThread ForBatchFile(string systemPrompt, string providerId, string name, IEnumerable<string> selectedToolIds, IEnumerable<string> runnableToolIds) => new()
    {
        IncludeDateTime = false,
        SelectedProvider = providerId,
        SelectedProfile = Profile.NO_PROFILE.Id,
        SelectedToolIds = [..selectedToolIds],
        SystemPrompt = systemPrompt,
        WorkspaceId = Guid.Empty,
        ChatId = Guid.NewGuid(),
        Name = name,
        Blocks = [],
        RuntimeSelectedToolIds = [..runnableToolIds],
        RuntimeToolsAreAssistantManaged = true,
    };
}