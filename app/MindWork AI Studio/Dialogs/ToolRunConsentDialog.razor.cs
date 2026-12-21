using AIStudio.Components;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Dialogs;

/// <summary>
/// Asks once, before an assistant works in the background, whether its tools which need confirmation may run.
/// </summary>
/// <remarks>
/// Open it through ToolRunConsentService, which decides whether to ask at all and about which tools. The dialog
/// names the tools but no single call, since the AI writes the calls only while it works.
/// </remarks>
public partial class ToolRunConsentDialog : MSGComponentBase
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ToolRunConsentDialog).Namespace, nameof(ToolRunConsentDialog));

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = null!;

    /// <summary>
    /// The tool collections the user decides about.
    /// </summary>
    [Parameter]
    public IReadOnlyList<ToolCatalogItem> Tools { get; set; } = [];

    /// <summary>
    /// What the caller adds to the explanation, see ToolRunConsentOptions.Explanation.
    /// </summary>
    [Parameter]
    public string Explanation { get; set; } = string.Empty;

    /// <summary>
    /// Whether the user may start without the tools, see ToolRunConsentOptions.MayRunWithoutTools.
    /// </summary>
    [Parameter]
    public bool MayRunWithoutTools { get; set; } = true;

    /// <summary>
    /// Whether the user may keep the work from starting, see ToolRunConsentOptions.MayCancel.
    /// </summary>
    [Parameter]
    public bool MayCancel { get; set; } = true;

    /// <summary>
    /// Asks the user whether these tools may run without asking during the work.
    /// </summary>
    /// <param name="dialogService">The dialog service of the caller.</param>
    /// <param name="tools">The tool collections to decide about.</param>
    /// <param name="options">How to ask.</param>
    /// <returns>What the user decided. Closing the dialog cancels the work, or, where it cannot be canceled, lets it run without the tools.</returns>
    public static async Task<ToolRunConsentOutcome> ShowAsync(IDialogService dialogService, IReadOnlyList<ToolCatalogItem> tools, ToolRunConsentOptions options)
    {
        // Work which can neither run without its tools nor be canceled does not exist, so such work may be canceled after all:
        var mayCancel = options.MayCancel || !options.MayRunWithoutTools;
        var dialogParameters = new DialogParameters<ToolRunConsentDialog>
        {
            { x => x.Tools, tools },
            { x => x.Explanation, options.Explanation },
            { x => x.MayRunWithoutTools, options.MayRunWithoutTools },
            { x => x.MayCancel, mayCancel },
        };

        var dialogReference = await dialogService.ShowAsync<ToolRunConsentDialog>(TB("Allow tools for work in the background"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is { Canceled: false, Data: ToolRunConsentOutcome outcome })
            return outcome;

        return mayCancel ? ToolRunConsentOutcome.CANCELED : ToolRunConsentOutcome.WITHOUT_TOOLS;
    }

    private void Cancel() => this.MudDialog.Cancel();

    private void RunWithoutTools() => this.MudDialog.Close(DialogResult.Ok(ToolRunConsentOutcome.WITHOUT_TOOLS));

    private void Allow() => this.MudDialog.Close(DialogResult.Ok(ToolRunConsentOutcome.ALLOWED));
}