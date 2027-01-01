using System.Text;

using AIStudio.Tools.Mathematics.Formulas;

namespace AIStudio.Tests.Tools.Mathematics.Formulas;

/// <summary>
/// Checks which formulas a query finds, with the texts of the formula book.
/// </summary>
[TestFixture]
public sealed class FormulaSearchTests
{
    private static readonly IReadOnlyList<TestCaseData> FORMULAS = [..FormulaBook.ALL.Select(formula => new TestCaseData(formula).SetArgDisplayNames(formula.Id))];

    private static IReadOnlyList<string> Search(string query) => FormulaSearch.Search(query).Select(formula => formula.Id).ToList();

    [TestCase("simple interest", "simple_interest")]
    [TestCase("compound interest", "compound_interest")]
    [TestCase("effective annual rate", "effective_annual_rate")]
    [TestCase("real interest rate after inflation", "real_interest_rate")]
    [TestCase("CAGR", "compound_annual_growth_rate")]
    [TestCase("time value of money", "present_value")]
    [TestCase("NPV", "net_present_value")]
    [TestCase("net present value of an investment", "net_present_value")]
    [TestCase("IRR", "internal_rate_of_return")]
    [TestCase("XNPV", "net_present_value_of_dates")]
    [TestCase("net present value of irregular cash flows", "net_present_value_of_dates")]
    [TestCase("monthly payment of a loan", "loan_payment")]
    [TestCase("mortgage payment", "loan_payment")]
    [TestCase("lease payment in advance", "loan_payment_due")]
    [TestCase("loan payment with an initial repayment of 2%", "loan_payment_from_initial_repayment")]
    [TestCase("remaining balance of a mortgage", "outstanding_balance")]
    [TestCase("how long does it take to pay off a loan", "number_of_payments")]
    [TestCase("future value of an annuity due", "annuity_due_future_value")]
    [TestCase("Gordon growth model", "growing_perpetuity_present_value")]
    [TestCase("straight-line depreciation", "straight_line_depreciation")]
    [TestCase("depreciation by machine hours", "units_of_production_depreciation")]
    public void TheBestFormulaForAnEnglishQueryComesFirst(string query, string expectedId) => Assert.That(Search(query).FirstOrDefault(), Is.EqualTo(expectedId), string.Join(", ", Search(query)));

    [TestCase("Kapitalwert", "net_present_value")]
    [TestCase("Wie berechnet man den Kapitalwert?", "net_present_value")]
    [TestCase("interner Zinsfuß", "internal_rate_of_return")]
    [TestCase("taggenauer Kapitalwert", "net_present_value_of_dates")]
    [TestCase("Zinseszins", "compound_interest")]
    [TestCase("Barwert", "present_value")]
    [TestCase("effektiver Jahreszins", "effective_annual_rate")]
    [TestCase("Monatsrate eines Kredits", "loan_payment")]
    [TestCase("Leasingrate", "loan_payment_due")]
    [TestCase("vorschüssige Rate", "loan_payment_due")]
    [TestCase("Monatsrate bei 2 % anfänglicher Tilgung", "loan_payment_from_initial_repayment")]
    [TestCase("Anfangstilgung", "loan_payment_from_initial_repayment")]
    [TestCase("Restschuld", "outstanding_balance")]
    [TestCase("Laufzeit eines Kredits", "number_of_payments")]
    [TestCase("ewige Rente", "perpetuity_present_value")]
    [TestCase("Rentenbarwert vorschüssig", "annuity_due_present_value")]
    [TestCase("Rentenendwert nachschüssig", "annuity_future_value")]
    [TestCase("lineare Abschreibung", "straight_line_depreciation")]
    [TestCase("degressive Abschreibung", "declining_balance_book_value")]
    [TestCase("Leistungsabschreibung", "units_of_production_depreciation")]
    public void TheBestFormulaForAGermanQueryComesFirst(string query, string expectedId)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Search(query).FirstOrDefault(), Is.EqualTo(expectedId), string.Join(", ", Search(query)));
            Assert.That(Search(query.Normalize(NormalizationForm.FormD)), Is.EqualTo(Search(query)), "An umlaut may arrive as a letter and a mark.");
        }
    }

    [Test]
    public void BothVariantsOfAnAnnuityAreFound() => Assert.That(Search("Rentenbarwert"), Does.Contain("annuity_present_value").And.Contain("annuity_due_present_value"), "The model has to see both before it can choose between them.");

    [TestCaseSource(nameof(FORMULAS))]
    public void AnIdFindsExactlyItsFormula(Formula formula) => Assert.That(Search(formula.Id), Is.EqualTo(new[] { formula.Id }));

    [TestCaseSource(nameof(FORMULAS))]
    public void EveryNameFindsItsFormula(Formula formula)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Search(formula.Name).FirstOrDefault(), Is.EqualTo(formula.Id));
            foreach (var word in formula.SearchWords)
                Assert.That(Search(word), Does.Contain(formula.Id), word);
        }
    }

    [Test]
    public void SeveralIdsFindTheirFormulasInThisOrder() => Assert.That(Search("present_value, compound_interest, net_present_value"), Is.EqualTo(new[] { "present_value", "compound_interest", "net_present_value" }));

    [TestCase("mass-energy equivalence")]
    [TestCase("Ohm's law")]
    [TestCase("Ohmsches Gesetz")]
    [TestCase("kinetic energy of a moving car")]
    [TestCase("Black-Scholes option pricing")]
    [TestCase("Fläche eines Kreises")]
    [TestCase("")]
    public void AQueryOutsideTheBookFindsNothing(string query) => Assert.That(Search(query), Is.Empty, "The model would take the formula of something else for the one it looks for.");
}