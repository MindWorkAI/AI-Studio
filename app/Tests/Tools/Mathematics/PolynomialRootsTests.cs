using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks the roots of polynomials of x which are written out, i.e., those up to the second degree.
/// </summary>
[TestFixture]
public sealed class PolynomialRootsTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static async Task<T> With<T>(string polynomial, Func<MatrixWorkspace, PolynomialRoots, ExactPolynomial, T> compute) => await SERVICE.ComputeAsync(token =>
    {
        var workspace = new MatrixWorkspace(Domain.Complex, new(), [], NullLogger.Instance, token);
        var unknown = workspace.Arithmetic.Ring.UnknownFor(MathS.Var("x")).Unknowns.Single();
        return compute(workspace, new(workspace.Arithmetic, unknown), workspace.Arithmetic.Reader.Read(EntryReader.Read(polynomial, "polynomial")).Numerator);
    });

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
        var values = await With(polynomial, (workspace, roots, read) => string.Join(" | ", roots.ValuesOf(read)!.Select(value => workspace.Writer.Write(ExactMatrix.Of(1, 1, (_, _) => value)).Entries[0].ToString())));

        Assert.That(values, Is.EqualTo(expected));
    }

    [Test]
    public async Task WritesOutNoRootsBeyondTheSecondDegree() => Assert.That(await With("x^3 - 2", (_, roots, read) => roots.ValuesOf(read)), Is.Null);
}