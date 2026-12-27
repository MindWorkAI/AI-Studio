using AIStudio.Tools.Mathematics;

using AngouriMath;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Pins how AngouriMath computes with vectors.
/// </summary>
/// <remarks>
/// Its answers are exact for most vectors, but not usable everywhere: it takes anything for an entry of a vector,
/// answers vectors which do not fit with the unevaluated operation, and calls a tiny angle 0. Each test names
/// what the tools have to make up for. An update of AngouriMath which changes any of it fails here first, see
/// AngouriMathBehaviorTests.
/// </remarks>
[TestFixture]
public sealed class AngouriMathVectorBehaviorTests
{
    private static Entity Read(string text) => MathExpressionReader.Read(text, "expression");

    private static Entity.Matrix Vector(params string[] entries) => MathS.Vector([..entries.Select(Read)]);

    private static Entity Dot(Entity.Matrix first, Entity.Matrix second) => MathS.Matrices.DotProduct(first, second);

    private static Entity Cross(Entity.Matrix first, Entity.Matrix second) => MathS.Matrices.CrossProduct(first, second);

    private static Entity Norm(Entity.Matrix vector, string p) => MathS.Norm(vector, MathS.FromString(p));

    private static string Text(Entity expression) => expression.Stringize();

    [Test]
    public void WritesAVectorAsAListAndAsAColumn()
    {
        var vector = Vector("1/3", "sqrt(2)", "-5");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(vector), Is.EqualTo("[1 / 3, sqrt(2), -5]"));
            Assert.That(vector.Latexize(), Is.EqualTo(@"\begin{bmatrix}\frac{1}{3} \\ \sqrt{2} \\ -5\end{bmatrix}"));
            Assert.That(Text(Vector("7")), Is.EqualTo("[7]"));
        }
    }

    [Test]
    public void DotAndCrossProductsAreExact()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(Dot(Vector("1/3", "2/7", "0.1"), Vector("3/5", "7/2", "10")).Simplify()), Is.EqualTo("11/5"));
            Assert.That(Text(Dot(Vector("1+sqrt(2)", "sqrt(3)"), Vector("1-sqrt(2)", "sqrt(12)")).Simplify()), Is.EqualTo("5"));
            Assert.That(Text(Cross(Vector("1", "2", "3"), Vector("4", "5", "6")).Simplify()), Is.EqualTo("[-3, 6, -3]"));
            Assert.That(Text(Cross(Vector("sqrt(2)", "1", "0"), Vector("1", "sqrt(2)", "3")).Simplify()), Is.EqualTo("[3, (-3) * sqrt(2), 1]"));
            Assert.That(Text(Cross(Vector("a", "b", "c"), Vector("2*a", "2*b", "2*c")).Simplify()), Is.EqualTo("[0, 0, 0]"));
        }
    }

    [Test]
    public void VectorsWhichDoNotFitStayAsTheyAre()
    {
        // No error tells that the operation has no result, so the tools check the lengths before they compute:
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Dot(Vector("1", "2"), Vector("1", "2", "3")).InnerSimplified, Is.Not.InstanceOf<Entity.Number>().And.Not.InstanceOf<Entity.Matrix>());
            Assert.That(Cross(Vector("1", "2"), Vector("3", "4")).InnerSimplified, Is.Not.InstanceOf<Entity.Matrix>());
            Assert.That(Cross(Vector("1", "2", "3", "4"), Vector("3", "4", "5", "6")).InnerSimplified, Is.Not.InstanceOf<Entity.Matrix>());
        }
    }

    [Test]
    public void TheDotProductDoesNotConjugate()
    {
        // A length must not become 0 for a vector other than 0. The tools therefore refuse complex entries wherever they need a length:
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(Dot(Vector("i", "1"), Vector("i", "1")).Simplify()), Is.EqualTo("0"));
            Assert.That(Text(Norm(Vector("3*i", "4"), "2").Simplify()), Is.EqualTo("5"), "The norm takes the absolute values instead.");
        }
    }

    [Test]
    public void TheNormKeepsAbsoluteValuesAndTheMaximum()
    {
        // The square root of the dot product says the same for real entries, and is shorter:
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(Norm(Vector("a", "b"), "2").Simplify()), Does.Contain("abs("));
            Assert.That(Text(Norm(Vector("sqrt(2)", "-sqrt(3)", "1"), "+oo").Simplify()), Is.EqualTo("max(max(sqrt(2), sqrt(3)), 1)"), "The larger one of two roots stays open.");
            Assert.That(Text(MathS.Sqrt(Dot(Vector("a", "b"), Vector("a", "b"))).InnerSimplified), Is.EqualTo("sqrt(a ^ 2 + b ^ 2)"));
            Assert.That(Text(Read("sqrt(a^2)").Simplify()), Is.EqualTo("sqrt(a ^ 2)"), "Nothing is assumed about the sign of a variable.");
        }
    }

    [TestCase("+oo")]
    [TestCase("x = 1")]
    [TestCase("[1, 2]")]
    [TestCase("{ 1, 2 }")]
    public void TakesAnythingForAnEntry(string entry) => Assert.That(Text(Vector(entry, "1").InnerSimplified), Does.StartWith("["), "The tools refuse such an entry themselves.");

    [Test]
    public void NormalizingAZeroVectorGivesNoError()
    {
        var zero = Vector("0", "0");
        Assert.That(Text((zero / MathS.Sqrt(Dot(zero, zero))).InnerSimplified), Does.Contain("NaN"), "The tools refuse the zero vector themselves.");
    }

    [Test]
    public void AnEntryCarriesItsOwnCondition()
    {
        var sum = (Vector("x/x", "1") + Vector("1", "1")).Simplify();
        Assert.That(Text(sum), Does.Contain("provided"), "The tools collect the conditions of the entries and name them once.");
    }

    [TestCase("1/2", "pi / 3")]
    [TestCase("sqrt(2)/2", "pi / 4")]
    [TestCase("-sqrt(3)/2", "5/6 * pi")]
    [TestCase("(1+sqrt(5))/4", "pi / 5")]
    public void RecognizesTheAnglesOfCommonCosines(string cosine, string angle)
        => Assert.That(MathExpressionReader.Read(angle, "angle") - MathS.Arccos(Read(cosine)).Simplify(), Has.Property(nameof(Entity.Evaled)).EqualTo((Entity)0));

    [Test]
    public void SimplifiesAnAngleOnlyWellOnceItsCosineIsSimple()
    {
        // The vectors (1, 2, 3) and (4, 5, 6):
        var cosine = Read("32/(sqrt(14)*sqrt(77))");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(MathS.Arccos(cosine.Simplify())), Is.EqualTo("arccos(16/77 * sqrt(22))"));
            Assert.That(Text(MathS.Arccos(Read("t/sqrt(t^2)")).Simplify()), Does.Contain("t"), "The angle to (1, 0) is 0 or pi, depending on the sign of t.");
        }
    }

    [Test]
    public void TakesATinyAngleForZero()
    {
        // The vectors (1, 0) and (10^20, 1) are not parallel, so the tools decide with exact numbers whether an angle is 0:
        var cosine = Read("10^20/sqrt(10^40 + 1)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MathS.Arccos(cosine).Simplify(), Is.EqualTo((Entity)0));
            Assert.That(Text(Read("1*(10^40 + 1) - (10^20)^2").Simplify()), Is.EqualTo("1"));
        }
    }
}