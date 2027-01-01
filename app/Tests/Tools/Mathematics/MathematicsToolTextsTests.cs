using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks what every tool of the collections which compute tells a model about itself.
/// </summary>
[TestFixture]
public sealed class MathematicsToolTextsTests : ToolRegistryTestBase
{
    /// <summary>
    /// Checks that no tool names a tool of another collection, which an organization may have switched off.
    /// </summary>
    [Test]
    public void NoBusinessToolNamesAToolOfTheMathematicsCollection()
    {
        var businessToolIds = new BusinessMathematicsToolCollection().GetDefinition().ToolIds;
        var definitions = ToolsOfTheApp.CreateTools(this.SettingsManager, this.CreateToolSettingsService()).Select(tool => tool.GetDefinition()).Where(definition => businessToolIds.Contains(definition.Id));
        using (Assert.EnterMultipleScope())
            foreach (var definition in definitions)
                foreach (var toolId in new MathematicsToolCollection().GetDefinition().ToolIds)
                    Assert.That($"{definition.SystemPromptInstructions} {definition.Function.DescriptionForLLM} {definition.Function.Parameters.GetRawText()}", Does.Not.Contain($"`{toolId}`"), definition.Id);
    }

    /// <summary>
    /// Checks that no tool names the library which computes.
    /// </summary>
    /// <param name="toolId">The tool. The collections list the same ones, see EveryToolOfTheCollectionsIsChecked.</param>
    [TestCase(ToolSelectionRules.CALCULATE_TOOL_ID)]
    [TestCase(ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID)]
    [TestCase(ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID)]
    [TestCase(ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID)]
    [TestCase(ToolSelectionRules.FINANCIAL_MATHEMATICS_TOOL_ID)]
    [TestCase(ToolSelectionRules.AMORTIZATION_SCHEDULE_TOOL_ID)]
    [TestCase(ToolSelectionRules.DEPRECIATION_SCHEDULE_TOOL_ID)]
    public void NoToolNamesTheLibrary(string toolId)
    {
        var definition = ToolsOfTheApp.CreateTools(this.SettingsManager, this.CreateToolSettingsService()).Select(tool => tool.GetDefinition()).Single(definition => definition.Id == toolId);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(definition.SystemPromptInstructions, Does.Not.Contain("Angouri").IgnoreCase.And.Not.Contains("faer").IgnoreCase, "A model would take the name for something it may call or look up.");
            Assert.That(definition.RuleBeforeLoading, Does.Not.Contain("Angouri").IgnoreCase.And.Not.Contains("faer").IgnoreCase);
            Assert.That(definition.Function.DescriptionForLLM, Does.Not.Contain("Angouri").IgnoreCase.And.Not.Contains("faer").IgnoreCase);
            Assert.That(definition.Function.Parameters.GetRawText(), Does.Not.Contain("Angouri").IgnoreCase.And.Not.Contains("faer").IgnoreCase);
        }
    }

    [Test]
    public void EveryToolOfTheCollectionsIsChecked()
    {
        var checkedTools = typeof(MathematicsToolTextsTests).GetMethod(nameof(this.NoToolNamesTheLibrary))!.GetCustomAttributes(typeof(TestCaseAttribute), false).Cast<TestCaseAttribute>().Select(testCase => testCase.Arguments[0]);

        Assert.That(checkedTools, Is.EquivalentTo(new IToolCollection[] { new MathematicsToolCollection(), new BusinessMathematicsToolCollection() }.SelectMany(collection => collection.GetDefinition().ToolIds)));
    }
}