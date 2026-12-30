using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks the decimals of the roots of polynomials of x: every root is there, once, with digits which are certain, or there are none at all.
/// </summary>
[TestFixture]
public sealed class PolynomialRootFinderTests
{
    private const int PRECISION = 60;

    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static async Task<T> With<T>(string polynomial, Func<PolynomialRootFinder, ExactPolynomial, int, ExactArithmetic, T> compute) => await SERVICE.ComputeAsync(token =>
    {
        var arithmetic = new ExactArithmetic(Domain.Complex, new(), NullLogger.Instance, token);
        var unknown = arithmetic.Ring.UnknownFor(MathS.Var("x")).Unknowns.Single();
        return compute(new(arithmetic, token), arithmetic.Reader.Read(EntryReader.Read(polynomial, "polynomial")).Numerator, unknown, arithmetic);
    });

    private static async Task<IReadOnlyList<Entity.Number.Complex>?> RootsOf(string polynomial) => await With(polynomial, (finder, read, unknown, _) => finder.Find(read, unknown)?.Numbers);

    private static async Task<string?> ValuesOf(string value, string polynomial) => await With(polynomial, (finder, read, unknown, arithmetic) =>
        finder.Find(read, unknown)!.ValuesOf(arithmetic.Reader.Read(EntryReader.Read(value, "value"))) is { } values ? Show(values) : null);

    private static string Show(IReadOnlyList<Entity.Number.Complex> numbers) => string.Join(" | ", numbers.Select(number => MathFormatting.FormatNumber(number, 15)));

    /// <summary>
    /// The polynomial of Wilkinson, whose roots are the integers from 1 on. A tiny change of a coefficient moves them far away.
    /// </summary>
    private static string Wilkinson(int degree) => string.Join(" * ", Enumerable.Range(1, degree).Select(root => $"(x - {root})"));

    private static double DistanceBetween(Entity first, Entity second) => NumericCheck.DistanceBetween(NumericEvaluator.EvaluateAt(first, PRECISION), NumericEvaluator.EvaluateAt(second, PRECISION), PrecisionContexts.Of(PRECISION)).ToDouble();

    [TestCase("x^3 - 16*x^2 - 12*x + 3", "-0.905740179521758 | 0.19824686339701 | 16.7074933161247")]
    [TestCase("x^3 - 2", "-0.629960524947437 - 1.09112363597172i | -0.629960524947437 + 1.09112363597172i | 1.25992104989487")]
    [TestCase("x^4 + 3*x^2 + 1", "-1.61803398874989i | -0.618033988749895i | 0.618033988749895i | 1.61803398874989i")]
    [TestCase("x^6 - 3*x^3 + 1", "-0.689120386244605 - 1.19359152150714i | -0.689120386244605 + 1.19359152150714i | -0.362781315123163 - 0.628355669829974i | -0.362781315123163 + 0.628355669829974i | 0.725562630246326 | 1.37824077248921")]
    [TestCase("x^4 + 3*x^3 - 61*x^2 + 94*x + 3426", "-7.46700206755087 - 2.42917289648807i | -7.46700206755087 + 2.42917289648807i | 5.96700206755087 - 4.46770104079638i | 5.96700206755087 + 4.46770104079638i")]
    [TestCase("10^12*(x - 1)^3 - 2", "0.999937003947505 - 0.000109112363597172i | 0.999937003947505 + 0.000109112363597172i | 1.00012599210499")]
    [TestCase("x^3 - sqrt(2)*x + 1", null)]
    [TestCase("x^5 - x - 1", "-0.764884433600585 - 0.352471546031726i | -0.764884433600585 + 0.352471546031726i | 0.181232444469875 - 1.08395410131771i | 0.181232444469875 + 1.08395410131771i | 1.16730397826142")]
    [TestCase("x^5 + 3*x + 1", null)]
    [TestCase("x^6 + x^5 + 1", null)]
    [TestCase("x^5 + x - sqrt(2)", null)]
    [TestCase("x^6 + pi*x", null)]
    [TestCase("x^7 + i*x^2 + sqrt(3)", null)]
    [TestCase("x^5 - 10^40*x + 1", null)]
    [TestCase("10^30*x^5 + x^2/10^30 - 1", null)]
    [TestCase("10^30*(x - 1)^5 - 2", null)]
    [TestCase("x^20 - x - 1", null)]
    public async Task FindsEveryRoot(string polynomial, string? expected)
    {
        var numbers = (await RootsOf(polynomial))!;
        if (expected is not null)
            Assert.That(Show(numbers), Is.EqualTo(expected));

        // The first coefficients and the last one follow from all roots together, so none is missing and none is there twice:
        var coefficients = await With(polynomial, (_, read, unknown, arithmetic) => read.CoefficientsOf(unknown).Select(arithmetic.Writer.Write).ToList());
        await SERVICE.ComputeAsync(_ =>
        {
            var degree = coefficients.Count - 1;
            var product = numbers.Aggregate((Entity)1, (product, number) => NumericEvaluator.EvaluateAt(product * number, PRECISION));
            var sum = numbers.Aggregate((Entity)0, (sum, number) => NumericEvaluator.EvaluateAt(sum + number, PRECISION));
            var largest = numbers.Max(number => DistanceBetween(number, 0));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(numbers, Has.Count.EqualTo(degree));
                Assert.That(DistanceBetween(product * coefficients[^1] * (degree % 2 == 0 ? 1 : -1) / (coefficients[0].InnerSimplified == 0 ? 1 : coefficients[0]), coefficients[0].InnerSimplified == 0 ? 0 : 1), Is.LessThan(1e-20));
                Assert.That(DistanceBetween(sum + coefficients[^2] / coefficients[^1], 0) / largest, Is.LessThan(1e-20));
            }

            return true;
        });
    }

    [TestCase(5)]
    [TestCase(20)]
    [TestCase(50)]
    public async Task FindsRootsWhichDependOnEveryDigit(int degree) => Assert.That(Show((await RootsOf(Wilkinson(degree)))!), Is.EqualTo(string.Join(" | ", Enumerable.Range(1, degree))));

    [Test]
    public async Task FindsRootsWhichLieCloseTogether()
    {
        var numbers = (await RootsOf("10^200*(x - 1)^20 - 2"))!;

        // The real roots are 1 - (2 / 10^200)^(1/20) and 1 + (2 / 10^200)^(1/20):
        Assert.That(numbers.Where(number => number is Entity.Number.Real).Select(number => MathFormatting.FormatNumber(number, 15)), Is.EqualTo(["0.999999999896474", "1.00000000010353"]));
    }

    /// <summary>
    /// With real coefficients, a root is real or has a conjugate, and the same digits show both of them.
    /// </summary>
    [Test]
    public async Task PutsConjugatesNextToEachOther()
    {
        var texts = (await RootsOf("x^20 - x - 1"))!.Select(number => MathFormatting.FormatNumber(number, 15)).ToList();
        var complex = texts.Where(text => text.EndsWith('i')).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(texts, Has.Count.EqualTo(20));
            Assert.That(complex, Has.Count.EqualTo(18));
            foreach (var pair in complex.Chunk(2))
                Assert.That(pair[1], Is.EqualTo(pair[0].Replace(" - ", " + ")));
        }
    }

    [TestCase("x^6 - x", "0")]
    [TestCase("x^7 - 2*x^2 + x", "0")]
    public async Task FindsTheRootZero(string polynomial, string expected) => Assert.That((await RootsOf(polynomial))!.Select(number => MathFormatting.FormatNumber(number, 15)), Has.One.EqualTo(expected));

    [TestCase("(x^2 - 3)^2")]
    [TestCase("(x^5 - x - 1)^2")]
    public async Task HasNoNumbersWhenARootOccursTwice(string polynomial) => Assert.That(await RootsOf(polynomial), Is.Null);

    [Test]
    public async Task FindsRootsUpToTheLargestDegree()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await RootsOf("x^100 - x - 1"), Has.Count.EqualTo(100));
            Assert.That(await RootsOf("x^101 - x - 1"), Is.Null);
            Assert.That(await With("x^101 - x - 1", (finder, read, unknown, _) => finder.DescribeMissingRoots(read, unknown)), Is.EqualTo("the polynomial has degree 101, but the tool finds the roots of polynomials up to degree 100, so there are neither values nor decimals for them."));
        }
    }

    [Test]
    public async Task GivesUpWhenItTakesTooMuchWork()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await RootsOf(Wilkinson(80)), Is.Null);
            Assert.That(await With("x", (finder, _, unknown, arithmetic) => Enumerable.Range(1, 20).Select(number => finder.Find(arithmetic.Reader.Read(EntryReader.Read($"x^100 - x - {number}", "polynomial")).Numerator, unknown) is not null).ToList()), Does.Contain(true).And.Contain(false), "The limit holds for all polynomials of a call together.");
            Assert.That(await With(Wilkinson(80), (finder, read, unknown, _) => finder.DescribeMissingRoots(read, unknown)), Is.EqualTo("the tool could not find the roots of the polynomial with certain digits, so there are neither values nor decimals for them."));
        }
    }

    [Test]
    public async Task LooksForTheRootsOfAPolynomialOnlyOnce() => await With("x^100 - x - 1", (finder, read, unknown, _) =>
    {
        var roots = finder.Find(read, unknown);
        Assert.That(Enumerable.Range(0, 20).Select(_ => finder.Find(read, unknown)), Has.All.SameAs(roots), "Otherwise, the work would exceed the limit.");
        return true;
    });

    [Test]
    public async Task StopsWhenTheCallIsCancelled() => await With("x^100 - x - 1", (_, read, unknown, arithmetic) =>
    {
        Assert.That(() => new PolynomialRootFinder(arithmetic, new(canceled: true)).Find(read, unknown), Throws.InstanceOf<OperationCanceledException>());
        return true;
    });

    [TestCase("1", "1 | 1 | 1 | 1 | 1")]
    [TestCase("0", "0 | 0 | 0 | 0 | 0")]
    [TestCase("x^5 - x", "1 | 1 | 1 | 1 | 1")]
    [TestCase("x/2 + 1", "0.617557783199708 - 0.176235773015863i | 0.617557783199708 + 0.176235773015863i | 1.09061622223494 - 0.541977050658855i | 1.09061622223494 + 0.541977050658855i | 1.58365198913071")]
    public async Task GivesValuesAtTheRoots(string value, string expected) => Assert.That(await ValuesOf(value, "x^5 - x - 1"), Is.EqualTo(expected));

    /// <summary>
    /// Only a proof tells a value which is 0 from one far below its terms.
    /// </summary>
    [TestCase("x^2 - 2", "(x^2 - 2)*(x - 3)", "0 | 0 | 7")]
    [TestCase("x^2 - 2 + 1/10^30", "(x^2 - 2)*(x - 3)", "1e-30 | 1e-30 | 7")]
    [TestCase("x^2 - 2 + 1/10^150", "(x^2 - 2)*(x - 3)", "1e-150 | 1e-150 | 7")]
    [TestCase("x^2 - 2 + 1/10^500", "(x^2 - 2)*(x - 3)", null)]
    [TestCase("x", "x^3 - x", "-1 | 0 | 1")]
    [TestCase("x^2 + x", "x^3 - x", "0 | 0 | 2")]
    public async Task TellsTinyValuesFromZero(string value, string polynomial, string? expected) => Assert.That(await ValuesOf(value, polynomial), Is.EqualTo(expected));
}