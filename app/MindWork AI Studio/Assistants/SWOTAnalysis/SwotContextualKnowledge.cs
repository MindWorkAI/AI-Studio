using AIStudio.Chat;

namespace AIStudio.Assistants.SWOTAnalysis;

/// <summary>
/// The contextual knowledge of an analysis, prepared once for all of its requests.
/// </summary>
/// <remarks>
/// The research and the four categories all need the same material. Read once, each document passes
/// the prompt injection filter once, and a missing file or a broken image is reported once instead of
/// five times. The same holds for the images, which a model describes once. The text of the documents goes
/// into the requests; the images stay attachments, so that a web address in an answer about them never
/// counts as given to the model, see AttachedImageText.
/// </remarks>
/// <param name="Documents">The text of the documents, as the AI gets it; empty without documents.</param>
/// <param name="Images">The images about which the model learns something.</param>
/// <param name="PreparedImages">What the model gets of these images.</param>
internal sealed record SwotContextualKnowledge(string Documents, IReadOnlyList<FileAttachment> Images, PreparedImages PreparedImages)
{
    public static readonly SwotContextualKnowledge NONE = OfDocuments(string.Empty);

    /// <summary>
    /// Contextual knowledge without any images.
    /// </summary>
    /// <param name="documents">The text of the documents, as the AI gets it; empty without documents.</param>
    public static SwotContextualKnowledge OfDocuments(string documents) => new(documents, [], PreparedImages.NOT_PREPARED);

    /// <summary>
    /// What the contextual-knowledge section of a request holds.
    /// </summary>
    public string Describe()
    {
        var images = this.Images.Count switch
        {
            0 => string.Empty,
            1 => "The image attached to this message belongs to the contextual knowledge.",

            _ => $"The {this.Images.Count} images attached to this message belong to the contextual knowledge.",
        };

        if (this.Documents.Length == 0)
            return images.Length == 0 ? "No additional contextual knowledge was provided." : images;

        return images.Length == 0 ? this.Documents : $"{this.Documents}\n\n{images}";
    }
}