using AIStudio.Components;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.Security;
using AIStudio.Tools.Word;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Dialogs;

/// <summary>
/// Shows the progress while the AI works out how an export fills a document template, and lets the user cancel it.
/// </summary>
/// <remarks>
/// The dialog starts right away and closes by itself with what it learned, see
/// DocumentTemplateFillingPreparation, also when the export cannot fill the template; the export then writes the
/// document and tells the user why it did not fill the template. Canceling stops the request, and the export
/// writes nothing.
/// </remarks>
public partial class DocumentTemplateFillingDialog : MSGComponentBase
{
    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = null!;

    [Inject]
    private DocumentTemplateFillingService FillingService { get; init; } = null!;

    [Inject]
    private PromptInjectionGuardService GuardService { get; init; } = null!;

    [Inject]
    private ILogger<DocumentTemplateFillingDialog> Logger { get; init; } = null!;

    /// <summary>
    /// The path of the Word template to fill.
    /// </summary>
    [Parameter]
    public string TemplatePath { get; set; } = string.Empty;

    /// <summary>
    /// The content to export.
    /// </summary>
    [Parameter]
    public WordContent Content { get; set; } = null!;

    /// <summary>
    /// Where the content comes from.
    /// </summary>
    [Parameter]
    public DocumentExportSource Source { get; set; } = null!;

    private readonly CancellationTokenSource cancellationTokenSource = new();

    private DocumentTemplateFillingStep step;

    #region Overrides of ComponentBase

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);
        if (firstRender)
            await this.PrepareAsync();
    }

    #endregion

    private string ProgressMessage => this.step switch
    {
        DocumentTemplateFillingStep.ANALYZING_TEMPLATE => T("The AI is analyzing the document template. This happens once per template..."),
        DocumentTemplateFillingStep.FILLING_TEMPLATE => T("The AI is deciding what goes where in the document template..."),

        _ => T("AI Studio is reading the document template..."),
    };

    private async Task PrepareAsync()
    {
        // Taken before the first await, since the dialog may be gone afterward:
        var token = this.cancellationTokenSource.Token;
        var progress = new Progress<DocumentTemplateFillingStep>(reported =>
        {
            this.step = reported;
            this.InvokeAsync(this.StateHasChanged).Observe($"{nameof(DocumentTemplateFillingDialog)}: showing the progress of filling a document template");
        });

        DocumentTemplateFillingPreparation preparation;
        try
        {
            await using var promptInjectionScope = this.GuardService.BeginAction();
            preparation = await this.FillingService.PrepareAsync(this.TemplatePath, this.Content, this.Source, promptInjectionScope, progress, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The user canceled, and the dialog is gone already:
            return;
        }
        catch (Exception exception)
        {
            this.Logger.LogError(exception, "Preparing to fill the document template '{TemplatePath}' failed.", this.TemplatePath);
            preparation = DocumentTemplateFillingPreparation.Failed(DocumentTemplateFillingIssue.NO_USABLE_ANSWER);
        }

        if (token.IsCancellationRequested)
            return;

        this.MudDialog.Close(DialogResult.Ok(preparation));
    }

    private void Cancel()
    {
        this.cancellationTokenSource.Cancel();
        this.MudDialog.Cancel();
    }

    #region Overrides of MSGComponentBase

    protected override void DisposeResources()
    {
        this.cancellationTokenSource.Cancel();
        this.cancellationTokenSource.Dispose();
        base.DisposeResources();
    }

    #endregion
}