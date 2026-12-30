using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks that a product of polynomials is taken apart into factors without a common root, each counted as often as it occurs.
/// </summary>
[TestFixture]
public sealed class PolynomialFactorsTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static async Task<string> Factors(params string[] product) => await SERVICE.ComputeAsync(token =>
    {
        var workspace = new MatrixWorkspace(Domain.Complex, new(), [], NullLogger.Instance, token);
        var unknown = workspace.Arithmetic.Ring.UnknownFor(MathS.Var("x")).Unknowns.Single();
        var polynomials = product.Select(text => workspace.Arithmetic.Reader.Read(EntryReader.Read(text, "polynomial")).Numerator);
        var factors = new PolynomialFactors(workspace, unknown, token).Of(polynomials);
        return string.Join(" | ", factors.Select(factor => $"{workspace.Writer.WritePolynomial(ExactFraction.Of(factor.Polynomial), unknown)} : {factor.Multiplicity}").Order(StringComparer.Ordinal));
    });

    [TestCase("x^2 - 1", "x + 1 : 1 | x - 1 : 1")]
    [TestCase("(x - 1)^2*(x + 2)", "x + 2 : 1 | x - 1 : 2")]
    [TestCase("x^5", "x : 5")]
    [TestCase("(2*x - 1)*(4*x - 2)", "2 * x - 1 : 2")]
    [TestCase("(x^2 + x + 1)^3", "x ^ 2 + x + 1 : 3")]
    [TestCase("x^2 - 2*a*x + a^2", "x - a : 2")]
    [TestCase("x^2 - (a + b)*x + a*b", "x - a : 1 | x - b : 1")]
    [TestCase("x^5 - x - 1", "x ^ 5 - x - 1 : 1")]
    public async Task CountsHowOftenAFactorOccurs(string product, string expected) => Assert.That(await Factors(product), Is.EqualTo(expected));

    /// <summary>
    /// Nobody takes a polynomial with roots or formulas apart, but a repeated factor shows in the derivative.
    /// </summary>
    [TestCase("x^2 - 2*sqrt(2)*x + 2", "x - sqrt(2) : 2")]
    [TestCase("(x - sqrt(2))^3*(x + sqrt(3))", "x + sqrt(3) : 1 | x - sqrt(2) : 3")]
    [TestCase("(x - cos(t))^2", "x - cos(t) : 2")]
    [TestCase("x^2 - 2*cos(t)*x + 1 - sin(t)^2", "x - cos(t) : 2")]
    [TestCase("(x - i)^2*(x + i)", "x + i : 1 | x - i : 2")]
    [TestCase("(x^3 - sqrt(2))^2", "x ^ 3 - sqrt(2) : 2")]
    [TestCase("(x^5 + pi*x + e)^2", "x ^ 5 + pi * x + e : 2")]
    public async Task FindsRepeatedFactorsWithRootsAndFormulas(string product, string expected) => Assert.That(await Factors(product), Is.EqualTo(expected));

    /// <summary>
    /// A determinant with that many rows would take minutes, and the digits of the roots tell as well that they are different.
    /// </summary>
    [TestCase("x^80 + sin(1)*x + 1", "x ^ 80 + sin(1) * x + 1 : 1")]
    [TestCase("x^50 + pi*x^20 + e*x + 1", "x ^ 50 + pi * x ^ 20 + e * x + 1 : 1")]
    public async Task TellsRootsOfALargeDegreeApart(string product, string expected) => Assert.That(await Factors(product), Is.EqualTo(expected));

    [TestCase("x^300 + sin(1)*x + 1")]
    [TestCase("x^60 + cos(t)*x + 1")]
    public void RefusesALargeDegreeWhichNothingTellsAnythingAbout(string product) => Assert.That(() => Factors(product), Throws.TypeOf<MathComputationException>().With.Message.Contains("occurs several times"));

    [Test]
    public async Task BlocksWithTheSameEigenvalueAddUp()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Factors("x - 1", "x - 2", "x - 1"), Is.EqualTo("x - 1 : 2 | x - 2 : 1"));
            Assert.That(await Factors("x - sqrt(2)", "x^2 - 2", "x^2 - 3"), Is.EqualTo("x + sqrt(2) : 1 | x - sqrt(2) : 2 | x ^ 2 - 3 : 1"));
            Assert.That(await Factors("x^2 - 2*cos(t)*x + 1", "x - cos(t)", "x^2 - 2*cos(t)*x + 1"), Is.EqualTo("x - cos(t) : 1 | x ^ 2 - 2 * cos(t) * x + 1 : 2"));
        }
    }

    /// <summary>
    /// A product with more digits than MathLimits.MAX_FACTORED_DIGITS stays whole, except for a factor which occurs several times.
    /// </summary>
    [Test]
    public async Task LongProductsStayWhole()
    {
        var random = new Random(3);
        var first = $"x^3 + {Digits(1_200)}*x^2 + {Digits(1_200)}*x + {Digits(1_200)}";
        var second = $"x^3 + {Digits(1_200)}*x^2 + {Digits(1_200)}*x + {Digits(1_200)}";
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Count($"({first})*({second})"), Is.EqualTo("6:1"));
            Assert.That(await Count($"({first})^2"), Is.EqualTo("3:2"));
        }

        string Digits(int count) => string.Concat(Enumerable.Range(0, count).Select(_ => random.Next(1, 10)));

        async Task<string> Count(string product) => await SERVICE.ComputeAsync(token =>
        {
            var workspace = new MatrixWorkspace(Domain.Real, new(), [], NullLogger.Instance, token);
            var unknown = workspace.Arithmetic.Ring.UnknownFor(MathS.Var("x")).Unknowns.Single();
            var factors = new PolynomialFactors(workspace, unknown, token).Of([workspace.Arithmetic.Reader.Read(MathS.FromString(product)).Numerator]);
            return string.Join(",", factors.Select(factor => $"{new UnivariatePolynomials(workspace.Arithmetic, unknown).DegreeOf(factor.Polynomial)}:{factor.Multiplicity}"));
        });
    }
}