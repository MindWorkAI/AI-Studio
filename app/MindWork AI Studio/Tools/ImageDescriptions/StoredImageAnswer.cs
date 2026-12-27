namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// The answer to one question about an image, as AI Studio keeps it in the data folder.
/// </summary>
/// <remarks>
/// The name of the file decides whether an answer fits a request, see ImageDescriptionKey. The model and the question
/// stand in the file only for people who look into the data folder.
/// </remarks>
public sealed record StoredImageAnswer
{
    /// <summary>
    /// The model which answered the question.
    /// </summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>
    /// The question about the image.
    /// </summary>
    public string Question { get; set; } = string.Empty;

    /// <summary>
    /// The answer, as the model wrote it, without the filter against prompt injections. Filter it with every use.
    /// </summary>
    public string Answer { get; set; } = string.Empty;
}