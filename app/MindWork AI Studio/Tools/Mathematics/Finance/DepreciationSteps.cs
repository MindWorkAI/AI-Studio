namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// The arithmetic of a single year of depreciation.
/// </summary>
/// <remarks>
/// It is the same for numbers and for symbols, so a test can prove that it leads to the formulas of the formula book.
/// </remarks>
/// <param name="subtract">Subtracts the second value from the first one.</param>
/// <param name="multiply">Multiplies two values.</param>
/// <param name="divide">Divides the first value by the second one, and rounds the result when amounts are rounded.</param>
/// <typeparam name="T">The kind of number.</typeparam>
internal sealed class DepreciationSteps<T>(Func<T, T, T> subtract, Func<T, T, T> multiply, Func<T, T, T> divide)
{
    /// <summary>
    /// Takes an even share of the value which is to be lost, by time for straight-line depreciation, or by use for units of production.
    /// </summary>
    /// <param name="value">The value it is spread from.</param>
    /// <param name="residualValue">What is left at the end.</param>
    /// <param name="part">The months, or the output, of the year.</param>
    /// <param name="whole">All months, or the whole output, over which the value is lost.</param>
    public T EvenShare(T value, T residualValue, T part, T whole) => divide(multiply(subtract(value, residualValue), part), whole);

    /// <summary>
    /// Takes a share of the book value.
    /// </summary>
    /// <param name="bookValue">The book value at the start of the year.</param>
    /// <param name="rate">The share which a full year takes.</param>
    /// <param name="months">The months of the year which count.</param>
    /// <param name="monthsPerYear">The months of a full year.</param>
    public T ShareOfBookValue(T bookValue, T rate, T months, T monthsPerYear) => divide(multiply(multiply(bookValue, rate), months), monthsPerYear);
}