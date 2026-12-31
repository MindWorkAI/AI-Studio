using AIStudio.Tools.CalculationResults;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The stored results of an answer in its export menu: one submenu each, which offers the formats.
/// </summary>
public partial class StoredResultExportMenus : MSGComponentBase
{
    /// <summary>
    /// How many results stand in the export menu one by one; beyond that, a submenu holds all of them.
    /// </summary>
    private const int MAX_RESULTS_WITHOUT_SUBMENU = 5;

    /// <summary>
    /// The results to export, each of them once.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<StoredCalculationResult> Results { get; set; } = [];

    /// <summary>
    /// Gives the results of the chat, or null when there is no chat anymore.
    /// </summary>
    [Parameter, EditorRequired]
    public Func<CalculationResultStore?> StoreFunc { get; set; } = static () => null;
}