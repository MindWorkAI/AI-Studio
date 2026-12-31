using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;

/// <summary>
/// A look at the folders of the mailboxes, as the model asked for it and as far as it was allowed.
/// </summary>
/// <param name="Mailboxes">The mailboxes whose folders to list, in the order they are offered.</param>
/// <param name="Name">What the model wrote to find folders by, or null for all folders.</param>
/// <param name="Words">The words of it, all of which the path of a folder has to contain. None for all folders.</param>
/// <param name="Page">The page, starting at 1; above 1 only for a single mailbox.</param>
internal sealed record ListMailFoldersRequest(IReadOnlyList<DataSourceMailbox> Mailboxes, string? Name, IReadOnlyList<string> Words, int Page);