using System.Text.Json.Serialization;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// What the file of a calculation result says about the result before it lists the values.
/// </summary>
/// <remarks>
/// A newer version of AI Studio may add properties, which an older one skips, and kinds of results, which an older one
/// refuses. Only a change which an older version would read wrongly raises the version, see CalculationResultFile.VERSION.
/// </remarks>
public sealed record CalculationResultHeader
{
    /// <summary>
    /// The version of the file format, see CalculationResultFile.VERSION.
    /// </summary>
    public int Version { get; set; }

    /// <summary>
    /// The ID of the result within its chat, e.g., r1.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// What the result is to the call which computed it. A call with several results names each of them.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The ID of the tool which computed the result.
    /// </summary>
    public string Tool { get; set; } = string.Empty;

    /// <summary>
    /// The operation of the tool, as the model names it.
    /// </summary>
    public string Operation { get; set; } = string.Empty;

    /// <summary>
    /// When the result was computed.
    /// </summary>
    public DateTimeOffset Created { get; set; }

    /// <summary>
    /// What the result is, by the name the file keeps, e.g., vector.
    /// </summary>
    /// <remarks>
    /// Read as a text, so that a name which only a newer version of AI Studio knows can be told from a damaged file.
    /// </remarks>
    [JsonPropertyName("kind")]
    public string KindName { get; set; } = string.Empty;

    /// <summary>
    /// What the result is, as far as this version of AI Studio knows its kind.
    /// </summary>
    [JsonIgnore]
    public CalculationResultKind Kind
    {
        get => CalculationResultKind.FromName(this.KindName);
        set => this.KindName = value.ToString().ToLowerInvariant();
    }

    /// <summary>
    /// How many rows follow.
    /// </summary>
    public int RowCount { get; set; }

    /// <summary>
    /// How many values each row has.
    /// </summary>
    public int ColumnCount { get; set; }

    /// <summary>
    /// The columns of a table, as many as ColumnCount says; null for any other result.
    /// </summary>
    public List<CalculationResultColumn?>? Columns { get; set; }

    /// <summary>
    /// The columns of a table as every other table has them; none for any other result.
    /// </summary>
    internal IReadOnlyList<TableColumn> TableColumns => [..(this.Columns ?? []).Select(column => (column ?? new()).ToTableColumn())];

    /// <summary>
    /// How many rows the table had before it was stored, when only its first ones are in the file; null when all of them are.
    /// </summary>
    public int? FullRowCount { get; set; }

    /// <summary>
    /// How many significant digits every decimal has for certain; null for a result without decimals, and for one of which nobody knows it.
    /// </summary>
    /// <remarks>
    /// In a result with an Error, a decimal has fewer digits when no further ones are certain, and 0 stands for a number which has none.
    /// </remarks>
    public int? Digits { get; set; }

    /// <summary>
    /// By how much each decimal may be off at most, for a result which was only computed numerically; null for any other, or when nobody knows it for some of them.
    /// </summary>
    public double? Error { get; set; }

    /// <summary>
    /// Where the result holds, in the syntax of the Mathematics tools; null when it holds everywhere, or when nothing is known about it.
    /// </summary>
    public string? Condition { get; set; }

    /// <summary>
    /// How far the result was checked, by the name a tool gives it in its answer, e.g., proved; null in a file which does not say it.
    /// </summary>
    /// <remarks>
    /// Read as a text for the same reason as the kind. What nobody knows is no reason to refuse the file, though: the
    /// result then counts as one which could not be checked.
    /// </remarks>
    [JsonPropertyName("verification")]
    public string? VerificationName { get; set; }

    /// <summary>
    /// How far the result was checked, as far as this version of AI Studio knows it.
    /// </summary>
    [JsonIgnore]
    public SymbolicVerification Verification
    {
        get => SymbolicVerification.FromResultName(this.VerificationName);
        set => this.VerificationName = value.ResultName;
    }
}