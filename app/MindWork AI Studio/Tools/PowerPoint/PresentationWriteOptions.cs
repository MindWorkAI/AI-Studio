using System.Collections.Frozen;

namespace AIStudio.Tools.PowerPoint;

/// <summary>
/// What the user chose for the presentation as a whole, beyond the slides themselves.
/// </summary>
/// <param name="VariantLabel">The variant all slides are written in, e.g., "A"; null for the first one of the template.</param>
/// <param name="FooterText">The text of the footer on every slide whose layout has one; empty for no footer. It may hold placeholders of AI Studio, e.g., <c>{{project.name}}</c>.</param>
/// <param name="KeepEmptyPicturePlaceholders">Whether a new slide keeps the picture placeholders of its layout which no picture fills, so that the user can insert pictures of their own.</param>
internal sealed record PresentationWriteOptions(string? VariantLabel, string FooterText, bool KeepEmptyPicturePlaceholders)
{
    /// <summary>
    /// The texts of the placeholders of AI Studio which the slides show, by their names as the catalog spells them,
    /// e.g., "project.name"; a placeholder without a text goes, see PresentationPlaceholderFilling.
    /// </summary>
    public IReadOnlyDictionary<string, string> PlaceholderValues { get; init; } = FrozenDictionary<string, string>.Empty;
}