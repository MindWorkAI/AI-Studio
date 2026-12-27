using AIStudio.Tools.Mathematics;

using AngouriMath;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks the exact proof of identities between fractions of polynomials.
/// </summary>
[TestFixture]
public sealed class RationalIdentityTests
{
    private static Entity Parse(string text) => MathExpressionReader.Read(text, "expression");

    private static IdentityProof Decide(string left, string right) => RationalIdentity.Decide(Parse(left), Parse(right));

    [TestCase("(x+1)^2", "x^2 + 2*x + 1")]
    [TestCase("x/x", "1")]
    [TestCase("(x^2-1)/(x-1)", "x + 1")]
    [TestCase("1/x + 1/y", "(x+y)/(x*y)")]
    [TestCase("x^(-2)", "1/x^2")]
    [TestCase("(x/y)^(-3)", "y^3/x^3")]
    [TestCase("(a+b)*(c+d)", "a*c + a*d + b*c + b*d")]
    [TestCase("(a+b)^2 - (a-b)^2", "4*a*b")]
    [TestCase("0.1 + 0.2", "3/10")]
    [TestCase("x^2/6 + x^3/9", "x^2*(3 + 2*x)/18")]
    [TestCase("1/(1 + 1/(1 + 1/x))", "(x+1)/(2*x+1)")]
    public void FractionsOfPolynomialsAreProvedExactly(string left, string right)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Decide(left, right), Is.EqualTo(IdentityProof.PROVED));
            Assert.That(Decide(right, left), Is.EqualTo(IdentityProof.PROVED), "The sides may be swapped.");
        }
    }

    [TestCase("(sin(x)+1)^2", "sin(x)^2 + 2*sin(x) + 1")]
    [TestCase("(sqrt(x)+pi)*(sqrt(x)-pi)", "sqrt(x)^2 - pi^2")]
    [TestCase("x*e^x - e^x + e^x", "x*e^x")]
    [TestCase("(i*x+1)^2", "i^2*x^2 + 2*i*x + 1")]
    public void AnotherFunctionCountsAsAnUnknown(string left, string right) => Assert.That(Decide(left, right), Is.EqualTo(IdentityProof.PROVED));

    [TestCase("sin(x)^2 + cos(x)^2", "1")]
    [TestCase("sqrt(x)^2", "x")]
    [TestCase("i^2", "-1")]
    [TestCase("e^x", "e^x + 1")]
    [TestCase("x^y", "x")]
    public void WhatAnUnknownIsStaysOpen(string left, string right)
    {
        // Some of these are true and some are not, which the unknowns alone cannot tell apart:
        Assert.That(Decide(left, right), Is.EqualTo(IdentityProof.UNDECIDED));
    }

    [Test]
    public void ARefutationNamesAPointWithBothValues()
    {
        var proof = Decide("(x+y)^2", "x^2 + y^2");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(proof.Verdict, Is.EqualTo(IdentityVerdict.REFUTED));
            Assert.That(proof.Counterexample!.Point[MathS.Var("x")].ToString(), Is.EqualTo("2"));
            Assert.That(proof.Counterexample.Point[MathS.Var("y")].ToString(), Is.EqualTo("2"));
            Assert.That(proof.Counterexample.Left.ToString(), Is.EqualTo("16"));
            Assert.That(proof.Counterexample.Right.ToString(), Is.EqualTo("8"));
        }
    }

    [Test]
    public void ARefutationAvoidsThePointsWithoutAValue()
    {
        // x = 2, the first value, is a pole of the left side:
        var proof = Decide("1/(x-2)", "x");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(proof.Verdict, Is.EqualTo(IdentityVerdict.REFUTED));
            Assert.That(proof.Counterexample!.Point[MathS.Var("x")].ToString(), Is.EqualTo("-1"));
            Assert.That(proof.Counterexample.Left.ToString(), Is.EqualTo("-1/3"));
        }
    }

    [Test]
    public void ADifferenceWhichVanishesAtManyPointsIsStillFound()
    {
        // The product is zero at 2, -1, 3, and -2, the first four values, but its degree asks for a fifth:
        Assert.That(Decide("(x-2)*(x+1)*(x-3)*(x+2)", "0").Counterexample!.Point[MathS.Var("x")].ToString(), Is.EqualTo("4"));
    }

    [Test]
    public void WithoutVariablesTheValuesDecide()
    {
        var proof = Decide("1/3 + 1/6", "1/3");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Decide("1/3 + 1/6", "1/2"), Is.EqualTo(IdentityProof.PROVED));
            Assert.That(proof.Verdict, Is.EqualTo(IdentityVerdict.REFUTED));
            Assert.That(proof.Counterexample!.Point, Is.Empty);
            Assert.That(proof.Counterexample.Left.ToString(), Is.EqualTo("1/2"));
        }
    }

    [TestCase("1/(x-x)", "1/(x-x)")]
    [TestCase("1/0", "x")]
    [TestCase("0/0", "0")]
    public void AnExpressionWithoutAnyValueEqualsNothing(string left, string right) => Assert.That(Decide(left, right), Is.EqualTo(IdentityProof.UNDECIDED));

    [Test]
    public void AConditionIsLeftAside() => Assert.That(RationalIdentity.Decide(Parse("(x^2-1)/(x-1)"), Parse("(x^2-1)/(x-1)").Simplify()), Is.EqualTo(IdentityProof.PROVED));

    [TestCase("[[1, 2], [3, 4]] * [[0, 1], [1, 0]]", "[[0, 1], [1, 0]] * [[1, 2], [3, 4]]")]
    [TestCase("lambda(x, x^2)", "lambda(x, x^2)")]
    [TestCase("apply(f, x) + 1", "1 + apply(f, x)")]
    [TestCase("{ 1, 2 }", "{ 1, 2 }")]
    [TestCase("x > 0", "x > 0")]
    public void WhatIsNoNumberStaysOpen(string left, string right) => Assert.That(Decide(left, right), Is.EqualTo(IdentityProof.UNDECIDED));

    [TestCase("(x+1)^1000", "(1+x)^1000")]
    [TestCase("(a+1)*(b+1)*(c+1)*(d+1)*(f+1)*(g+1)*(h+1)*(k+1)*(m+1)*(n+1)", "(n+1)*(m+1)*(k+1)*(h+1)*(g+1)*(f+1)*(d+1)*(c+1)*(b+1)*(a+1)")]
    public void WithinTheLimitsAnyDegreeIsProved(string left, string right) => Assert.That(Decide(left, right), Is.EqualTo(IdentityProof.PROVED));

    [TestCase("x^2000 + 1", "1 + x^2000", TestName = "ATooHighDegreeStaysOpen")]
    [TestCase("(x+y+z)^20", "(z+y+x)^20", TestName = "ATooLargeGridStaysOpen")]
    [TestCase("((2^2000)^2000)^2000 * x", "x * ((2^2000)^2000)^2000", TestName = "TooManyDigitsStayOpen")]
    [TestCase("2^5000 * x", "x * 2^5001", TestName = "ATooLargeExponentStaysOpen")]
    public void BeyondTheLimitsNothingIsComputed(string left, string right) => Assert.That(Decide(left, right), Is.EqualTo(IdentityProof.UNDECIDED));
}