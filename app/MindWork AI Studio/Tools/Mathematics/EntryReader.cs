using AIStudio.Chat;

using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Reads the entries of vectors and matrices, and refuses what is no number.
/// </summary>
/// <remarks>
/// AngouriMath takes anything for an entry of a vector, also an equation, a set, or infinity, see
/// AngouriMathVectorBehaviorTests, and computes with it until the result means nothing.<br/><br/>
/// Call it inside a computation of MathComputationService.
/// </remarks>
public static class EntryReader
{
    private const int MAX_SHOWN_LENGTH = 120;

    /// <summary>
    /// The precision at which an entry without variables is evaluated to see whether it is a number.
    /// </summary>
    private const int PRECISION = 40;

    /// <summary>
    /// Reads an entry or a coefficient, or refuses it.
    /// </summary>
    /// <param name="text">The entry as the model wrote it.</param>
    /// <param name="name">Where it stands, named in every message, e.g., vectors, entry 3 of vector 1.</param>
    /// <returns>The entry. A rational root of a negative number, such as (-8)^(1/3), is replaced by its value.</returns>
    /// <exception cref="MathComputationException">MathExpressionReader or MathGuards refuses the entry, or it is no finite number.</exception>
    public static Entity Read(string text, string name) => Check(MathExpressionReader.Read(text, name), name, "an entry and a coefficient", "no entry and no coefficient");

    /// <summary>
    /// Checks a side of an equation, which has to be a single number or a formula for one as well.
    /// </summary>
    /// <param name="side">The side, as MathExpressionReader read it.</param>
    /// <param name="name">Where the equation stands, named in every message, e.g., expression, equation 2.</param>
    /// <returns>The side. A rational root of a negative number, such as (-8)^(1/3), is replaced by its value.</returns>
    /// <exception cref="MathComputationException">MathGuards refuses the side, or it is no finite number.</exception>
    public static Entity CheckSide(Entity side, string name) => Check(side, name, "the sides of an equation", "no part of a system of equations");

    private static Entity Check(Entity entry, string name, string expected, string calculusIs)
    {
        if (entry.Nodes.FirstOrDefault(node => node is Entity.Statement or Entity.Set or Entity.Matrix or Entity.Lambda or Entity.Application or Entity.Piecewise or Entity.Providedf) is { } noNumber)
            throw new MathComputationException($"Argument '{name}' contains '{Show(noNumber)}', but {expected} are single numbers or formulas for them.");

        if (entry.Nodes.FirstOrDefault(node => node is Entity.CalculusOperator) is { } calculus)
            throw new MathComputationException($"Argument '{name}' contains '{Show(calculus)}'. An integral, a limit, a derivative, a sum, or a product over a range is {calculusIs}, only its result is.");

        MathGuards.CheckExactSize(entry);
        MathGuards.CheckExpansion(entry);
        entry = WithValuesOfRealRoots(entry);
        if (!HasFiniteValue(entry))
            throw new MathComputationException($"Argument '{name}' is '{Show(entry)}', which has no finite value the tool can compute as a single number.");

        return entry;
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