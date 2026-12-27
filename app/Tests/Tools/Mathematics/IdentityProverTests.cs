using System.Diagnostics;

using AIStudio.Tools.Mathematics;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks the answers of IdentityProver, each way to a proof on its own, and what keeps it from a wrong one.
/// </summary>
[TestFixture]
public sealed class IdentityProverTests
{
    private static Entity Parse(string text) => MathExpressionReader.Read(text, "expression");

    private static IdentityProof Prove(string left, string right, Domain domain = Domain.Real, bool acceptsConditions = true) =>
        new IdentityProver(domain, acceptsConditions, NullLogger.Instance).Prove(Parse(left), Parse(right));

    private static string PointOf(IdentityProof proof) => string.Join(", ", proof.Counterexample!.Point.Select(pair => $"{pair.Key} = {pair.Value}"));

    [TestCase("(x+1)^2", "x^2 + 2*x + 1")]
    [TestCase("(x^2-1)/(x-1)", "x + 1")]
    [TestCase("ln(x-5) + ln(x-5)", "2*ln(x-5)")]
    [TestCase("sqrt(-x-20)*2", "sqrt(-x-20) + sqrt(-x-20)")]
    [TestCase("sqrt(-x^2) + 1", "1 + sqrt(-x^2)")]
    public void FractionsOfPolynomialsAreProved(string left, string right)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Prove(left, right), Is.EqualTo(IdentityProof.PROVED));
            Assert.That(Prove(left, right, acceptsConditions: false), Is.EqualTo(IdentityProof.PROVED));
        }
    }

    [TestCase("sin(x)^2 + cos(x)^2", "1")]
    [TestCase("abs(-x)", "abs(x)")]
    [TestCase("arcsin(x) + arccos(x)", "pi/2")]
    public void RulesWithoutConditionsProve(string left, string right)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Prove(left, right), Is.EqualTo(IdentityProof.PROVED), "A rule without conditions stays one when others are allowed.");
            Assert.That(Prove(left, right, acceptsConditions: false), Is.EqualTo(IdentityProof.PROVED));
        }
    }

    [TestCase("e^(x+y)", "e^x * e^y")]
    [TestCase("tan(x)", "sin(x)/cos(x)")]
    [TestCase("sqrt(2)*sqrt(3)", "sqrt(6)")]
    [TestCase("sin(2*x)", "2*sin(x)*cos(x)")]
    [TestCase("sin(3*x)", "3*sin(x) - 4*sin(x)^3")]
    [TestCase("1 + tan(x)^2", "1/cos(x)^2")]
    public void RulesWithConditionsAreNamedAsSuch(string left, string right)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Prove(left, right), Is.EqualTo(IdentityProof.PROVED_UNDER_CONDITIONS));
            Assert.That(Prove(left, right, acceptsConditions: false), Is.EqualTo(IdentityProof.UNDECIDED with { IsNumericallyEqual = true }));
        }
    }

    [TestCase("ln(x^2)", "2*ln(x)", Domain.Real)]
    [TestCase("e^(i*x)", "cos(x) + i*sin(x)", Domain.Real)]
    [TestCase("e^(i*x)", "cos(x) + i*sin(x)", Domain.Complex)]
    public void WhatNobodyProvesIsSupportedByItsValues(string left, string right, Domain domain) => Assert.That(Prove(left, right, domain), Is.EqualTo(IdentityProof.UNDECIDED with { IsNumericallyEqual = true }));

    [TestCase("sqrt(x^2)", "x")]
    [TestCase("abs(x + y)", "abs(x) + abs(y)")]
    [TestCase("(x+y)^2", "x^2 + y^2")]
    [TestCase("sin(x+y)", "sin(x) + sin(y)")]
    [TestCase("e^x", "x + 1")]
    [TestCase("pi^4/15", "6.4939394022668")]
    [TestCase("6.62607015e-34 * x", "0")]
    [TestCase("6.62607015e-34 * sin(x)", "0")]
    [TestCase("sin(2*x) - 2*sin(x)*cos(x)", "1")]
    [TestCase("i*x", "x")]
    public void WhatDiffersIsRefutedByAPointWithBothValues(string left, string right)
    {
        var proof = Prove(left, right);
        Assert.That(proof.Verdict, Is.EqualTo(IdentityVerdict.REFUTED));

        var (point, leftValue, rightValue) = proof.Counterexample!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(NumericCheck.AreClose(NumericCheck.ValueAt(Parse(left), point)!, leftValue), Is.True, "The value of the left side belongs to the point.");
            Assert.That(NumericCheck.AreClose(NumericCheck.ValueAt(Parse(right), point)!, rightValue), Is.True, "The value of the right side belongs to the point.");
            Assert.That(Prove(left, right, acceptsConditions: false).Verdict, Is.EqualTo(IdentityVerdict.REFUTED));
        }
    }

    [Test]
    public void NoTrueEqualityIsRefutedOverTheRealNumbers()
    {
        // Powers, roots, logarithms, and inverse functions, whose branches or missing values may pass for a difference:
        string[][] equalities =
        [
            ["sqrt(x^2)", "abs(x)"], ["ln(x^2)", "2*ln(x)"], ["ln(x^2)", "2*ln(abs(x))"], ["sqrt(x)*sqrt(y)", "sqrt(x*y)"],
            ["x^x*x^x", "x^(2*x)"], ["x^y*x^z", "x^(y+z)"], ["(x^y)^2", "x^(2*y)"], ["(x^3)^(1/3)", "x"], ["x^(1/3)*x^(1/3)", "x^(2/3)"],
            ["(x*y)^(1/3)", "x^(1/3)*y^(1/3)"], ["e^ln(x)", "x"], ["ln(x*y)", "ln(x) + ln(y)"], ["ln(x/y)", "ln(x) - ln(y)"],
            ["log(2, x)", "ln(x)/ln(2)"], ["sqrt(x)*sqrt(x)", "x"], ["tan(arctan(x))", "x"], ["sin(arcsin(x))", "x"],
            ["cos(arcsin(x))", "sqrt(1 - x^2)"], ["arctan(x) + arctan(1/x)", "pi/2*sgn(x)"], ["abs(x*y)", "abs(x)*abs(y)"],
            ["abs(x)^2", "x^2"], ["sgn(x)*abs(x)", "x"], ["sqrt(x^4)", "x^2"], ["sqrt(x^6)", "abs(x)^3"], ["x^(3/2)", "x*sqrt(x)"],
            ["(x^2)^(1/4)", "sqrt(abs(x))"], ["gamma(x+1)", "x*gamma(x)"], ["x!", "gamma(x+1)"], ["e^(x*ln(2))", "2^x"], ["2^x*3^x", "6^x"],
            ["cot(x)", "1/tan(x)"], ["sec(x)^2", "1 + tan(x)^2"], ["arccos(x)", "pi/2 - arcsin(x)"], ["ln(e^x)", "x"],
            ["sinh(x)", "(e^x - e^(-x))/2"], ["x^(2/3)", "(x^(1/3))^2"], ["x^(2/3)", "(x^2)^(1/3)"], ["(-x)^(1/3)", "-x^(1/3)"],
        ];

        using (Assert.EnterMultipleScope())
        {
            foreach (var equality in equalities)
                Assert.That(Prove(equality[0], equality[1]).Verdict, Is.Not.EqualTo(IdentityVerdict.REFUTED), $"{equality[0]} = {equality[1]}");
        }
    }

    [Test]
    public void ARoundedValueDoesNotPassForAnExactOne()
    {
        // At x = 0.61, both sides are about 1.7e+159. AngouriMath gives the right one, rounded to 100 digits, as an integer:
        var product = string.Join("*", Enumerable.Range(1, 100).Select(index => $"(x + {index})"));
        Assert.That(Prove(product, $"{product} + sin(2*x) - 2*sin(x)*cos(x)"), Is.EqualTo(IdentityProof.UNDECIDED with { IsNumericallyEqual = true }));
    }

    [Test]
    public void WhatHoldsForRealNumbersMayFailForComplexOnes()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Prove("sqrt(x^2)", "abs(x)").Verdict, Is.Not.EqualTo(IdentityVerdict.REFUTED));
            Assert.That(Prove("sqrt(x^2)", "abs(x)", Domain.Complex).Verdict, Is.EqualTo(IdentityVerdict.REFUTED));
            Assert.That(Prove("ln(x*y)", "ln(x) + ln(y)").Verdict, Is.Not.EqualTo(IdentityVerdict.REFUTED));
            Assert.That(Prove("ln(x*y)", "ln(x) + ln(y)", Domain.Complex).Verdict, Is.EqualTo(IdentityVerdict.REFUTED));
        }
    }

    [TestCase("x^x * x^x", "x^(2*x)")]
    [TestCase("(x^y)^2", "x^(2*y)")]
    [TestCase("x^y * x^z", "x^(y+z)")]
    public void ATrueEqualityIsNotRefutedOverTheComplexNumbers(string left, string right)
    {
        // AngouriMath refutes each of them at a negative number, whose real root it takes on one side only:
        Assert.That(Prove(left, right, Domain.Complex).Verdict, Is.Not.EqualTo(IdentityVerdict.REFUTED));
    }

    [Test]
    public void ARealRootSaysNothingAboutComplexNumbers()
    {
        // The principal value of (-8)^(1/3) is 1 + sqrt(3) * i, but AngouriMath evaluates it to -2:
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Prove("(-8)^(1/3)", "-2").Verdict, Is.EqualTo(IdentityVerdict.PROVED_UNDER_CONDITIONS));
            Assert.That(Prove("(-8)^(1/3)", "-2", Domain.Complex), Is.EqualTo(IdentityProof.UNDECIDED));
            Assert.That(Prove("(-8)^(1/3)", "1 + sqrt(3)*i", Domain.Complex), Is.EqualTo(IdentityProof.UNDECIDED));
            Assert.That(Prove("sqrt(-4)", "-2*i", Domain.Complex).Verdict, Is.EqualTo(IdentityVerdict.REFUTED), "A square root has one principal value on both sides.");
        }
    }

    [TestCase("1/0", "1/0")]
    [TestCase("1/(x-x)", "1/(x-x)")]
    [TestCase("ln(-abs(x)-1)", "ln(-abs(x)-1)")]
    [TestCase("1/(1/0)", "0")]
    public void NothingIsProvedWithoutAPointWithBothValues(string left, string right) => Assert.That(Prove(left, right), Is.EqualTo(IdentityProof.UNDECIDED));

    [TestCase("sqrt(x-1)*sqrt(x-2)", "sqrt((x-1)*(x-2))")]
    public void AValueOutsideTheRealNumbersRefutesNothing(string left, string right) => Assert.That(Prove(left, right).Verdict, Is.Not.EqualTo(IdentityVerdict.REFUTED), "At x = 0.61, the left side is a negative number, and the right side a positive one.");

    [Test]
    public void AConditionOfAResultHasToHoldAtACounterexample()
    {
        // The left side has no value at x = 2, where RationalIdentity looks first:
        var conditional = new Entity.Providedf(Parse("x + 1"), Parse("not x = 2"));
        var proof = new IdentityProver(Domain.Real, true, NullLogger.Instance).Prove(conditional, Parse("x + 2"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(proof.Verdict, Is.EqualTo(IdentityVerdict.REFUTED));
            Assert.That(PointOf(proof), Is.Not.EqualTo("x = 2"));
        }
    }

    [TestCase("integral(1/x^2, x, -1, 1)", "-2")]
    [TestCase("integral(2*t, t, 0, x)", "x^2")]
    [TestCase("limit(sin(t*x)/t, t, 0)", "x + 1")]
    [TestCase("sum(k, k, 1, n)", "n*(n+1)/2")]
    public void PartsWithoutAReliableValueStayOpen(string left, string right) => Assert.That(Prove(left, right).Verdict, Is.EqualTo(IdentityVerdict.UNDECIDED));

    [TestCase("[[1, 2], [3, 4]]", "[[1, 2], [3, 4]]")]
    [TestCase("{ 1, 2 }", "{ 2, 1 }")]
    [TestCase("x > 1", "1 < x")]
    public void WhatIsNoNumberStaysOpen(string left, string right) => Assert.That(Prove(left, right), Is.EqualTo(IdentityProof.UNDECIDED));

    [TestCase("(10^6*x)!", "(10^6*x)! + 1")]
    [TestCase("x^100000 + sin(x)", "sin(x) + x^100000 + 1")]
    [TestCase("gamma(1/2, 100000*x)", "gamma(1/2, 100000*x) + 1")]
    public void AValueTooLargeForThePointsIsNotComputed(string left, string right)
    {
        // At x = 7/5, AngouriMath would compute the factorial of 1,400,000 in full, without checking for cancellation:
        var watch = Stopwatch.StartNew();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Prove(left, right).Verdict, Is.EqualTo(IdentityVerdict.UNDECIDED));
            Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));
        }
    }

    [Test]
    public void TheLimitsHoldForAllProofsOfAProverTogether()
    {
        var left = Parse(string.Join(" + ", Enumerable.Range(1, 30).Select(index => $"sin({index}*x)^2 + cos({index}*x)^2")));
        var right = Parse("30");
        var prover = new IdentityProver(Domain.Real, false, NullLogger.Instance);
        var small = Parse("sin(x)^2 + cos(x)^2");
        var verdicts = new List<IdentityVerdict> { prover.Prove(small, Parse("1")).Verdict };
        while (verdicts.Count < 10)
        {
            prover.Prove(left, right);
            verdicts.Add(prover.Prove(small, Parse("1")).Verdict);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(verdicts[0], Is.EqualTo(IdentityVerdict.PROVED));
            Assert.That(verdicts[^1], Is.EqualTo(IdentityVerdict.UNDECIDED), "The nodes and steps of the call are spent.");
            Assert.That(prover.Prove(Parse("(x+1)^2"), Parse("x^2 + 2*x + 1")).Verdict, Is.EqualTo(IdentityVerdict.PROVED), "The exact proofs have a limit of their own.");
        }
    }

    [Test]
    public void TheDigitsHoldForAllExactProofsOfAProverTogether()
    {
        var left = Parse("(x+1)^1000");
        var right = Parse("(1+x)^1000");
        var prover = new IdentityProver(Domain.Real, false, NullLogger.Instance);
        var verdicts = Enumerable.Range(0, 60).Select(_ => prover.Prove(left, right).Verdict).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(verdicts[0], Is.EqualTo(IdentityVerdict.PROVED));
            Assert.That(verdicts[^1], Is.EqualTo(IdentityVerdict.UNDECIDED), "The digits of the call are spent.");
            Assert.That(prover.Prove(Parse("(x+1)^2"), Parse("x^2 + 2*x + 1")).Verdict, Is.EqualTo(IdentityVerdict.PROVED), "A small proof still fits into the rest.");
        }
    }

    [Test]
    public void ALargeDifferenceIsNotSimplified()
    {
        // Each sum of fractions has a denominator of its own, which takes AngouriMath long to bring together:
        var fractions = string.Join(" + ", Enumerable.Range(1, 9).Select(index => $"sin(2*x)/(x + {index})"));
        var equal = string.Join(" + ", Enumerable.Range(1, 9).Select(index => $"2*sin(x)*cos(x)/(x + {index})"));
        var few = string.Join(" + ", Enumerable.Range(1, 2).Select(index => $"sin(2*x)/(x + {index})"));
        var fewEqual = string.Join(" + ", Enumerable.Range(1, 2).Select(index => $"2*sin(x)*cos(x)/(x + {index})"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Prove(fractions, equal), Is.EqualTo(IdentityProof.UNDECIDED with { IsNumericallyEqual = true }));
            Assert.That(Prove(few, fewEqual).Verdict, Is.EqualTo(IdentityVerdict.PROVED_UNDER_CONDITIONS));
        }
    }

    [TestCase("sin(x)^2 + cos(x)^2", "1", Domain.Real)]
    [TestCase("sqrt(x^2)", "x", Domain.Real)]
    [TestCase("sqrt(x^2)", "abs(x)", Domain.Complex)]
    [TestCase("sin(x+y)*e^z", "sin(x)*cos(y)*e^z + cos(x)*sin(y)*e^z", Domain.Real)]
    public void TheSameQuestionGetsTheSameAnswer(string left, string right, Domain domain)
    {
        var first = Prove(left, right, domain);
        var second = Prove(left, right, domain);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.Verdict, Is.EqualTo(first.Verdict));
            Assert.That(second.IsNumericallyEqual, Is.EqualTo(first.IsNumericallyEqual));
            Assert.That(second.Counterexample?.ToString(), Is.EqualTo(first.Counterexample?.ToString()));
        }
    }

    [TestCase("x/x", "1", Domain.Real, "not x = 0")]
    [TestCase("sqrt(x)", "ln(y)", Domain.Real, "x >= 0 and y > 0")]
    [TestCase("sqrt(x)", "x^2", Domain.Complex, "True")]
    [TestCase("1/x", "1/x + 0", Domain.Real, "not x = 0")]
    [TestCase("sum(1/k, k, 1, 3)", "x", Domain.Real, null)]
    public void TheConditionSaysWhereBothSidesHaveAValue(string left, string right, Domain domain, string? condition) => Assert.That(IdentityPoints.ConditionOf(Parse(left), Parse(right), domain)?.ToString(), Is.EqualTo(condition));
}