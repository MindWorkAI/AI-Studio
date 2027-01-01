using System.Text.Json.Nodes;

using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Formulas;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks what a model reads when it looks up a formula.
/// </summary>
[TestFixture]
public sealed class LookUpFormulaToolTests
{
    /// <summary>
    /// The most characters of a result with as many full entries as fit, about 1,000 tokens.
    /// </summary>
    private const int MAX_RESULT_LENGTH = 4_000;

    private static readonly IReadOnlyList<TestCaseData> FORMULAS = [..FormulaBook.ALL.Select(formula => new TestCaseData(formula).SetArgDisplayNames(formula.Id))];

    /// <summary>
    /// A chat with the Mathematics collection, whose tools the model may call together.
    /// </summary>
    private static readonly IReadOnlySet<string> MATHEMATICS_TOOL_IDS = new MathematicsToolCollection().GetDefinition().ToolIds.ToHashSet(StringComparer.Ordinal);

    private static JsonObject LookUp(string query) => LookUpFormulaTool.LookUp(query, MATHEMATICS_TOOL_IDS);

    private static JsonArray Entries(JsonObject result) => result["formulas"]!.AsArray();

    private static JsonObject Entry(string id) => Entries(LookUp(id)).Single()!.AsObject();

    private static string Text(JsonObject entry, string property) => entry[property]!.GetValue<string>();

    private static IEnumerable<string> Texts(JsonNode? list) => list!.AsArray().Select(text => text!.GetValue<string>());

    [Test]
    public void AnEntryHoldsEverythingTheBookKnows()
    {
        var entry = Entry("loan_payment");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.Select(property => property.Key), Is.EqualTo(new[] { "id", "latex", "name", "description", "variables", "conditions", "expression", "compute_with", "related", "sources" }));
            Assert.That(Text(entry, "latex"), Does.StartWith(@"A = \frac{"));
            Assert.That(Text(entry, "expression"), Is.EqualTo("PV * r / (1 - (1 + r) ^ (-n))"));
            Assert.That(Text(entry, "compute_with"), Is.EqualTo(ToolSelectionRules.CALCULATE_TOOL_ID));
            Assert.That(entry["variables"]!.AsObject().Select(variable => variable.Key), Is.EqualTo(new[] { "A", "PV", "r", "n" }), "The variable the formula gives comes first.");
            Assert.That(Texts(entry["conditions"]), Is.EqualTo(new[] { "r > -1: the rate is above -100%", "r <> 0: the rate is not 0; without interest, the payment is PV/n" }));
            Assert.That(Texts(entry["related"]), Does.Contain("outstanding_balance"));
            Assert.That(entry["sources"]!.AsArray(), Has.Count.EqualTo(2));
            Assert.That(entry["sources"]![1]!["address"]!.GetValue<string>(), Is.EqualTo("https://de.wikipedia.org/wiki/Annuit%C3%A4tendarlehen"));
            Assert.That(entry["sources"]![1]!["language"]!.GetValue<string>(), Is.EqualTo(FormulaSource.GERMAN));
        }
    }

    [Test]
    public void ASumOverAListComesWithAnExample()
    {
        var entry = Entry("net_present_value");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(entry, "expression"), Is.EqualTo("sum(CF_t / (1 + r) ^ t, t, 0, n)"));
            Assert.That(Text(entry, "written_out_example"), Is.EqualTo("CF_0 / (1 + r) ^ 0 + CF_1 / (1 + r) ^ 1 + CF_2 / (1 + r) ^ 2"), "Calculate does not know that CF_t is an entry of a list.");
        }
    }

    [Test]
    public void AnEquationNamesTheToolWhichSolvesIt()
    {
        var entry = Entry("internal_rate_of_return");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(entry, "expression"), Is.EqualTo("sum(CF_t / (1 + r) ^ t, t, 0, n) = 0"));
            Assert.That(Text(entry, "written_out_example"), Is.EqualTo("CF_0 / (1 + r) ^ 0 + CF_1 / (1 + r) ^ 1 + CF_2 / (1 + r) ^ 2 = 0"));
            Assert.That(Text(entry, "compute_with"), Is.EqualTo(ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID));
        }
    }

    /// <summary>
    /// A model which reads the name of a missing tool calls it all the same, so an entry names only what the chat offers.
    /// </summary>
    [TestCase("first_tool,second_tool", "first_tool", TestName = "The best tool comes first")]
    [TestCase("second_tool", "second_tool", TestName = "The next tool takes the place of a missing one")]
    [TestCase("another_tool", null, TestName = "Without any of them, no tool is named")]
    public void AnEntryNamesTheBestToolWhichTheChatOffers(string offeredToolIds, string? expectedToolId)
    {
        var formula = InterestFormulas.COMPOUND_INTEREST with { ComputedBy = ["first_tool", "second_tool"] };
        var entry = FormulaWriter.WriteEntry(formula, offeredToolIds.Split(',').ToHashSet(StringComparer.Ordinal));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry["compute_with"]?.GetValue<string>(), Is.EqualTo(expectedToolId));
            Assert.That(entry["compute_note"]?.GetValue<string>(), Is.EqualTo(expectedToolId is null ? "This chat has no tool which computes with this formula." : null));
        }
    }

    [Test]
    public async Task TheToolsOfTheRequestAreTheOnesItMayName()
    {
        var tool = new LookUpFormulaTool(new MathComputationService(NullLogger<MathComputationService>.Instance));
        var withCalculate = await tool.ExecuteAsync(DescribedToolCall.Arguments("""{"query":"loan_payment"}"""), ContextWith(ToolSelectionRules.CALCULATE_TOOL_ID));
        var withoutCalculate = await tool.ExecuteAsync(DescribedToolCall.Arguments("""{"query":"loan_payment"}"""), ContextWith(ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(withCalculate.ToModelContent(), Does.Contain("\"compute_with\":\"calculate\""));
            Assert.That(withoutCalculate.ToModelContent(), Does.Not.Contain("compute_with").And.Contain("compute_note"));
        }
    }

    [TestCaseSource(nameof(FORMULAS))]
    public void TheExpressionReadsAsTheFormulaItself(Formula formula)
    {
        var entry = Entry(formula.Id);
        var expected = formula.IsExplicit ? formula.Right : $"{formula.Left} = {formula.Right}";
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MathExpressionReader.Read(Text(entry, "expression"), "expression"), Is.EqualTo(MathExpressionReader.Read(expected, "formula")), "The model hands this text to another tool, which has to read the same formula.");
            Assert.That(entry.ContainsKey("sources"), Is.Not.EqualTo(entry.ContainsKey("source_note")));
        }
    }

    [Test]
    public void AFormulaWithoutASourceSaysSo()
    {
        var entry = FormulaWriter.WriteEntry(InterestFormulas.COMPOUND_INTEREST with { Sources = [] }, MATHEMATICS_TOOL_IDS);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(entry, "source_note"), Is.EqualTo("No source is listed: this formula is common knowledge."));
            Assert.That(entry.ContainsKey("sources"), Is.False);
        }
    }

    [Test]
    public void AToolWhichComputesNamesTheFormulaShortly()
    {
        var reference = FormulaWriter.WriteReference(LoanFormulas.PAYMENT);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reference.Select(property => property.Key), Is.EqualTo(new[] { "id", "latex" }));
            Assert.That(Text(reference, "latex"), Is.EqualTo(Text(Entry("loan_payment"), "latex")));
        }
    }

    [Test]
    public void FurtherFormulasAreOnlyNamed()
    {
        var result = LookUp("loan_payment, present_value, net_present_value, simple_interest, compound_interest");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Entries(result).Select(entry => entry!["id"]!.GetValue<string>()), Is.EqualTo(new[] { "loan_payment", "present_value", "net_present_value" }));
            Assert.That(result["further_formulas"]!.ToJsonString(), Is.EqualTo("""{"simple_interest":"Simple interest","compound_interest":"Compound interest"}"""));
        }
    }

    [Test]
    public void WithoutAMatchTheResultOnlyStatesSo()
    {
        var result = LookUp("Ohm's law");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Entries(result), Is.Empty);
            Assert.That(Text(result, "message"), Is.EqualTo("The formula book holds no formula which fits these words. It covers finance (interest, annuities, loans, investments, and depreciation)."));
        }
    }

    [Test]
    public void EveryAreaHasTopics()
    {
        using (Assert.EnterMultipleScope())
            foreach (var area in Enum.GetValues<FormulaArea>())
                Assert.That(area.Topics, Is.Not.Empty);
    }

    [TestCaseSource(nameof(FORMULAS))]
    public void AResultStaysShort(Formula formula)
    {
        var result = new ToolExecutionResult { JsonContent = LookUp(formula.Name) };

        Assert.That(result.ToModelContent(), Has.Length.LessThanOrEqualTo(MAX_RESULT_LENGTH));
    }

    [Test]
    public async Task TheSourcesOfAFormulaAreNoSourcesOfTheAnswer()
    {
        var tool = new LookUpFormulaTool(new MathComputationService(NullLogger<MathComputationService>.Instance));
        var result = await tool.ExecuteAsync(DescribedToolCall.Arguments("""{"query":"net_present_value"}"""), ContextWith(ToolSelectionRules.CALCULATE_TOOL_ID));

        Assert.That(result.Sources, Is.Empty, "The tool never read these pages, so the model names them in its answer.");
    }

    private static ToolExecutionContext ContextWith(string offeredToolId)
    {
        var context = DescribedToolCall.Context();
        return new()
        {
            Definition = new(),
            ChatThread = context.ChatThread,
            Provider = context.Provider,
            SettingsManager = context.SettingsManager,
            SettingsValues = context.SettingsValues,
            OfferedToolDefinitions = [new() { Id = offeredToolId }],
        };
    }
}