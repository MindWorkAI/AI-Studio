using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;

/// <summary>
/// What read_result finds and returns as one: a single value of a vector or a matrix, or a whole row of a table.
/// </summary>
/// <param name="position">Which one of the result it is, from 1, for a matrix row by row.</param>
/// <param name="row">The number of its row, from 1.</param>
internal abstract class ResultEntry(int position, int row)
{
    /// <summary>
    /// Which one of the result it is, from 1, for a matrix row by row.
    /// </summary>
    public int Position => position;

    /// <summary>
    /// The number of its row, from 1.
    /// </summary>
    public int Row => row;

    /// <summary>
    /// The texts from the file which the answer holds, in the order in which ToJson takes them; null for a missing value.
    /// </summary>
    public abstract IReadOnlyList<string?> Texts { get; }

    /// <summary>
    /// The texts in which a search looks.
    /// </summary>
    public virtual IReadOnlyList<string?> SearchedTexts => this.Texts;

    /// <summary>
    /// What the entry takes in the JSON of the answer besides its texts, in characters, such as the names of its properties.
    /// </summary>
    public abstract int CharactersAroundTexts { get; }

    /// <summary>
    /// The entry as a number to compare it; null when it has no real, finite decimal, such as a complex number.
    /// </summary>
    /// <remarks>
    /// Read only for a comparison: a stored matrix can have millions of entries, and most calls ask for a few of them.
    /// </remarks>
    public EDecimal? Number => field ??= MathFormatting.TryReadDecimal(this.NumberText, out var number) ? number : null;

    /// <summary>
    /// The text which holds the number of the entry; null when there is none.
    /// </summary>
    protected abstract string? NumberText { get; }

    /// <summary>
    /// Writes the entry for the model.
    /// </summary>
    /// <param name="filteredTexts">The Texts after the filter, with an empty one for a missing value.</param>
    public abstract JsonObject ToJson(IReadOnlyList<string> filteredTexts);
}