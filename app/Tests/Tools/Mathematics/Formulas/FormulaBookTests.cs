using System.Text.RegularExpressions;

using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Formulas;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using AngouriMath;

namespace AIStudio.Tests.Tools.Mathematics.Formulas;

/// <summary>
/// Checks that every formula of the book is complete and says the same everywhere.
/// </summary>
[TestFixture]
public sealed partial class FormulaBookTests
{
    /// <summary>
    /// The longest description, so that a result with several formulas stays short.
    /// </summary>
    private const int MAX_DESCRIPTION_LENGTH = 420;

    private static readonly IReadOnlyList<TestCaseData> FORMULAS = [..FormulaBook.ALL.Select(formula => new TestCaseData(formula).SetArgDisplayNames(formula.Id))];

    private static readonly IReadOnlyList<string> TOOL_IDS = [..ToolsOfTheApp.CreateCollections().SelectMany(collection => collection.GetDefinition().ToolIds)];

    private static IEnumerable<string> NamesIn(Entity expression) => MathVariables.FreeIn(expression).Select(variable => variable.Name);

    [Test]
    public void NoTwoFormulasShareAnId() => Assert.That(FormulaBook.ALL.Select(formula => formula.Id), Is.Unique);

    [Test]
    public void AFormulaIsFoundByItsId()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FormulaBook.Find("net_present_value"), Is.SameAs(InvestmentFormulas.NET_PRESENT_VALUE));
            Assert.That(FormulaBook.Find("no_such_formula"), Is.Null);
        }
    }

    [TestCaseSource(nameof(FORMULAS))]
    public void TheIdCannotBeAnOrdinaryWord(Formula formula) => Assert.That(formula.Id, Does.Match(IdFormat()));

    [TestCaseSource(nameof(FORMULAS))]
    public void TheFormulaUsesExactlyTheVariablesItExplains(Formula formula)
    {
        var expression = FormulaExpression.Read(formula);
        var used = NamesIn(expression.Left).Concat(NamesIn(expression.Right)).Distinct(StringComparer.Ordinal);
        Assert.That(used, Is.EquivalentTo(formula.AllVariables.Select(variable => variable.Symbol)));
    }

    [TestCaseSource(nameof(FORMULAS))]
    public void AnExplicitFormulaDoesNotNeedItsOwnResult(Formula formula)
    {
        var expression = FormulaExpression.Read(formula);
        if (formula.IsExplicit)
            Assert.That(NamesIn(expression.Right), Does.Not.Contain(formula.SolvesFor.Symbol));
        else
            Assert.That(NamesIn(expression.Left).Concat(NamesIn(expression.Right)), Does.Contain(formula.SolvesFor.Symbol));
    }

    [TestCaseSource(nameof(FORMULAS))]
    public void SomeMathematicsToolComputesWithIt(Formula formula)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(formula.ComputedBy, Is.Unique.And.SubsetOf(TOOL_IDS));
            Assert.That(new MathematicsToolCollection().GetDefinition().ToolIds, Does.Contain(formula.ComputedBy[^1]), "The other collections may be missing in a chat which offers the formula book.");
            if (!formula.IsExplicit)
                Assert.That(formula.ComputedBy, Does.Not.Contain(ToolSelectionRules.CALCULATE_TOOL_ID), "Calculate takes an expression, not an equation.");
        }
    }

    [TestCaseSource(nameof(FORMULAS))]
    public void AListIsNamedByTheIndexOfItsSum(Formula formula)
    {
        var expression = FormulaExpression.Read(formula);
        var indices = expression.Left.Nodes.Concat(expression.Right.Nodes).OfType<Entity.Summationf>().Select(sum => sum.Var.ToString()).ToList();
        using (Assert.EnterMultipleScope())
        {
            foreach (var variable in formula.AllVariables.Where(variable => variable.Index is not null))
            {
                Assert.That(variable.Symbol, Does.EndWith($"_{variable.Index}"));
                Assert.That(indices, Does.Contain(variable.Index), $"No sum runs over {variable.Symbol}.");
            }

            foreach (var variable in formula.AllVariables.Where(variable => variable.Index is null))
                Assert.That(indices, Does.Not.Contain(variable.Symbol), "The index of a sum is no variable of the formula.");
        }
    }

    [TestCaseSource(nameof(FORMULAS))]
    public void ItsSumsCanBeWrittenOut(Formula formula)
    {
        var writtenOut = FormulaExpression.Read(formula).WriteOut(2);
        var lists = formula.AllVariables.Where(variable => variable.Index is not null).Select(variable => variable.Symbol).ToList();
        using (Assert.EnterMultipleScope())
        {
            foreach (var symbol in lists)
                Assert.That(NamesIn(writtenOut.Left).Concat(NamesIn(writtenOut.Right)), Does.Not.Contain(symbol));

            Assert.That(writtenOut.ToLatex(), Is.Not.Empty);
        }
    }

    [TestCaseSource(nameof(FORMULAS))]
    public void ItsConditionsUseItsVariables(Formula formula)
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var condition in formula.Conditions)
            {
                Assert.That(condition.Explanation, Is.Not.Empty.And.Not.EndsWith("."));
                if (condition.Relation is { } relation)
                    Assert.That(NamesIn(MathExpressionReader.Read(relation, formula.Id)), Is.Not.Empty.And.SubsetOf(formula.AllVariables.Select(variable => variable.Symbol)));
            }
        }
    }

    [TestCaseSource(nameof(FORMULAS))]
    public void TheFormulasItNamesExist(Formula formula)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(formula.Related, Does.Not.Contain(formula.Id));
            Assert.That(formula.Related, Is.Unique);
            foreach (var id in formula.Related)
                Assert.That(FormulaBook.Find(id), Is.Not.Null, $"The book has no formula {id}.");
        }
    }

    [TestCaseSource(nameof(FORMULAS))]
    public void ItsTextsAreComplete(Formula formula)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(formula.Name, Is.Not.Empty.And.Not.EndsWith("."));
            Assert.That(formula.Description, Does.EndWith("."));
            Assert.That(formula.Description, Has.Length.LessThanOrEqualTo(MAX_DESCRIPTION_LENGTH));
            Assert.That(formula.SearchWords, Is.Not.Empty.And.Unique);
            foreach (var variable in formula.AllVariables)
                Assert.That(variable.Meaning, Is.Not.Empty.And.Not.EndsWith("."), variable.Symbol);
        }
    }

    [TestCaseSource(nameof(FORMULAS))]
    public void ItsSourcesAreOpenPages(Formula formula)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(formula.Sources, Has.Count.LessThanOrEqualTo(2));
            foreach (var source in formula.Sources)
            {
                Assert.That(source.Title, Is.Not.Empty);
                Assert.That(source.Language, Is.Not.Empty);
                Assert.That(Uri.TryCreate(source.Address, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps, Is.True, source.Address);
            }
        }
    }

    // net_present_value, but not annuity
    [GeneratedRegex("^[a-z][a-z0-9]*(_[a-z0-9]+)+$")]
    private static partial Regex IdFormat();
}