using System.Text.Json;

using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks how the lists of expressions are read which a model passes, such as vectors.
/// </summary>
[TestFixture]
public sealed class ExpressionListsTests
{
    private static JsonElement Arguments(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static IReadOnlyList<IReadOnlyList<string>> ReadLists(string json) => ExpressionLists.ReadRequiredLists(Arguments($$"""{"vectors": {{json}}}"""), "vectors", "vector", "a whole vector");

    private static IReadOnlyList<string>? ReadList(string json) => ExpressionLists.ReadOptionalList(Arguments($$"""{"coefficients": {{json}}}"""), "coefficients", "for any other operation");

    [Test]
    public void KeepsEveryEntryWhereItStands()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ReadLists("""[["1", "1", "0"], ["1", "1", "0"]]"""), Is.EqualTo(new[] { new[] { "1", "1", "0" }, ["1", "1", "0"] }), "A reader for names would drop the second 1.");
            Assert.That(ReadList("""["2", "2"]"""), Is.EqualTo(new[] { "2", "2" }));
            Assert.That(ReadLists("[]"), Is.Empty);
            Assert.That(ReadLists("[[]]"), Is.EqualTo(new[] { Array.Empty<string>() }), "What is too short is for the operation to say.");
        }
    }

    [Test]
    public void TakesANumberWithoutQuotesWithAllItsDigits()
    {
        Assert.That(ReadLists("""[[1, -2.50, 0.1234567890123456789012345, 6.62607015e-34, " x + 1 "]]""")[0], Is.EqualTo(new[] { "1", "-2.50", "0.1234567890123456789012345", "6.62607015e-34", "x + 1" }));
    }

    [Test]
    public void AnOptionalListMayBeLeftOut()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ExpressionLists.ReadOptionalList(Arguments("{}"), "coefficients", "for any other operation"), Is.Null);
            Assert.That(ReadList("null"), Is.Null, "In strict mode, a model passes null for an argument it leaves out.");
            Assert.That(ReadList("[]"), Is.Empty);
        }
    }

    [TestCase("""[["1", true]]""", "Every entry of argument 'vectors' must be a string with a number or a formula, such as \"1/3\", but entry 2 of vector 1 was true.")]
    [TestCase("""[["1"], [["2"]]]""", "Every entry of argument 'vectors' must be a string with a number or a formula, such as \"1/3\", but entry 1 of vector 2 was [\"2\"].")]
    [TestCase("""[[null]]""", "Every entry of argument 'vectors' must be a string with a number or a formula, such as \"1/3\", but entry 1 of vector 1 was null.")]
    [TestCase("""["1", "2"]""", "Every value of argument 'vectors' must be a whole vector, but value 1 was \"1\".")]
    [TestCase("\"[1, 2]\"", "Argument 'vectors' must be a list of lists, each of them a whole vector, but was \"[1, 2]\".")]
    public void NamesWhatIsNoExpression(string json, string expected)
    {
        Assert.That(() => ReadLists(json), Throws.ArgumentException.With.Message.EqualTo(expected));
    }

    [TestCase("""["1", {}]""", "Every entry of argument 'coefficients' must be a string with a number or a formula, such as \"1/3\", but entry 2 was {}.")]
    [TestCase("2", "Argument 'coefficients' must be a list, but was 2. Leave it out for any other operation.")]
    public void NamesWhatIsNoCoefficient(string json, string expected)
    {
        Assert.That(() => ReadList(json), Throws.ArgumentException.With.Message.EqualTo(expected));
    }
}