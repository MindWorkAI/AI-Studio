using AIStudio.Chat;
using AIStudio.Settings;

namespace AIStudio.Assistants.BeyondFactsLab;

/// <summary>
/// Creates the chats of the BeyondFacts Lab and readies them for a request.
/// </summary>
/// <remarks>
/// A chat of the lab has no profile, no chat template, and no data sources: its context is the prompt of the lab,
/// the guide, and the details of the preparation. The lab manages its tools itself: it names them for each request.
/// </remarks>
public static class BflThreadFactory
{
    /// <summary>
    /// Creates a chat which the person never sees and the lab never stores, e.g., for a research agent.
    /// </summary>
    /// <param name="name">The name of the chat, for the log.</param>
    /// <returns>The chat, with an ID of its own and without any messages.</returns>
    public static ChatThread CreateHidden(string name) => new()
    {
        ChatId = Guid.NewGuid(),
        WorkspaceId = Guid.Empty,
        Name = name,
        IncludeDateTime = true,
        SelectedProfile = Profile.NO_PROFILE.Id,
        SelectedChatTemplate = ChatTemplate.NO_CHAT_TEMPLATE.Id,
        SelectedToolIds = [],
        Blocks = []
    };

    /// <summary>
    /// Creates a chat of the lab, without any messages, restricted as its place demands, see BflChatTools.
    /// </summary>
    /// <param name="location">Where the chat belongs, e.g., to a step of a preparation.</param>
    /// <returns>The chat.</returns>
    public static ChatThread Create(BflThreadLocation location)
    {
        var thread = new ChatThread
        {
            ChatId = location.ChatId,
            WorkspaceId = Guid.Empty,
            Name = location.ChatName,
            IncludeDateTime = true,
            SelectedProfile = Profile.NO_PROFILE.Id,
            SelectedChatTemplate = ChatTemplate.NO_CHAT_TEMPLATE.Id,
            SelectedToolIds = [],
            Blocks = []
        };

        BflChatTools.Restrict(thread, location);
        return thread;
    }

    /// <summary>
    /// Readies a chat for the next request: its prompt and provider, and what a chat does not store.
    /// </summary>
    /// <remarks>
    /// The system prompt is put together anew for every request, so a changed detail or form of address counts from
    /// the next answer on.
    /// </remarks>
    /// <param name="thread">The chat.</param>
    /// <param name="provider">The provider which answers.</param>
    /// <param name="systemPrompt">The system prompt of the chat, see BflPromptComposer.</param>
    /// <param name="toolIds">The tools the model may use in this request; none when left out. The request still leaves out every tool which may not run, see ToolRegistry.GetRunnableToolsAsync.</param>
    /// <param name="approvedToolCollectionIds">The tool collections the person allowed beforehand, for a hidden chat whose calls nobody can confirm, see BflWebResearchConsent; none when left out. They replace what the chat held, in a set of its own, and so does an empty set for the tools allowed by themselves, see ChatThread.ApprovedToolIds: a hidden copy of a conversation must neither run with an allowance of the conversation which the consent no longer covers, nor carry the consent into the conversation, which the lab stores. A chat the person sees passes none, asks for each call instead, and keeps what the person allowed there.</param>
    public static void PrepareForRequest(ChatThread thread, AIStudio.Settings.Provider provider, string systemPrompt, IEnumerable<string>? toolIds = null, IEnumerable<string>? approvedToolCollectionIds = null)
    {
        if (approvedToolCollectionIds is not null)
        {
            thread.ApprovedToolCollectionIds = new(approvedToolCollectionIds, StringComparer.Ordinal);
            thread.ApprovedToolIds = new(StringComparer.Ordinal);

            // No allowance, but the hidden copy and the conversation have nothing to do with each other here either:
            thread.LoadedToolIds = [];
        }

        thread.SystemPrompt = systemPrompt;
        thread.SelectedProvider = provider.Id;
        thread.SelectedProfile = Profile.NO_PROFILE.Id;
        thread.SelectedChatTemplate = ChatTemplate.NO_CHAT_TEMPLATE.Id;
        thread.DataSourceOptions.DisableDataSources = true;
        thread.RuntimeComponent = Tools.Components.BEYOND_FACTS_LAB_ASSISTANT;
        thread.RuntimeAssistantName = string.Empty;
        thread.RuntimeSelectedToolIds = [.. toolIds ?? []];
        thread.RuntimeToolsAreAssistantManaged = true;
    }
}