using System.Globalization;

using AIStudio.Chat;
using AIStudio.Tools.Rust;

namespace AIStudio.Tools.Mathematics.NumericalMatrices;

/// <summary>
/// Reads the entries of a matrix or a vector as floating-point numbers.
/// </summary>
/// <remarks>
/// A large matrix consists of decimals most of the time, so decimals and fractions of integers become numbers right away,
/// as close to what they say as a floating-point number gets. Everything else, such as sqrt(2), takes a computation of
/// MathComputationService, see ToMatrix. A stored result may have decimals only, which are off by more than their rounding,
/// see AddDecimal and AllowFor.<br/><br/>
/// Make one for each matrix, and add its entries row by row.
/// </remarks>
/// <param name="rowCount">The number of rows.</param>
/// <param name="columnCount">The number of columns.</param>
/// <param name="nameOf">Where the entry at a position stands, counted from 0 row by row, named in every message, e.g., matrix, row 1, column 2.</param>
/// <param name="realOperation">The operation, as the model names it, when it takes real numbers only and is never computed exactly; null for one which takes complex numbers as well, and variables as long as the matrix is small.</param>
public sealed class NumericalEntries(int rowCount, int columnCount, Func<int, string> nameOf, string? realOperation = null)
{
    /// <summary>
    /// How many significant digits of a formula are computed, which is as many as a floating-point number holds.
    /// </summary>
    private const int DIGITS = 17;

    /// <summary>
    /// The largest integer up to which every integer is a floating-point number, so that dividing two of them rounds only once.
    /// </summary>
    private const long MAX_EXACT_INTEGER = 1L << 53;

    private const int MAX_SHOWN_LENGTH = 120;

    private readonly double[] real = new double[rowCount * columnCount];

    /// <summary>
    /// The positions of each formula, which is computed once, however often it occurs.
    /// </summary>
    private readonly Dictionary<string, List<int>> formulas = new(StringComparer.Ordinal);

    private double[]? imaginary;

    private int count;

    /// <summary>
    /// Whether an entry is so close to 0 that a floating-point number holds only some of its digits, or none.
    /// </summary>
    private bool hasTinyEntry;

    private double relativeError;

    private double absoluteError;

    /// <summary>
    /// Whether an entry is more than a decimal or a fraction of integers, so that ToMatrix has to compute.
    /// </summary>
    public bool HasFormulas => this.formulas.Count > 0;

    /// <summary>
    /// How many characters the formulas have together, equal ones counted once.
    /// </summary>
    public int FormulaLength { get; private set; }

    /// <summary>
    /// Whether an entry is a decimal or a fraction of integers, which takes no computation to read.
    /// </summary>
    /// <param name="text">The entry.</param>
    public static bool IsPlainNumber(string text) => TryRead(text, out _);

    /// <summary>
    /// Adds the next entry.
    /// </summary>
    /// <param name="text">The entry, as the model or a file writes it.</param>
    /// <exception cref="MathComputationException">The entry is too large for a floating-point number.</exception>
    public void Add(string text)
    {
        var position = this.count++;
        if (!TryRead(text, out var value))
        {
            if (!this.formulas.TryGetValue(text, out var positions))
            {
                this.formulas.Add(text, positions = []);
                this.FormulaLength += text.Length;
            }

            positions.Add(position);
            return;
        }

        this.hasTinyEntry |= double.IsSubnormal(value) || value is 0 && !IsWrittenAsZero(text);
        this.real[position] = this.Check(value, text, position);
    }

    /// <summary>
    /// Adds the next entry, which a tool wrote as a decimal, also a complex one such as 1.50 - 2.25i.
    /// </summary>
    /// <param name="text">The decimal.</param>
    /// <returns>False when the text is no decimal. The entry is missing then.</returns>
    /// <exception cref="MathComputationException">The entry is too large for a floating-point number, or is not real although it has to be.</exception>
    public bool TryAddDecimal(string text)
    {
        if (!NumericalDecimals.TryRead(text, out var realPart, out var imaginaryPart))
            return false;

        var position = this.count++;
        this.hasTinyEntry |= double.IsSubnormal(realPart) || double.IsSubnormal(imaginaryPart) || realPart is 0 && imaginaryPart is 0 && !IsWrittenAsZero(text);
        this.real[position] = this.Check(realPart, text, position);
        if (imaginaryPart is not 0)
            this.AddImaginaryPart(this.Check(imaginaryPart, text, position), text, position);

        return true;
    }

    /// <summary>
    /// Allows for entries which are off by more than their rounding to a floating-point number. The largest errors count.
    /// </summary>
    /// <param name="relative">The share of itself by which each entry may be off.</param>
    /// <param name="absolute">By how much each entry may be off as well.</param>
    public void AllowFor(double relative, double absolute)
    {
        this.relativeError = Math.Max(this.relativeError, relative);
        this.absoluteError = Math.Max(this.absoluteError, absolute);
    }

    /// <summary>
    /// Computes the formulas among the entries, and hands over the matrix.
    /// </summary>
    /// <remarks>
    /// Call it inside a computation of MathComputationService when there are formulas.
    /// </remarks>
    /// <param name="token">The cancellation token of the computation.</param>
    /// <returns>The matrix.</returns>
    /// <exception cref="MathComputationException">An entry cannot be read, has a variable, is too large for a floating-point number, or is not real although it has to be.</exception>
    public NumericalMatrix ToMatrix(CancellationToken token)
    {
        var doubtfulValues = new DoubtfulValues();
        foreach (var (text, positions) in this.formulas)
        {
            token.ThrowIfCancellationRequested();
            var entry = EntryReader.Read(text, nameOf(positions[0]));
            if (MathVariables.HasAny(entry))
                throw this.Refuse(text, positions[0], realOperation is null
                    ? $"the tool computes numerically with this matrix, which takes numbers only. With variables, it computes exactly, with at most {MathLimits.MAX_VARIABLE_MATRIX_SIZE} rows and columns."
                    : $"the operation '{realOperation}' takes numbers only.");

            var value = NumericEvaluator.Evaluate(entry, DIGITS, doubtfulValues, token).Value;
            var realPart = this.Check(value.RealPart.EDecimal.ToDouble(), text, positions[0]);
            var imaginaryPart = this.Check(value.ImaginaryPart.EDecimal.ToDouble(), text, positions[0]);
            this.hasTinyEntry |= IsTiny(realPart, value.RealPart.EDecimal.IsZero) || IsTiny(imaginaryPart, value.ImaginaryPart.EDecimal.IsZero);
            foreach (var position in positions)
            {
                this.real[position] = realPart;
                if (imaginaryPart is not 0)
                    this.AddImaginaryPart(imaginaryPart, text, position);
            }
        }

        return new(rowCount, columnCount, this.real, this.imaginary, this.relativeError, Math.Max(this.absoluteError, this.hasTinyEntry ? double.Epsilon : 0));
    }

    private void AddImaginaryPart(double value, string text, int position)
    {
        if (realOperation is not null)
            throw this.Refuse(text, position, $"the operation '{realOperation}' takes real numbers only.");

        this.imaginary ??= new double[this.real.Length];
        this.imaginary[position] = value;
    }

    private static bool TryRead(string text, out double value)
    {
        var slash = text.IndexOf('/');
        if (slash < 0)
            return MathFormatting.TryReadDouble(text, out value);

        value = 0;
        if (!long.TryParse(text.AsSpan(0, slash).TrimEnd(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var numerator) || !long.TryParse(text.AsSpan(slash + 1).TrimStart(), NumberStyles.None, CultureInfo.InvariantCulture, out var denominator))
            return false;

        if (denominator is 0 or > MAX_EXACT_INTEGER || numerator is > MAX_EXACT_INTEGER or < -MAX_EXACT_INTEGER)
            return false;

        value = (double)numerator / denominator;
        return true;
    }

    /// <summary>
    /// Whether all digits of a decimal are 0, whatever its exponent. Of a fraction, its numerator counts.
    /// </summary>
    private static bool IsWrittenAsZero(string text) => !text.TakeWhile(character => character is not ('e' or 'E' or '/')).Any(character => character is >= '1' and <= '9');

    private static bool IsTiny(double value, bool isExactlyZero) => double.IsSubnormal(value) || value is 0 && !isExactlyZero;

    private double Check(double value, string text, int position) => double.IsFinite(value)
        ? value
        : throw this.Refuse(text, position, "the tool computes with floating-point numbers here, which go up to about 1.8e308.");

    private MathComputationException Refuse(string text, int position, string expectation) => new($"Argument '{nameOf(position)}' is '{text.Shorten(MAX_SHOWN_LENGTH)}', but {expectation}");
}