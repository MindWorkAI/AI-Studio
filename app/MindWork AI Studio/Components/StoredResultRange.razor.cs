using AIStudio.Tools.CalculationResults;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Says which rows or columns of a stored result the user sees, and leads to others.
/// </summary>
public partial class StoredResultRange : MSGComponentBase
{
    /// <summary>
    /// Whether this is about the columns rather than the rows.
    /// </summary>
    [Parameter]
    public bool ShowsColumns { get; set; }

    /// <summary>
    /// How many rows or columns there are.
    /// </summary>
    [Parameter]
    public int Count { get; set; }

    /// <summary>
    /// How many of them the user sees at once.
    /// </summary>
    [Parameter]
    public int PageSize { get; set; }

    /// <summary>
    /// The number of the first one the user sees, from 1.
    /// </summary>
    [Parameter]
    public int First { get; set; } = 1;

    /// <summary>
    /// Tells which one the user wants to see first.
    /// </summary>
    [Parameter]
    public EventCallback<int> FirstChanged { get; set; }

    /// <summary>
    /// What the user types in the field; null again once we went there.
    /// </summary>
    private int? target;

    private int Last => Math.Min(this.Count, this.First + this.PageSize - 1);

    private string RangeText => string.Format(
        this.ShowsColumns ? T("Columns {0} to {1} of {2}") : T("Rows {0} to {1} of {2}"),
        StoredResultTextsForUser.Count(this.First),
        StoredResultTextsForUser.Count(this.Last),
        StoredResultTextsForUser.Count(this.Count));

    private string PreviousText => this.ShowsColumns ? T("Show the previous columns") : T("Show the previous rows");

    private string NextText => this.ShowsColumns ? T("Show the next columns") : T("Show the next rows");

    private string GoToText => this.ShowsColumns ? T("Go to column") : T("Go to row");

    private async Task GoToTargetAsync(int? number)
    {
        this.target = number;
        if (number is null)
            return;

        await this.GoToAsync(number.Value);
        this.target = null;
    }

    private Task GoToAsync(int number) => this.FirstChanged.InvokeAsync(Math.Clamp(number, 1, this.Count));
}