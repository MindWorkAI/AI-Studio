using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

using PeterO.Numbers;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks the roots of polynomials of x: written out up to the second degree, and as certain decimals where there is a formula.
/// </summary>
[TestFixture]
public sealed class PolynomialRootsTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static async Task<T> With<T>(string polynomial, Func<MatrixWorkspace, PolynomialRoots, ExactPolynomial, int, T> compute) => await SERVICE.ComputeAsync(token =>
    {
        var workspace = new MatrixWorkspace(Domain.Complex, new(), [], NullLogger.Instance, token);
        var unknown = workspace.Arithmetic.Ring.UnknownFor(MathS.Var("x")).Unknowns.Single();
        return compute(workspace, new(workspace.Arithmetic, unknown, NullLogger.Instance, token), workspace.Arithmetic.Reader.Read(EntryReader.Read(polynomial, "polynomial")).Numerator, unknown);
    });

    private static async Task<IReadOnlyList<Entity.Number.Complex>?> Numbers(string polynomial) => await With(polynomial, (workspace, roots, read, unknown) => roots.NumbersFor(read, workspace.Writer.WritePolynomial(ExactFraction.Of(read), unknown), MathS.Var("x")));

    [TestCase("3*x - 2", "2/3")]
    [TestCase("a*x - b", "b / a")]
    [TestCase("x^2 - 5*x - 2", "(5 - sqrt(33)) / 2 | (5 + sqrt(33)) / 2")]
    [TestCase("x^2 + x + 1", "-(1 + i * sqrt(3)) / 2 | (i * sqrt(3) - 1) / 2")]
    [TestCase("x^2 - 2*a*x + a^2 - b^2", "a - b | a + b")]
    [TestCase("x^2 - (a + b)*x + a*b", "b | a")]
    [TestCase("x^2 - a*x - 1", "(a - sqrt(a ^ 2 + 4)) / 2 | (a + sqrt(a ^ 2 + 4)) / 2")]
    [TestCase("x^2 - 2*sqrt(2)*x + 1", "sqrt(2) - 1 | 1 + sqrt(2)")]
    [TestCase("x^2 + (2 + 2*i)*x + 4*i", "-2 | -2 * i")]
    [TestCase("x^2 - i", "-(sqrt(2) + i * sqrt(2)) / 2 | (sqrt(2) + i * sqrt(2)) / 2")]
    [TestCase("x^2 + 5 - 12*i", "-(2 + 3 * i) | 2 + 3 * i")]
    [TestCase("x^2 + 5 + 12*i", "3 * i - 2 | 2 - 3 * i")]
    [TestCase("x^2 - 1 - i", "-sqrt(1 + i) | sqrt(1 + i)")]
    public async Task WritesOutRootsUpToTheSecondDegree(string polynomial, string expected)
    {
        var values = await With(polynomial, (workspace, roots, read, _) => string.Join(" | ", roots.ValuesOf(read)!.Select(value => workspace.Writer.Write(ExactMatrix.Of(1, 1, (_, _) => value)).Entries[0].ToString())));

        Assert.That(values, Is.EqualTo(expected));
    }

    [Test]
    public async Task WritesOutNoRootsBeyondTheSecondDegree() => Assert.That(await With("x^3 - 2", (_, roots, read, _) => roots.ValuesOf(read)), Is.Null);

    /// <remarks>
    /// For the last polynomial, the formula gives one conjugate or the other, depending on the digits it is computed with.
    /// </remarks>
    [TestCase("x^3 - 16*x^2 - 12*x + 3", "-0.905740179521758 | 0.19824686339701 | 16.7074933161247")]
    [TestCase("x^3 - 2", "-0.629960524947437 - 1.09112363597172i | -0.629960524947437 + 1.09112363597172i | 1.25992104989487")]
    [TestCase("x^4 + 3*x^2 + 1", "-1.61803398874989i | -0.618033988749895i | 0.618033988749895i | 1.61803398874989i")]
    [TestCase("x^6 - 3*x^3 + 1", "-0.689120386244605 - 1.19359152150714i | -0.689120386244605 + 1.19359152150714i | -0.362781315123163 - 0.628355669829974i | -0.362781315123163 + 0.628355669829974i | 0.725562630246326 | 1.37824077248921")]
    [TestCase("x^4 + 3*x^3 - 61*x^2 + 94*x + 3426", "-7.46700206755087 - 2.42917289648807i | -7.46700206755087 + 2.42917289648807i | 5.96700206755087 - 4.46770104079638i | 5.96700206755087 + 4.46770104079638i")]
    [TestCase("10^12*(x - 1)^3 - 2", "0.999937003947505 - 0.000109112363597172i | 0.999937003947505 + 0.000109112363597172i | 1.00012599210499")]
    [TestCase("x^3 - sqrt(2)*x + 1", null)]
    public async Task GivesEveryDecimal(string polynomial, string? expected)
    {
        var numbers = (await Numbers(polynomial))!;
        if (expected is not null)
        {
            Assert.That(string.Join(" | ", numbers.Select(number => MathFormatting.FormatNumber(number, 15))), Is.EqualTo(expected));
            return;
        }

        // The product of the roots of x^3 - sqrt(2)*x + 1 is -1, and their sum 0:
        using (Assert.EnterMultipleScope())
        {
            Assert.That(numbers, Has.Count.EqualTo(3));
            Assert.That(Distance(numbers.Select(number => (Entity)number).Aggregate((product, number) => product * number) + 1), Is.LessThan(1e-20));
            Assert.That(Distance(numbers.Select(number => (Entity)number).Aggregate((sum, number) => sum + number)), Is.LessThan(1e-20));
        }

        static double Distance(Entity value) => NumericCheck.DistanceBetween(NumericEvaluator.EvaluateAt(value, 60), Entity.Number.Integer.Zero, EContext.ForPrecision(60)).ToDouble();
    }

    [TestCase("x^5 - x - 1")]
    [TestCase("x^6 + x^5 + 1")]
    public async Task ThereAreNoDecimalsWithoutAFormula(string polynomial) => Assert.That(await Numbers(polynomial), Is.Null);

    /// <summary>
    /// Two approximations next to the same root would leave another root out.
    /// </summary>
    [Test]
    public async Task RefusesApproximationsWhichMissARoot()
    {
        Entity.Number.Complex[] coefficients = [-2, 0, 1];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Refine(1.4m, -1.4m), Is.EqualTo("-1.4142135623731 | 1.4142135623731"));
            Assert.That(await Refine(1.4m, 1.5m), Is.Null);
            Assert.That(await Refine(1.4m, 0m), Is.Null, "The derivative is 0 there.");
        }

        async Task<string?> Refine(params decimal[] approximations) => await SERVICE.ComputeAsync(token =>
            RootRefinement.Refine(coefficients, [..approximations.Select(number => (Entity.Number.Complex)Entity.Number.Real.Create(EDecimal.FromDecimal(number)))], token) is { } numbers
                ? string.Join(" | ", numbers.Select(number => MathFormatting.FormatNumber(number, 15)))
                : null);
    }
}