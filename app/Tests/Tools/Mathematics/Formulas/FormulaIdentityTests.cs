using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Formulas;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics.Formulas;

/// <summary>
/// Proves with symbols that the formulas of the book agree with each other, for all values rather than for those of an example.
/// </summary>
/// <remarks>
/// A tool which computes something period by period, such as an amortization schedule, is proved the same way: let its
/// own code run with symbols instead of numbers for a few periods, and compare the result with the formula, as
/// PayingOffALoanStepByStepLeavesTheBalanceOfTheFormula does.
/// </remarks>
[TestFixture]
public sealed class FormulaIdentityTests
{
    private const int NUMBER_OF_PERIODS = 4;

    private static readonly Entity LOAN = MathS.Var(LoanFormulas.LOAN.Symbol);

    private static readonly Entity PAYMENT = MathS.Var(FinancialVariables.PAYMENT.Symbol);

    private static readonly Entity RATE = MathS.Var(FinancialVariables.RATE.Symbol);

    private static Entity RightOf(Formula formula) => FormulaExpression.Read(formula).Right;

    private static Entity RightOf(Formula formula, FormulaValues values) => FormulaExpression.Read(formula).With(values).Right;

    private static void AssertEqual(Entity left, Entity right)
    {
        var proof = new IdentityProver(Domain.Real, true, NullLogger.Instance).Prove(left, right);
        Assert.That(proof.Verdict, Is.EqualTo(IdentityVerdict.PROVED).Or.EqualTo(IdentityVerdict.PROVED_UNDER_CONDITIONS), $"{left} = {right}");
    }

    [Test]
    public void DiscountingUndoesCompoundInterest()
    {
        var discounted = RightOf(InterestFormulas.PRESENT_VALUE, new FormulaValues().Set(FinancialVariables.FUTURE_VALUE, RightOf(InterestFormulas.COMPOUND_INTEREST)));
        AssertEqual(discounted, MathS.Var("PV"));
    }

    [Test]
    public void TheNominalRateUndoesTheEffectiveRate()
    {
        var effective = RightOf(InterestFormulas.EFFECTIVE_ANNUAL_RATE, new FormulaValues().Set(InterestFormulas.PERIODS_PER_YEAR, NUMBER_OF_PERIODS).Set(InterestFormulas.NOMINAL_RATE, RightOf(InterestFormulas.NOMINAL_ANNUAL_RATE, new FormulaValues().Set(InterestFormulas.PERIODS_PER_YEAR, NUMBER_OF_PERIODS))));
        AssertEqual(effective, MathS.Var("r_eff"));
    }

    [Test]
    public void TheGrowthRateLeadsFromTheFirstValueToTheLast()
    {
        var values = new FormulaValues()
            .Set(FinancialVariables.PRESENT_VALUE, MathS.Var("V_0"))
            .Set(FinancialVariables.PERIODS, NUMBER_OF_PERIODS)
            .Set(FinancialVariables.RATE, RightOf(InterestFormulas.COMPOUND_ANNUAL_GROWTH_RATE, new FormulaValues().Set(InterestFormulas.YEARS_OF_GROWTH, NUMBER_OF_PERIODS)));

        AssertEqual(RightOf(InterestFormulas.COMPOUND_INTEREST, values), MathS.Var("V_n"));
    }

    [Test]
    public void TheFutureValueOfAnAnnuityIsItsPresentValueWithInterest()
    {
        // With a symbol for the number of payments, the prover cannot decide the one with payments in advance:
        var number = new FormulaValues().Set(FinancialVariables.PAYMENTS, NUMBER_OF_PERIODS);
        var interest = new FormulaValues().Set(FinancialVariables.PERIODS, NUMBER_OF_PERIODS);
        using (Assert.EnterMultipleScope())
        {
            AssertEqual(RightOf(AnnuityFormulas.FUTURE_VALUE), RightOf(InterestFormulas.COMPOUND_INTEREST, new FormulaValues().Set(FinancialVariables.PRESENT_VALUE, RightOf(AnnuityFormulas.PRESENT_VALUE))));
            AssertEqual(RightOf(AnnuityFormulas.DUE_FUTURE_VALUE, number), RightOf(InterestFormulas.COMPOUND_INTEREST, interest.Set(FinancialVariables.PRESENT_VALUE, RightOf(AnnuityFormulas.DUE_PRESENT_VALUE, number))));
        }
    }

    [Test]
    public void AnAnnuityIsWorthItsDiscountedPayments()
    {
        var number = new FormulaValues().Set(FinancialVariables.PAYMENTS, NUMBER_OF_PERIODS);
        var payments = Enumerable.Repeat(PAYMENT, NUMBER_OF_PERIODS).ToList();
        using (Assert.EnterMultipleScope())
        {
            AssertEqual(RightOf(AnnuityFormulas.PRESENT_VALUE, number), RightOf(InvestmentFormulas.NET_PRESENT_VALUE, new FormulaValues().SetList(FinancialVariables.CASH_FLOW, [0, ..payments])));
            AssertEqual(RightOf(AnnuityFormulas.DUE_PRESENT_VALUE, number), RightOf(InvestmentFormulas.NET_PRESENT_VALUE, new FormulaValues().SetList(FinancialVariables.CASH_FLOW, payments)));
        }
    }

    [Test]
    public void CashFlowsOnDatesWholeYearsApartAreWorthTheSameAsPeriodicOnes()
    {
        List<Entity> amounts = [..Enumerable.Range(0, NUMBER_OF_PERIODS).Select(Entity (index) => MathS.Var($"CF_{index}"))];
        List<Entity> times = [..Enumerable.Range(0, NUMBER_OF_PERIODS).Select(Entity (index) => index)];

        AssertEqual(
            RightOf(InvestmentFormulas.NET_PRESENT_VALUE_OF_DATES, new FormulaValues().SetList(InvestmentFormulas.DATED_CASH_FLOW, amounts).SetList(InvestmentFormulas.TIME, times)),
            RightOf(InvestmentFormulas.NET_PRESENT_VALUE, new FormulaValues().SetList(FinancialVariables.CASH_FLOW, amounts)));
    }

    [Test]
    public void APerpetuityWithoutGrowthIsAPerpetuity() =>
        AssertEqual(RightOf(AnnuityFormulas.GROWING_PERPETUITY, new FormulaValues().Set(AnnuityFormulas.PAYMENT_GROWTH, 0)), RightOf(AnnuityFormulas.PERPETUITY));

    [Test]
    public void ThePaymentsOfALoanAreWorthTheLoan() =>
        AssertEqual(RightOf(AnnuityFormulas.PRESENT_VALUE, new FormulaValues().Set(FinancialVariables.PAYMENT, RightOf(LoanFormulas.PAYMENT))), LOAN);

    [Test]
    public void ThePaymentsOfALoanInAdvanceAreWorthTheLoan()
    {
        var number = new FormulaValues().Set(FinancialVariables.PAYMENTS, NUMBER_OF_PERIODS);
        var payment = new FormulaValues().Set(FinancialVariables.PAYMENTS, NUMBER_OF_PERIODS).Set(FinancialVariables.PAYMENT, RightOf(LoanFormulas.PAYMENT_DUE, number));

        AssertEqual(RightOf(AnnuityFormulas.DUE_PRESENT_VALUE, payment), LOAN);
    }

    [Test]
    public void TheFirstPaymentRepaysThePartOfTheLoanWhichWasAgreed()
    {
        var payments = MathS.Var(LoanFormulas.PAYMENTS_PER_YEAR.Symbol);
        var values = new FormulaValues()
            .Set(LoanFormulas.PAYMENTS_MADE, 1)
            .Set(FinancialVariables.RATE, MathS.Var(InterestFormulas.NOMINAL_RATE.Symbol) / payments)
            .Set(FinancialVariables.PAYMENT, RightOf(LoanFormulas.PAYMENT_FROM_INITIAL_REPAYMENT));

        AssertEqual(LOAN - RightOf(LoanFormulas.OUTSTANDING_BALANCE, values), LOAN * MathS.Var(LoanFormulas.INITIAL_REPAYMENT.Symbol) / payments);
    }

    [Test]
    public void NothingIsLeftAfterTheLastPayment()
    {
        var values = new FormulaValues()
            .Set(LoanFormulas.PAYMENTS_MADE, NUMBER_OF_PERIODS)
            .Set(FinancialVariables.PAYMENT, RightOf(LoanFormulas.PAYMENT, new FormulaValues().Set(FinancialVariables.PAYMENTS, NUMBER_OF_PERIODS)));

        AssertEqual(RightOf(LoanFormulas.OUTSTANDING_BALANCE, values), 0);
    }

    [Test]
    public void PayingOffALoanStepByStepLeavesTheBalanceOfTheFormula()
    {
        var balance = LOAN;
        for (var payment = 1; payment <= NUMBER_OF_PERIODS; payment++)
        {
            var interest = balance * RATE;
            balance -= PAYMENT - interest;
            AssertEqual(balance, RightOf(LoanFormulas.OUTSTANDING_BALANCE, new FormulaValues().Set(LoanFormulas.PAYMENTS_MADE, payment)));
        }
    }

    [Test]
    public void TheDecliningBalanceRateLeadsToTheResidualValue()
    {
        var values = new FormulaValues()
            .Set(DepreciationFormulas.YEARS, NUMBER_OF_PERIODS)
            .Set(DepreciationFormulas.DEPRECIATION_RATE, RightOf(DepreciationFormulas.DECLINING_BALANCE_RATE, new FormulaValues().Set(DepreciationFormulas.USEFUL_LIFE, NUMBER_OF_PERIODS)));

        AssertEqual(RightOf(DepreciationFormulas.DECLINING_BALANCE, values), MathS.Var("S"));
    }

    [Test]
    public void AWrongFormulaIsNotProved()
    {
        var proof = new IdentityProver(Domain.Real, true, NullLogger.Instance).Prove(RightOf(AnnuityFormulas.PRESENT_VALUE), RightOf(AnnuityFormulas.DUE_PRESENT_VALUE));
        Assert.That(proof.Verdict, Is.EqualTo(IdentityVerdict.REFUTED));
    }
}