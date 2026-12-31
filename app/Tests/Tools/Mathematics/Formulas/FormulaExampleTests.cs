using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Formulas;

using AngouriMath;

namespace AIStudio.Tests.Tools.Mathematics.Formulas;

/// <summary>
/// Computes with every formula of the book what somebody else computed with it before.
/// </summary>
[TestFixture]
public sealed class FormulaExampleTests
{
    private static readonly IReadOnlyList<FormulaExample> EXAMPLES =
    [
        ..InterestExamples.ALL,
        ..AnnuityExamples.ALL,
        ..LoanExamples.ALL,
        ..InvestmentExamples.ALL,
    ];

    [Test]
    public void EveryFormulaHasAnExample()
    {
        var withoutExample = FormulaBook.ALL.Except(EXAMPLES.Select(example => example.Formula)).Select(formula => formula.Id);
        Assert.That(withoutExample, Is.Empty, "Add a worked example from an independent source, so that a slip in the formula shows.");
    }

    [TestCaseSource(nameof(EXAMPLES))]
    public void TheFormulaGivesTheResultOfItsSource(FormulaExample example)
    {
        var expression = FormulaExpression.Read(example.Formula);
        var values = example.ReadValues();
        if (example.Formula.IsExplicit)
        {
            Assert.That(ValueOf(expression.With(values).Right), Is.EqualTo(example.Expected).Within(example.Tolerance), example.Origin);
            return;
        }

        // An equation is checked by its solution: the difference of its sides changes its sign there.
        var below = DifferenceAt(example.Expected - example.Tolerance);
        var above = DifferenceAt(example.Expected + example.Tolerance);
        Assert.That(below * above, Is.Negative, example.Origin);
        return;

        double DifferenceAt(double solution)
        {
            var solved = expression.With(values.Set(example.Formula.SolvesFor, solution));
            return ValueOf(solved.Left) - ValueOf(solved.Right);
        }
    }

    [TestCaseSource(nameof(EXAMPLES))]
    public void TheExampleMeetsTheConditions(FormulaExample example)
    {
        var values = example.ReadValues();
        using (Assert.EnterMultipleScope())
        {
            foreach (var relation in example.Formula.Conditions.Select(condition => condition.Relation).OfType<string>())
            {
                var statement = MathExpressionReader.Read(relation, example.Formula.Id).Replace(node => node is Entity.Variable variable && ValueOfVariable(variable.Name) is { } value ? value : node);
                Assert.That(statement.EvalBoolean() == true, Is.True, $"{relation} fails for {example}.");
            }
        }

        return;

        Entity? ValueOfVariable(string name) => values.SingleValues.FirstOrDefault(pair => pair.Key.Symbol == name).Value;
    }

    [Test]
    public void TheBalancesGiveThePrincipalRepaidWithinAYear()
    {
        // The documentation of Excel states it for payments 13 to 24, see LoanExamples:
        var repaid = BalanceAfter(12) - BalanceAfter(24);
        Assert.That(repaid, Is.EqualTo(934.1071234).Within(0.00000005));
        return;

        static double BalanceAfter(int payments)
        {
            var values = LoanExamples.OUTSTANDING_BALANCE.ReadValues().Set(LoanFormulas.PAYMENTS_MADE, payments);
            return ValueOf(FormulaExpression.Read(LoanFormulas.OUTSTANDING_BALANCE).With(values).Right);
        }
    }

    private static double ValueOf(Entity expression) => NumericEvaluator.Evaluate(expression, 15, CancellationToken.None).Value.RealPart.EDecimal.ToDouble();
}