using AIStudio.Chat;

using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Reads the entries of vectors, and refuses what is no number.
/// </summary>
/// <remarks>
/// AngouriMath takes anything for an entry of a vector, also an equation, a set, or infinity, see
/// AngouriMathVectorBehaviorTests, and computes with it until the result means nothing.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
public static class VectorEntryReader
{
    private const int MAX_SHOWN_LENGTH = 120;

    /// <summary>
    /// The precision at which an entry without variables is evaluated to see whether it is a number, and a real one.
    /// </summary>
    private const int PRECISION = 40;

    /// <summary>
    /// The imaginary part, relative to the number, which is still taken for rounding, as decimal digits.
    /// </summary>
    private const int MIN_DIGITS_OF_ROUNDING = 20;

    /// <summary>
    /// Reads an entry or a coefficient, or refuses it.
    /// </summary>
    /// <param name="text">The entry as the model wrote it.</param>
    /// <param name="name">Where it stands, named in every message, e.g., vectors, entry 3 of vector 1.</param>
    /// <returns>The entry. A rational root of a negative number, such as (-8)^(1/3), is replaced by its value.</returns>
    /// <exception cref="MathComputationException">MathExpressionReader or MathGuards refuses the entry, or it is no finite number.</exception>
    public static Entity Read(string text, string name)
    {
        var entry = MathExpressionReader.Read(text, name);
        if (entry.Nodes.FirstOrDefault(node => node is Entity.Statement or Entity.Set or Entity.Matrix or Entity.Lambda or Entity.Application or Entity.Piecewise or Entity.Providedf) is { } noNumber)
            throw new MathComputationException($"Argument '{name}' contains '{Show(noNumber)}', but an entry of a vector and a coefficient are single numbers or formulas for them.");

        if (entry.Nodes.FirstOrDefault(node => node is Entity.CalculusOperator) is { } calculus)
            throw new MathComputationException($"Argument '{name}' contains '{Show(calculus)}'. An integral, a limit, a derivative, a sum, or a product over a range is no entry of a vector and no coefficient, only its result is.");

        MathGuards.CheckExactSize(entry);
        MathGuards.CheckExpansion(entry);
        entry = WithValuesOfRealRoots(entry);
        if (!HasFiniteValue(entry))
            throw new MathComputationException($"Argument '{name}' is '{Show(entry)}', which has no finite value the tool can compute as a single number.");

        return entry;
    }

    /// <summary>
    /// Whether an expression is real when its variables are, as far as its parts without variables tell.
    /// </summary>
    /// <param name="expression">The entry, as Read returned it.</param>
    /// <returns>False, when a part without variables is not real, such as i or sqrt(-2).</returns>
    public static bool IsReal(Entity expression)
    {
        if (expression is Entity.Number.Real or Entity.Variable)
            return true;

        if (MathVariables.HasAny(expression))
            return expression.DirectChildren.All(IsReal);

        return ValueOf(expression) is { } value && MathFormatting.CountMatchingDigits(value, value.RealPart, MIN_DIGITS_OF_ROUNDING) >= MIN_DIGITS_OF_ROUNDING;
    }

    /// <summary>
    /// Replaces every root of a negative number whose real value is rational by that value.
    /// </summary>
    /// <remarks>
    /// Next to a complex number, AngouriMath may take the principal value of the same root instead, so the result and its
    /// check would each compute with a root of their own, see RealRoots.
    /// </remarks>
    private static Entity WithValuesOfRealRoots(Entity entry) => entry.Replace(node =>
        node is Entity.Powf && !MathVariables.HasAny(node) && RealRoots.OccurIn(node) && RealRoots.WithPositiveBases(node).Evaled is Entity.Number.Rational value && NumericCheck.AreEqual(RealRoots.WithPositiveBases(node), value) is NumericCheckOutcome.PASSED
            ? value
            : node);

    private static bool HasFiniteValue(Entity entry)
    {
        if (MathVariables.HasAny(entry))
            return entry.InnerSimplified is not Entity.Number.Complex number || IsFinite(number);

        return ValueOf(entry) is { } value && IsFinite(value);
    }

    /// <summary>
    /// The value of an expression without variables, or null when it is no single number.
    /// </summary>
    private static Entity.Number.Complex? ValueOf(Entity expression)
    {
        try
        {
            return expression.EvaluableNumerical ? NumericEvaluator.EvaluateAt(expression, PRECISION) : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    private static bool IsFinite(Entity.Number.Complex number) => number.RealPart.EDecimal.IsFinite && number.ImaginaryPart.EDecimal.IsFinite;

    private static string Show(Entity expression) => expression.ToString().Shorten(MAX_SHOWN_LENGTH);
}