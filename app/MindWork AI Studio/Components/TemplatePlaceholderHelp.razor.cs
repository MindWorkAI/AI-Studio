using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Components;

/// <summary>
/// Shows users the placeholders of AI Studio for their document templates: the rules, the kinds of values, examples,
/// and the whole catalog, which a search narrows. The texts come from PlaceholderHelp, so that tests can check them.
/// </summary>
public partial class TemplatePlaceholderHelp : MSGComponentBase
{
    private static readonly IReadOnlyList<TemplatePlaceholderKind> KINDS = Enum.GetValues<TemplatePlaceholderKind>();

    private string searchText = string.Empty;

    private IReadOnlyList<PlaceholderHelpArea> ShownAreas => PlaceholderHelp.Filter(PlaceholderHelp.Areas(), this.searchText);
}