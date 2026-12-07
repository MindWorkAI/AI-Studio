namespace AIStudio.Tools.PowerPoint;

/// <summary>
/// What became of creating a presentation file.
/// </summary>
/// <param name="IsWritten">Whether the presentation was written. It is not when the template changed since the slides were planned, and they no longer fit it, or while the presentation was written; the target stays untouched then.</param>
/// <param name="SkippedPictures">The numbers of the pictures which could not be placed: unreadable, or in a format PowerPoint does not show. Their slots stay empty.</param>
internal sealed record PresentationFileResult(bool IsWritten, IReadOnlyList<int> SkippedPictures)
{
    /// <summary>
    /// The names of the placeholders of AI Studio which the slides would show but which got no value, e.g.,
    /// "project.name". They went, so that the slide show does not show them.
    /// </summary>
    public IReadOnlyList<string> UnfilledPlaceholders { get; init; } = [];

    /// <summary>
    /// The template changed since the slides were planned, and they no longer fit it, or it changed while the presentation
    /// was written. Nothing was written.
    /// </summary>
    public static readonly PresentationFileResult TEMPLATE_CHANGED = new(false, []);
}