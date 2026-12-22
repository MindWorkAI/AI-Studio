using System.Text.Json;

using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Chat;

/// <summary>
/// Everything a conversation would put into the next request, sorted by how it can be counted.
/// </summary>
/// <remarks>
/// Collected here rather than while counting, so that what counts towards a token budget is one
/// question with one answer which a test can ask. It follows what the message builder actually
/// sends: the system prompt, the schema of every tool the model may call, the text of every block,
/// and the attachments hanging off those blocks -- plus whatever is standing in the composer but
/// has not been sent yet, because that is the part a person is deciding about while they look at
/// the number.
///
/// And, while a request is running, what its tools have returned so far. That is the one part
/// which is not about the next request but about the one in flight: it is what the model is
/// reading at this moment, it is what fills the window while somebody watches, and it is gone
/// again once the answer stands.
///
/// The three are kept apart, and nothing stands in two of them. The conversation so far is what a
/// provider may already have counted exactly; the draft is what nobody has counted yet; and the
/// tool conversation is what the number will lose again once the answer is there. Each of them is
/// counted once and named on its own, so that a person can tell which part they are looking at.
/// </remarks>
public sealed record ConversationParts
{
    /// <summary>
    /// A conversation with nothing in it.
    /// </summary>
    public static readonly ConversationParts NOTHING = new();

    /// <summary>
    /// The texts of the conversation which go into the request as they are.
    /// </summary>
    public IReadOnlyList<string> Texts { get; init; } = [];

    /// <summary>
    /// The texts of the conversation which are still being written.
    /// </summary>
    /// <remarks>
    /// They cost exactly what the others cost; what sets them apart is that they will never be seen
    /// again in this shape. An answer being streamed is a different text three seconds later -- so
    /// remembering what it cost fills memory with answers nobody will ask for again.
    /// </remarks>
    public IReadOnlyList<string> GrowingTexts { get; init; } = [];

    /// <summary>
    /// What the tools of the running request have returned so far, along with the calls to them.
    /// </summary>
    /// <remarks>
    /// Growing in the same way as the answer being streamed, and measured the same way. It travels
    /// with every further round of one request and with nothing after that, so it is measured while
    /// it matters and forgotten when the answer is there.
    /// </remarks>
    public IReadOnlyList<string> ToolConversation { get; init; } = [];

    /// <summary>
    /// The documents of the conversation whose content is put into the request, and the images whose stored texts are, see
    /// FileAttachment.ProvenanceId.
    /// </summary>
    public IReadOnlyList<FileAttachment> Documents { get; init; } = [];

    /// <summary>
    /// How many images of the conversation nobody can count: they travel along themselves, or the next request gets a text
    /// about them first, see ImagesAreDescribed.
    /// </summary>
    public int Images { get; init; }

    /// <summary>
    /// Whether the model gets texts about the images instead of the images. The images counted here have none yet.
    /// </summary>
    public bool ImagesAreDescribed { get; init; }

    /// <summary>
    /// What stands in the composer, or an empty string when nothing does.
    /// </summary>
    /// <remarks>
    /// Changes with the next pause, so it is measured like the texts which are still being written.
    /// </remarks>
    public string DraftText { get; init; } = string.Empty;

    /// <summary>
    /// The documents attached to the composer, and the images with stored texts, e.g., of a message being edited.
    /// </summary>
    public IReadOnlyList<FileAttachment> DraftDocuments { get; init; } = [];

    /// <summary>
    /// How many images attached to the composer nobody can count, in the same way as those of the conversation.
    /// </summary>
    /// <remarks>
    /// Apart from the images of the conversation, because only those can be part of what a
    /// provider has already counted.
    /// </remarks>
    public int DraftImages { get; init; }

    /// <summary>
    /// Collects what a conversation would send.
    /// </summary>
    /// <remarks>
    /// Blocks without text are skipped, because the message builder skips them too: a block whose
    /// text is empty never becomes a message, whatever else hangs off it. What such a block may
    /// still carry is the tool conversation of a request which is running right now -- that one
    /// does travel, and it is read before the text is looked at.
    /// </remarks>
    /// <param name="thread">The conversation so far, or null when there is none yet.</param>
    /// <param name="systemPrompt">
    /// The system prompt as it would be sent, which is not the one a person typed: a chat template
    /// may replace it, the retrieved data of a data source is appended to it, a profile adds a
    /// paragraph, and the tool policy adds another.
    /// </param>
    /// <param name="draft">What stands in the composer.</param>
    /// <param name="draftAttachments">What is attached to the composer.</param>
    /// <param name="imageCheck">
    /// What the next request does with the attached images, see AttachedImageService.Check, or null for a request which
    /// is running, whose messages already say it, see ContentText.RuntimePreparedImages.
    /// </param>
    /// <param name="toolDefinitions">
    /// The tools the model may call, filtered for the provider the same way they are before
    /// sending, or null when there are none.
    /// </param>
    /// <returns>The parts of the conversation.</returns>
    public static ConversationParts Of(ChatThread? thread, string systemPrompt, string draft, IEnumerable<FileAttachment>? draftAttachments, AttachedImageCheck? imageCheck, IEnumerable<ToolDefinition>? toolDefinitions)
    {
        var texts = new List<string>();
        var growing = new List<string>();
        var toolConversation = new List<string>();
        var documents = new List<FileAttachment>();
        var images = 0;

        if (!string.IsNullOrWhiteSpace(systemPrompt))
            texts.Add(systemPrompt);

        //
        // The tools ride along beside the messages, one schema each, in every single request of a
        // conversation. Counted with the lasting texts rather than with the growing ones: a schema
        // is the same string all session long, so measuring it once and remembering it is exactly
        // what the cache is for.
        //
        foreach (var definition in toolDefinitions ?? [])
            texts.Add(Describe(definition));

        if (thread is not null)
        {
            //
            // Blocks hidden from the user are counted like any other. They are hidden on the screen,
            // not in the request: the message builder sends them, so they take their tokens whether
            // or not anybody can see them.
            //
            foreach (var block in thread.Blocks)
            {
                if (block.ContentType is not ContentType.TEXT || block.Content is not ContentText text)
                    continue;

                //
                // Asked before the text is, because while a model calls tools there is no text yet:
                // the answer arrives in one piece at the end, and everything in between travels as
                // the tool conversation. A block skipped for having nothing to say is exactly the
                // block whose request is growing the fastest.
                //
                toolConversation.AddRange(text.PendingToolConversation);

                if (string.IsNullOrWhiteSpace(text.Text))
                    continue;

                //
                // An earlier answer travels with the note of the tools and sources it rested on, see
                // ToolCallHistoryNote.TextForModel, so it is counted with it. The note of an answer does
                // not change anymore, so the text stays the same and its count stays in the cache.
                //
                if (text.IsStreaming)
                    growing.Add(text.Text);
                else
                    texts.Add(ToolCallHistoryNote.TextForModel(block, text.Text));

                images += Sort(text.FileAttachments, text.RuntimePreparedImages, imageCheck, texts, documents);
            }
        }

        //
        // Sorted the same way as the attachments of the conversation, into lists of their own.
        //
        var draftDocuments = new List<FileAttachment>();
        var draftImages = draftAttachments is null ? 0 : Sort(draftAttachments, PreparedImages.NOT_PREPARED, imageCheck, [], draftDocuments);

        return new()
        {
            Texts = texts,
            GrowingTexts = growing,
            ToolConversation = toolConversation,
            Documents = documents,
            Images = images,
            ImagesAreDescribed = imageCheck is { Delivery: ImageDelivery.DESCRIBED },
            DraftText = string.IsNullOrWhiteSpace(draft) ? string.Empty : draft,
            DraftDocuments = draftDocuments,
            DraftImages = draftImages,
        };
    }

    /// <summary>
    /// What one tool costs the request it is offered in.
    /// </summary>
    /// <remarks>
    /// Its name, what it tells the model it does, and the arguments it takes -- that is what the
    /// provider adapters put into the tool list of the request body. The wire shape differs
    /// between the APIs: they name the fields differently, and a strict schema is rewritten for
    /// the OpenAI ones. None of that changes the length by an amount which matters next to a
    /// conversation, and the number is reported as an estimate anyway.
    /// </remarks>
    /// <param name="definition">The tool as it was declared.</param>
    /// <returns>The text to count for it.</returns>
    private static string Describe(ToolDefinition definition)
    {
        var parameters = definition.Function.Parameters.ValueKind is JsonValueKind.Undefined
            ? string.Empty
            : definition.Function.Parameters.GetRawText();

        return $"{definition.Function.Name}{definition.Function.DescriptionForLLM}{parameters}";
    }

    /// <summary>
    /// Puts the attachments of one message into the groups they are counted in.
    /// </summary>
    /// <remarks>
    /// An attachment whose file is gone is left out of all of them. It is not sent either: the message
    /// builder drops it and tells the person about it, so counting it would promise a request which
    /// is never made. An attachment which was sent before stays: its stored text goes out whether its
    /// file is still there or not, see FileAttachment.ProvenanceId, and the count reads that text.
    /// </remarks>
    /// <param name="attachments">The attachments.</param>
    /// <param name="prepared">What the last request did with the images of the message.</param>
    /// <param name="imageCheck">What the next request does with images, or null while a request is running.</param>
    /// <param name="texts">Takes the texts about images which are at hand.</param>
    /// <param name="documents">Takes the attachments whose text the count has to read.</param>
    /// <returns>How many images nobody can count.</returns>
    private static int Sort(IEnumerable<FileAttachment> attachments, PreparedImages prepared, AttachedImageCheck? imageCheck, List<string> texts, List<FileAttachment> documents)
    {
        var delivery = imageCheck?.Delivery ?? prepared.Delivery;
        var textsReachTheAI = imageCheck?.KeptTextsReachTheAI ?? prepared.Delivery is ImageDelivery.DESCRIBED;
        var images = 0;
        foreach (var attachment in attachments)
        {
            switch (attachment.Type)
            {
                case FileAttachmentType.DOCUMENT when attachment.Exists || attachment.ProvenanceId is not null:
                    documents.Add(attachment);
                    break;

                case FileAttachmentType.IMAGE when textsReachTheAI && prepared.Texts.TryGetValue(attachment.FilePath, out var imageText):
                    texts.Add(imageText.Description);
                    if (imageText.Answer.Length > 0)
                        texts.Add(imageText.Answer);
                    break;

                case FileAttachmentType.IMAGE when textsReachTheAI && attachment.ProvenanceId is not null:
                    documents.Add(attachment);
                    break;

                // In a running request, an image without a text about it stays out for good:
                case FileAttachmentType.IMAGE when attachment.Exists && (delivery is ImageDelivery.NATIVE || imageCheck is not null && delivery is ImageDelivery.DESCRIBED):
                    images++;
                    break;
            }
        }

        return images;
    }
}