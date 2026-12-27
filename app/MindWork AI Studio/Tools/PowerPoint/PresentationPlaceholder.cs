using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tools.PowerPoint;

/// <summary>
/// A placeholder of AI Studio which a PowerPoint template shows on its slides, e.g., <c>{{project.name}}</c> in a text box
/// of its slide master.
/// </summary>
/// <param name="Placeholder">The placeholder, as the catalog knows it.</param>
/// <param name="Place">Where the template holds it: on a slide master, a slide layout, or a slide.</param>
/// <param name="PartUri">The part of the file which holds it, e.g., that of a slide layout.</param>
internal sealed record PresentationPlaceholder(TemplatePlaceholder Placeholder, PlaceholderPlace Place, Uri PartUri);