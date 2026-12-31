using System.Globalization;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Formulas;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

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
        ..DepreciationExamples.ALL,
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
        // A condition may also name the variable the formula is for, such as the rate of an equation:
        var values = example.ReadValues().Set(example.Formula.SolvesFor, example.Expected);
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

    /// <summary>
    /// The formula names Compute Symbolically as the tool for it, and tells which of the solutions to take.
    /// </summary>
    /// <param name="flows">Cash flows which change their sign once, so there is one rate of return.</param>
    [TestCase("-123400", "36200", "54800", "48100")]
    [TestCase("-10000.50", "1200.25", "3400.75", "2800", "4100.1", "5000")]
    [TestCase("-100000", "10000", "10000", "10000", "10000", "10000", "10000", "10000", "10000", "10000", "10000", "10000", "10000")]
    public void ComputeSymbolicallyFindsTheInternalRateOfReturn(params string[] flows)
    {
        var cashFlows = flows.Select(flow => MathExpressionReader.Read(flow, "flow")).ToList();
        var equation = FormulaExpression.Read(InvestmentFormulas.INTERNAL_RATE_OF_RETURN).With(new FormulaValues().SetList(FinancialVariables.CASH_FLOW, cashFlows)).ToText();
        var answer = ComputeSymbolicallyTool.Compute(new SymbolicRequest(SymbolicOperation.SOLVE, equation, null, 1, null, null, null, ApproachFrom.BothSides, null), NullLogger.Instance, CancellationToken.None);

        // Solutions with a closed form have a decimal each, the others share a list of decimals:
        var decimals = answer["solutions"]!.AsArray().SelectMany(solution => solution!["decimals"]?.AsArray() ?? [solution["decimal"]!.DeepClone()]).Select(value => value!.GetValue<string>());
        var rates = decimals.Where(text => !text.Contains('i')).Select(text => double.Parse(text, CultureInfo.InvariantCulture)).Where(rate => rate > -1).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(rates, Has.Count.EqualTo(1));
            Assert.That(NetPresentValueAt(rates[0]), Is.Zero.Within(0.000001));
        }

        return;

        double NetPresentValueAt(double rate) => ValueOf(FormulaExpression.Read(InvestmentFormulas.NET_PRESENT_VALUE).With(new FormulaValues().SetList(FinancialVariables.CASH_FLOW, cashFlows).Set(InvestmentFormulas.DISCOUNT_RATE, rate)).Right);
    }

    private static double ValueOf(Entity expression) => NumericEvaluator.Evaluate(expression, 15, CancellationToken.None).Value.RealPart.EDecimal.ToDouble();
}