using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.FileSearch;

/// <summary>
/// Tells the user what became of the folders they added to the file search of a chat.
/// </summary>
/// <remarks>
/// The folder dialog of the tool selection and a folder dropped onto the chat say the same, so the
/// texts live here once.
/// </remarks>
internal static class ChatSearchFolderNotices
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ChatSearchFolderNotices).Namespace, nameof(ChatSearchFolderNotices));

    /// <summary>
    /// Reports the folders which were added, and those which were refused.
    /// </summary>
    /// <remarks>
    /// A folder the chat searched already needs no word: nothing changed for it.
    /// </remarks>
    /// <param name="messageBus">The bus which shows the messages.</param>
    /// <param name="additions">What became of the folders.</param>
    public static async Task ReportAsync(MessageBus messageBus, ChatSearchFolderAdditions additions)
    {
        if (additions.Added.Count > 0)
            await messageBus.SendSuccess(new(AppIcons.FIND_FILES, additions.Added.Count == 1
                ? string.Format(TB("The AI may now search the folder '{0}' in this chat."), FileSearchRoots.NameOf(additions.Added[0]))
                : string.Format(TB("The AI may now search these folders in this chat: {0}"), NamesOf(additions.Added))));

        if (additions.Excluded.Count > 0)
            await messageBus.SendWarning(new(AppIcons.WARNING, additions.Excluded.Count == 1
                ? string.Format(TB("The exclusion list in the settings of Find Files leaves out the folder '{0}', so the AI cannot search it."), FileSearchRoots.NameOf(additions.Excluded[0]))
                : string.Format(TB("The exclusion list in the settings of Find Files leaves out these folders, so the AI cannot search them: {0}"), NamesOf(additions.Excluded))));

        if (additions.Missing.Count > 0)
            await messageBus.SendWarning(new(AppIcons.WARNING, additions.Missing.Count == 1
                ? string.Format(TB("The folder '{0}' could not be found."), additions.Missing[0])
                : string.Format(TB("These folders could not be found: {0}"), string.Join(", ", additions.Missing))));
    }

    private static string NamesOf(IReadOnlyList<string> folders) => string.Join(", ", folders.Select(folder => $"'{FileSearchRoots.NameOf(folder)}'"));
}