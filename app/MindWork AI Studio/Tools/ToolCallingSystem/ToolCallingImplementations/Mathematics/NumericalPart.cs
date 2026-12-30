using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.NumericalMatrices;
using AIStudio.Tools.Rust;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// A vector or a matrix which was computed numerically, such as the eigenvalues or the eigenvectors of a matrix.
/// </summary>
/// <remarks>
/// It may have millions of entries, so each of them becomes a text only when it is written.
/// </remarks>
internal sealed class NumericalPart
{
    private readonly NumericalMatrix values;

    /// <summary>
    /// How far the entries may be off at most: one error for each entry of a vector, and one for each column of a matrix. Null when nobody can tell.
    /// </summary>
    private readonly IReadOnlyList<double?> errors;

    private NumericalPart(string name, CalculationResultKind kind, NumericalMatrix values, IReadOnlyList<double?> errors)
    {
        this.Name = name;
        this.Kind = kind;
        this.values = values;
        this.errors = errors;
        this.Error = this.FindError();
    }

    /// <summary>
    /// What it is to the call, also as the model reads it, e.g., eigenvalues.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Whether it is a vector or a matrix.
    /// </summary>
    public CalculationResultKind Kind { get; }

    /// <summary>
    /// By how much each written decimal may be off at most, as far as anybody knows; null when nobody knows it for any entry.
    /// </summary>
    public double? Error { get; }

    /// <summary>
    /// The positions of the entries of a vector which stand as 0, since not even their first digit is certain.
    /// </summary>
    public IEnumerable<int> ZeroPositions => Enumerable.Range(0, this.values.Rows).Where(row => this.errors[row] is > 0 && this.Format(row, 0, 1) is "0");

    /// <summary>
    /// Whether it is too long to be copied into the next call, so that it belongs into a file.
    /// </summary>
    public bool IsLong => this.values.Real.Count > MathLimits.MAX_ENTRIES_SHOWN_IN_FULL;

    /// <summary>
    /// Creates a vector.
    /// </summary>
    /// <param name="name">What it is to the call.</param>
    /// <param name="real">The real parts of its entries.</param>
    /// <param name="imaginary">Their imaginary parts, or null when all entries are real.</param>
    /// <param name="errors">How far each entry may be off at most, or null for one of which nothing is certain. The vector then has no value there.</param>
    public static NumericalPart OfVector(string name, IReadOnlyList<double> real, IReadOnlyList<double>? imaginary, IReadOnlyList<double?> errors) => new(name, CalculationResultKind.VECTOR, new(real.Count, 1, real, imaginary), errors);

    /// <summary>
    /// Creates a matrix whose columns are vectors of the length 1.
    /// </summary>
    /// <param name="name">What it is to the call.</param>
    /// <param name="values">Its entries.</param>
    /// <param name="errors">How far each column may be off at most, or null when nobody can tell. Its entries then have all digits which were computed, and the answer has to say what they mean.</param>
    public static NumericalPart OfColumns(string name, NumericalMatrix values, IReadOnlyList<double?> errors) => new(name, CalculationResultKind.MATRIX, values, errors);

    /// <summary>
    /// The part for the store.
    /// </summary>
    /// <param name="toolCallId">The ID of the call.</param>
    /// <param name="operationName">The operation, as the model names it.</param>
    /// <param name="condition">Where the result holds; null when it holds everywhere, or when nothing is known about it.</param>
    /// <param name="verification">How far it was checked.</param>
    public NewCalculationResult ToNewResult(string toolCallId, string operationName, string? condition, SymbolicVerification verification)
    {
        // The answer tells the model which columns are uncertain, but the file would promise the error for all of them:
        var isErrorKnown = this.Kind is CalculationResultKind.VECTOR || this.errors.All(error => error is not null);
        return new(toolCallId, ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, operationName, this.Name, this.Kind, this.values.Rows, this.values.Columns, isErrorKnown ? NumericalDecimals.DIGITS : null, condition, verification, this.Rows(NumericalDecimals.DIGITS).Select(row => new CalculationResultRow { Decimals = [..row] }))
        {
            Error = isErrorKnown ? this.Error : null,
        };
    }

    /// <summary>
    /// What the model reads about the part.
    /// </summary>
    /// <param name="stored">The reference of the stored part, or null when it was not stored.</param>
    /// <param name="issues">What the model has to know, to add to.</param>
    public JsonObject ToJson(StoredCalculationResult? stored, List<string> issues)
    {
        var json = new JsonObject();
        if (stored is not null)
            json["stored_result"] = stored.Id;

        if (this.Kind is CalculationResultKind.MATRIX)
        {
            json["row_count"] = this.values.Rows;
            json["column_count"] = this.values.Columns;
        }

        var digits = stored is null ? NumericalDecimals.DIGITS : MathLimits.ROUNDED_DIGITS;
        if (stored is null && this.IsTooLongToShow())
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"'{this.Name}' has no decimals, since they have more than {MathLimits.MAX_RESULT_LENGTH:N0} characters together. The tool returns such a result only as a stored one."));
        else if (stored is null || this.values.Real.Count <= MathLimits.MAX_ENTRIES_SHOWN_ROUNDED)
        {
            json["decimals"] = this.Kind is CalculationResultKind.VECTOR
                ? ArrayOf(this.Rows(digits).Select(row => row.First()))
                : new([..this.Rows(digits).Select(ArrayOf)]);

            json["digits"] = digits;
        }

        if (this.Error is { } error)
            json["error"] = NumericalDecimals.FormatError(error);

        return json;
    }

    private static JsonArray ArrayOf(IEnumerable<string?> texts) => new([..texts.Select(text => JsonValue.Create(text))]);

    private bool IsTooLongToShow()
    {
        // Counted until the limit only, since a matrix may have millions of entries:
        var length = 0L;
        return this.Rows(NumericalDecimals.DIGITS).SelectMany(row => row).Any(text => (length += text?.Length ?? 0) > MathLimits.MAX_RESULT_LENGTH);
    }

    private IEnumerable<IEnumerable<string?>> Rows(int maxDigits) => Enumerable.Range(0, this.values.Rows).Select(row => Enumerable.Range(0, this.values.Columns).Select(column => this.Format(row, column, maxDigits)));

    private double? ErrorAt(int row, int column) => this.errors[this.Kind is CalculationResultKind.VECTOR ? row : column];

    private string? Format(int row, int column, int maxDigits)
    {
        var error = this.ErrorAt(row, column);
        if (error is null && this.Kind is CalculationResultKind.VECTOR)
            return null;

        var position = row * this.values.Columns + column;
        return NumericalDecimals.Format(this.values.Real[position], this.values.Imaginary?[position] ?? 0, error ?? 0, maxDigits);
    }

    private double? FindError()
    {
        double? largest = null;
        for (var position = 0; position < this.values.Real.Count; position++)
        {
            if (this.ErrorAt(position / this.values.Columns, position % this.values.Columns) is not { } error)
                continue;

            var imaginary = this.values.Imaginary?[position] ?? 0;
            var ofDecimal = NumericalDecimals.ErrorOfDecimal(this.values.Real[position], error) + (imaginary is 0 ? 0 : NumericalDecimals.ErrorOfDecimal(imaginary, error));
            largest = Math.Max(largest ?? 0, ofDecimal);
        }

        return largest;
    }
}