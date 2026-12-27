using AIStudio.Chat;
using AIStudio.Settings;

namespace AIStudio.Components;

public sealed class ChatComposerState
{
    public string UserInput { get; private set; } = string.Empty;

    public HashSet<FileAttachment> FileAttachments { get; } = [];

    public bool HasUserDraft { get; private set; }

    public bool HasComposerContent => !string.IsNullOrWhiteSpace(this.UserInput) || this.FileAttachments.Count > 0;

    public bool HasVisibleUserDraft => this.HasUserDraft && (!string.IsNullOrWhiteSpace(this.UserInput) || this.FileAttachments.Count > 0);

    public void ApplyTemplate(ChatTemplate chatTemplate)
    {
        this.UserInput = chatTemplate.PredefinedUserPrompt;
        this.FileAttachments.Clear();
        foreach (var attachment in chatTemplate.FileAttachments)
            this.FileAttachments.Add(attachment.Normalize());

        this.HasUserDraft = false;
    }

    public void SetUserInput(string? userInput)
    {
        this.UserInput = userInput ?? string.Empty;
        this.HasUserDraft = !string.IsNullOrWhiteSpace(userInput);
    }

    public void SetSystemInput(string? userInput)
    {
        this.UserInput = userInput ?? string.Empty;
        this.HasUserDraft = false;
    }

    public void MarkUserDraft()
    {
        this.HasUserDraft = true;
    }

    public void ReplaceFileAttachments(IEnumerable<FileAttachment> fileAttachments)
    {
        this.FileAttachments.Clear();
        foreach (var attachment in fileAttachments)
            this.FileAttachments.Add(attachment.Normalize());
    }

    public void Clear()
    {
        this.UserInput = string.Empty;
        this.FileAttachments.Clear();
        this.HasUserDraft = false;
    }

    /// <summary>
    /// Brings the message the user had not sent yet back into the composer.
    /// </summary>
    /// <remarks>
    /// The draft holds only what the user wrote or attached, so whatever it holds counts as their
    /// message. An empty draft leaves the composer free for a chat template.
    /// </remarks>
    /// <param name="draft">The draft of the chat.</param>
    public void RestoreFromDraft(ChatDraft draft)
    {
        this.UserInput = draft.Text;
        this.ReplaceFileAttachments(draft.FileAttachments);
        this.HasUserDraft = !draft.IsEmpty;
    }

    /// <summary>
    /// Copies the message the user started, so that it can come back without this composer.
    /// </summary>
    /// <remarks>
    /// The copy is a draft of its own: whatever happens to the composer afterward leaves it as it is.
    /// </remarks>
    /// <returns>The text and the attachments of the message, or null when the composer holds no message of the user, e.g., only what a chat template put there.</returns>
    public ChatDraft? CopyUserDraft()
    {
        if (!this.HasVisibleUserDraft)
            return null;

        var copy = new ChatDraft();
        copy.SetText(this.UserInput);
        copy.MirrorAttachments(this.FileAttachments);
        return copy;
    }
}