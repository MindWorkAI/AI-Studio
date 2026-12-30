using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Checks what the remainders modulo prime numbers tell about polynomials of x, and that they never claim more than is certain.
/// </summary>
[TestFixture]
public sealed class ModularPolynomialsTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    /// <summary>
    /// Asks about polynomials whose unknown x is the first one of the ring.
    /// </summary>
    private static async Task<T> Ask<T>(Func<ModularPolynomials, Func<string, ExactPolynomial>, T> ask) => await SERVICE.ComputeAsync(token =>
    {
        var arithmetic = new ExactArithmetic(Domain.Complex, new(), NullLogger.Instance, token);
        var unknown = arithmetic.Ring.UnknownFor(MathS.Var("x")).Unknowns.Single();
        return ask(new(arithmetic.Ring, unknown), text => arithmetic.Reader.Read(EntryReader.Read(text, "polynomial")).Numerator);
    });

    [TestCase("x^2 - 1", "x - 1", true)]
    [TestCase("x^2 - 1", "x - 2", false)]
    [TestCase("x^2 - 2", "x - sqrt(2)", true)]
    [TestCase("x^2 - 2", "x + sqrt(2)", true)]
    [TestCase("x^2 - 2", "x - sqrt(3)", false)]
    [TestCase("x^2 - a^2", "x - a", true)]
    [TestCase("x^2 - a", "x - a", false)]
    [TestCase("x^2 - pi^2", "x + pi", true)]
    [TestCase("(x - a)*(x - e) - b*d", "x*b - a*b + d*e", false)]
    [TestCase("(x - a)*(x - e) - b*d", "x*b - a*b - d*e", false)]
    [TestCase("x^2 + 1", "x - i", true)]
    [TestCase("x^2 + 1", "x + i", true)]
    [TestCase("x^2 + 1", "x - 2*i", false)]
    [TestCase("x^2 - 2*i", "x - 1 - i", true)]
    [TestCase("x^2 + 2", "x - i*sqrt(2)", true)]
    [TestCase("x^2 + 2", "x - i*sqrt(3)", false)]
    [TestCase("x^2 + a^2", "x - i*a", true)]
    [TestCase("x^2 + sin(t)^2 - 1", "x - cos(t)", null)]
    public async Task FindsCommonRoots(string first, string second, bool? expected) => Assert.That(await Ask((polynomials, read) => polynomials.HaveCommonRoot(read(first), read(second))), Is.EqualTo(expected));

    /// <remarks>
    /// Modulo every prime number, x^4 + 1 and x^4 - 10*x^2 + 1 are products of polynomials with a smaller degree, although they are none
    /// themselves. The answer has to be that nothing is certain.
    /// </remarks>
    [TestCase("x - 5", true)]
    [TestCase("x^2 - 2", true)]
    [TestCase("x^2 - 4", false)]
    [TestCase("x^2 - 2*x + 1", false)]
    [TestCase("x^5 - x - 1", true)]
    [TestCase("x^3 - 16*x^2 - 12*x + 3", true)]
    [TestCase("x^4 + 1", false)]
    [TestCase("x^4 - 10*x^2 + 1", false)]
    [TestCase("x^2 - 2*sqrt(2)*x + 2", false)]
    [TestCase("x^2 - sqrt(2)", true)]
    [TestCase("x^2 - sqrt(2)*x - 4", false)]
    [TestCase("x^2 - sqrt(2)*sqrt(3)*x - sqrt(5)", true)]
    [TestCase("x^2 - (a + d)*x + a*d - b*c", true)]
    [TestCase("x^2 - (a + d)*x + a*d", false)]
    [TestCase("x^2 + i", true)]
    [TestCase("x^2 - 2*i", false)]
    [TestCase("x^2 - i*sqrt(2)", true)]
    [TestCase("x^2 - i*sqrt(3)*x", false)]
    [TestCase("x^5 + i*x + 1", true)]
    public async Task KnowsPolynomialsWithoutFactors(string polynomial, bool expected) => Assert.That(await Ask((polynomials, read) => polynomials.IsCertainlyIrreducible(read(polynomial))), Is.EqualTo(expected));

    [TestCase("")]
    [TestCase(" + i")]
    [TestCase(" + i*sqrt(2)")]
    public async Task NeverCallsAProductIrreducible(string addend)
    {
        var random = new Random(7);
        for (var run = 0; run < 40; run++)
        {
            var first = Polynomial(1 + run % 6);
            var second = Polynomial(1 + run % 5);
            Assert.That(await Ask((polynomials, read) => polynomials.IsCertainlyIrreducible(read($"({first})*({second})"))), Is.False, $"({first})*({second})");
        }

        string Polynomial(int degree) => string.Join(" + ", Enumerable.Range(0, degree + 1).Select(exponent => $"({random.Next(1, 100)}{addend})*x^{exponent}"));
    }
}