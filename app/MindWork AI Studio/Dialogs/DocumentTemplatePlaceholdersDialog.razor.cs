using AIStudio.Components;
using AIStudio.Settings;
using AIStudio.Tools.DocumentSegments;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Dialogs;

/// <summary>
/// Shows the author of a document template which placeholders of AI Studio it holds, and which of them AI Studio cannot
/// fill and why, e.g., because of a typing error in a name.
/// </summary>
public partial class DocumentTemplatePlaceholdersDialog : MSGComponentBase
{
    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = null!;

    [Inject]
    private ILogger<DocumentTemplatePlaceholdersDialog> Logger { get; init; } = null!;

    /// <summary>
    /// The document template to check.
    /// </summary>
    [Parameter]
    public DocumentTemplate DocumentTemplate { get; set; } = null!;

    /// <summary>
    /// Ends the reading of the template once the dialog closes.
    /// </summary>
    private readonly CancellationTokenSource cancellation = new();

    /// <summary>
    /// What the template holds; null while AI Studio reads it, or when it cannot.
    /// </summary>
    private DocumentTemplatePlaceholders? result;

    /// <summary>
    /// Why AI Studio cannot read the template; null while it reads it, or once it did.
    /// </summary>
    private string? failure;

    private bool IsReading => this.result is null && this.failure is null;

    #region Overrides of MSGComponentBase

    protected override async Task OnInitializedAsync()
    {
        // Taken before the first await, since closing the dialog disposes the source meanwhile:
        var token = this.cancellation.Token;
        await base.OnInitializedAsync();

        try
        {
            this.result = await DocumentTemplatePlaceholderCheck.ReadAsync(this.DocumentTemplate, this.Logger, token);
        }
        catch (OperationCanceledException)
        {
            // The dialog closed while the template was read.
        }
        catch (DocumentTooLargeException exception)
        {
            this.failure = string.Format(T("Without its pictures, this template takes {0} MB. With the memory of this computer, AI Studio can read templates of up to {1} MB."), DocumentMemoryBudget.MegabytesOf(exception.TextSize), DocumentMemoryBudget.MegabytesOf(exception.MaxTextSize));
        }
        catch (Exception exception)
        {
            this.Logger.LogWarning(exception, "The placeholders of the document template '{FilePath}' cannot be read.", this.DocumentTemplate.FilePath);
            this.failure = T("AI Studio cannot read the file of this template. It may have been moved, renamed, or deleted, or it is damaged.");
        }
    }

    protected override void DisposeResources()
    {
        this.cancellation.Cancel();
        this.cancellation.Dispose();
        base.DisposeResources();
    }

    #endregion

    private void Close() => this.MudDialog.Close();
}