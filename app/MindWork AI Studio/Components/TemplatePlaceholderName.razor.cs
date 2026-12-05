using AIStudio.Tools.PluginSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows a placeholder of AI Studio as {{name}}, next to a button which copies it, so that authors of a document
/// template take it over without a typing error.
/// </summary>
public partial class TemplatePlaceholderName : ComponentBase
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(TemplatePlaceholderName).Namespace, nameof(TemplatePlaceholderName));

    /// <summary>
    /// The name of the placeholder, without its braces.
    /// </summary>
    [Parameter]
    public string Name { get; set; } = string.Empty;
}