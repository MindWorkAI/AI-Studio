using AIStudio.Tools.Security;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows which passages the prompt injection filter removed, grouped by their sources.
/// </summary>
/// <remarks>
/// Each passage appears within its sentence, so that the user can tell an attack from a false alarm. The
/// texts come from somebody else: they are shown as plain text, never as Markdown or HTML.
/// </remarks>
public partial class PromptInjectionTable : MSGComponentBase
{
    /// <summary>
    /// What was removed, with one record per source.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<PromptInjectionRecord> Records { get; set; } = [];
}