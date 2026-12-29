using System.Collections.Concurrent;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// The precisions with which AngouriMath evaluates expressions, one object for each number of digits.
/// </summary>
/// <remarks>
/// AngouriMath keeps the constants its logarithms, powers, and trigonometric functions need, such as pi, per thread and object, and computes them
/// anew for every other object, even one with the same digits. On a Mac, that takes 30 to 70 milliseconds with 420 digits, whereas a logarithm
/// takes less than one. So set the precision only with an object from here.
/// </remarks>
public static class PrecisionContexts
{
    private static readonly ConcurrentDictionary<int, EContext> CONTEXTS = [];

    /// <summary>
    /// The precision with a number of digits.
    /// </summary>
    /// <param name="digits">How many significant digits to compute with.</param>
    /// <returns>The precision, the same object for the same number of digits.</returns>
    public static EContext Of(int digits) => CONTEXTS.GetOrAdd(digits, EContext.ForPrecision);
}