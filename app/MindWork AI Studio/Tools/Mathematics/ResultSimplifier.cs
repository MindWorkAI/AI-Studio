using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Simplifies the parts of an exact result, as far as the budget of one call allows, and collects their conditions.
/// </summary>
/// <remarks>
/// The size of an expression bounds the work, never the time, see MathLimits: only so much is simplified as fits into the
/// budget. The rest is computed, but keeps its form, see LeftUnsimplified.<br/><br/>
/// Make one for each call of a tool, since the budget holds for all of its results together, and call it inside a
/// computation of MathComputationService.
/// </remarks>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class ResultSimplifier(CancellationToken token)
{
    private readonly List<Entity> conditions = [];

    private long remainingSize = MathLimits.MAX_RESULT_SIMPLIFICATION_TOTAL;

    private long remainingNumberSize = MathLimits.MAX_RESULT_NUMBER_SIMPLIFICATION_TOTAL;

    /// <summary>
    /// Whether a part was too large to be simplified.
    /// </summary>
    public bool LeftUnsimplified { get; private set; }

    /// <summary>
    /// Where the results hold, in the order in which the conditions came up. The same one may occur several times.
    /// </summary>
    public IReadOnlyList<Entity> Conditions => this.conditions;

    /// <summary>
    /// Adds a condition which simplifying does not find, such as that a divisor is not 0.
    /// </summary>
    /// <param name="condition">The condition.</param>
    public void AddCondition(Entity condition) => this.conditions.Add(condition);

    /// <summary>
    /// Simplifies an expression as far as the budget of the call allows, and keeps its condition apart.
    /// </summary>
    /// <remarks>
    /// While AngouriMath simplifies, it takes a tiny number for 0, so the quotient of two of them has no value anymore,
    /// as in 10^(-400) / sqrt(10^(-800)). Such an expression keeps its form.
    /// </remarks>
    /// <param name="expression">The expression.</param>
    /// <returns>The simplified expression, without its condition.</returns>
    public Entity Simplify(Entity expression)
    {
        token.ThrowIfCancellationRequested();
        var simplified = NumericEvaluator.IsExactArithmetic(expression) ? expression.InnerSimplified : this.SimplifiedWithinBudget(expression);
        while (simplified is Entity.Providedf provided)
        {
            this.conditions.Add(provided.Predicate);
            simplified = provided.Expression;
        }

        return simplified is Entity.Number.Complex number && !(number.RealPart.EDecimal.IsFinite && number.ImaginaryPart.EDecimal.IsFinite) ? expression : simplified;
    }

    /// <summary>
    /// Simplifies an expression when it still fits into the budget, or else its terms, one by one.
    /// </summary>
    /// <remarks>
    /// The terms of a long sum are what brings its roots together: from the squared length of a hundred roots, each term
    /// becomes a whole number.
    /// </remarks>
    private Entity SimplifiedWithinBudget(Entity expression)
    {
        if (this.IsWithinBudget(expression))
            return expression.Simplify();

        if (expression is Entity.Sumf && !MathVariables.HasAny(expression))
            return TermsOf(expression).Select(term => this.IsWithinBudget(term) ? term.Simplify() : term).Aggregate((sum, term) => sum + term).InnerSimplified;

        this.LeftUnsimplified = true;
        return expression.InnerSimplified;
    }

    /// <summary>
    /// Whether an expression still fits into the budget, which it then uses up in part. Without variables, simplifying takes far less.
    /// </summary>
    private bool IsWithinBudget(Entity expression)
    {
        var size = Math.Max(ExpressionSize.Of(expression), MathLimits.MIN_RESULT_SIMPLIFICATION_SIZE);
        if (!MathVariables.HasAny(expression))
            return TryUse(ref this.remainingNumberSize, size, MathLimits.MAX_RESULT_NUMBER_SIMPLIFICATION_SIZE);

        return TryUse(ref this.remainingSize, size, MathLimits.MAX_RESULT_SIMPLIFICATION_SIZE);
    }

    private static bool TryUse(ref long remaining, long size, int maximum)
    {
        if (size > maximum || size > remaining)
            return false;

        remaining -= size;
        return true;
    }

    /// <summary>
    /// The terms of a sum, in their order.
    /// </summary>
    private static List<Entity> TermsOf(Entity sum)
    {
        var terms = new List<Entity>();
        while (sum is Entity.Sumf(var others, var last))
        {
            terms.Add(last);
            sum = others;
        }

        terms.Add(sum);
        terms.Reverse();
        return terms;
    }
}