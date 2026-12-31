using AIStudio.Dialogs;
using AIStudio.Tools.CalculationResults;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows below an answer which long results its tools stored with the chat, or showed again.
/// </summary>
/// <remarks>
/// The AI receives a summary of such a result only, and so does whoever reads the answer. The list of the tool calls names
/// the results as well, but nobody looks for them there.
/// </remarks>
public partial class StoredResultsList : MSGComponentBase
{
    /// <summary>
    /// The results to show, each of them once.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<StoredCalculationResult> Results { get; set; } = [];

    /// <summary>
    /// Gives the results of the chat, or null when there is no chat anymore.
    /// </summary>
    [Parameter, EditorRequired]
    public Func<CalculationResultStore?> StoreFunc { get; set; } = static () => null;

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    private async Task ShowAsync(StoredCalculationResult result)
    {
        if (this.StoreFunc() is { } store)
            await StoredResultDialog.OpenDialogAsync(this.DialogService, result, store);
    }
}