using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Formulas;

using AngouriMath;

namespace AIStudio.Tests.Tools.Mathematics.Formulas;

/// <summary>
/// Checks how a formula takes its values, and how a sum over a list is written out.
/// </summary>
[TestFixture]
public sealed class FormulaExpressionTests
{
    private static readonly FormulaVariable CASH_FLOW = FinancialVariables.CASH_FLOW;

    private static Entity Parse(string text) => MathExpressionReader.Read(text, "value");

    [Test]
    public void TheLatexShowsTheFormulaAsItIsComputed()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FormulaExpression.Read(InterestFormulas.COMPOUND_INTEREST).ToLatex(), Is.EqualTo(@"\mathrm{FV} = \mathrm{PV} {\left(1+r\right)}^{n}"));
            Assert.That(FormulaExpression.Read(InterestFormulas.PRESENT_VALUE).ToLatex(), Is.EqualTo(@"\mathrm{PV} = \frac{\mathrm{FV}}{{\left(1+r\right)}^{n}}"));
            Assert.That(FormulaExpression.Read(InterestFormulas.EFFECTIVE_ANNUAL_RATE).ToLatex(), Is.EqualTo(@"r_{\mathrm{eff}} = {\left(1+\frac{r_{\mathrm{nom}}}{m}\right)}^{m}-1"));
            Assert.That(FormulaExpression.Read(InvestmentFormulas.NET_PRESENT_VALUE).ToLatex(), Is.EqualTo(@"\mathrm{NPV} = \sum_{t=0}^{n}\frac{\mathrm{CF}_{t}}{{\left(1+r\right)}^{t}}"));
        }
    }

    [Test]
    public void ASumOverAListIsWrittenOut()
    {
        var writtenOut = FormulaExpression.Read(InvestmentFormulas.NET_PRESENT_VALUE).WriteOut(2);
        Assert.That(writtenOut.RightToText(), Is.EqualTo("CF_0 / (1 + r) ^ 0 + CF_1 / (1 + r) ^ 1 + CF_2 / (1 + r) ^ 2"));
    }

    [Test]
    public void TheListDecidesHowManyTermsTheSumHas()
    {
        var values = new FormulaValues().SetList(CASH_FLOW, [-100, 60, 70]);
        var computed = FormulaExpression.Read(InvestmentFormulas.NET_PRESENT_VALUE).With(values);
        Assert.That(computed.RightToText(), Is.EqualTo("(-100) / (1 + r) ^ 0 + 60 / (1 + r) ^ 1 + 70 / (1 + r) ^ 2"));
    }

    [Test]
    public void AllVariablesAreReplacedAtOnce()
    {
        var values = new FormulaValues().Set(FinancialVariables.PRESENT_VALUE, Parse("n*r")).Set(FinancialVariables.RATE, Parse("PV"));
        var computed = FormulaExpression.Read(InterestFormulas.COMPOUND_INTEREST).With(values);
        Assert.That(computed.RightToText(), Is.EqualTo("n * r * (1 + PV) ^ n"), "Replaced one after the other, the rate within the first value would be replaced as well.");
    }

    [Test]
    public void AVariableOfAnotherFormulaIsRefused()
    {
        var values = new FormulaValues().Set(FinancialVariables.FUTURE_VALUE, 1);
        Assert.Throws<ArgumentException>(() => FormulaExpression.Read(InvestmentFormulas.NET_PRESENT_VALUE).With(values));
    }

    [Test]
    public void AListIsNoSingleValue()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.Throws<ArgumentException>(() => new FormulaValues().Set(CASH_FLOW, 1));
            Assert.Throws<ArgumentException>(() => new FormulaValues().SetList(FinancialVariables.RATE, [1]));
            Assert.Throws<ArgumentException>(() => new FormulaValues().SetList(CASH_FLOW, []));
        }
    }

    [Test]
    public void ANumberOfPeriodsWhichContradictsTheListIsRefused()
    {
        var formula = FormulaExpression.Read(InvestmentFormulas.NET_PRESENT_VALUE);
        using (Assert.EnterMultipleScope())
        {
            Assert.DoesNotThrow(() => formula.With(new FormulaValues().SetList(CASH_FLOW, [1, 2, 3]).Set(FinancialVariables.LAST_PERIOD, 2)));
            Assert.Throws<ArgumentException>(() => formula.With(new FormulaValues().SetList(CASH_FLOW, [1, 2, 3]).Set(FinancialVariables.LAST_PERIOD, 3)));
        }
    }
}