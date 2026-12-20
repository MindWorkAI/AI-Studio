using System.Text.RegularExpressions;

using AIStudio.Assistants.BeyondFactsLab;

namespace AIStudio.Tests.BeyondFactsLab;

/// <summary>
/// Checks the request which lets the model suggest values for the empty fields of a step from the material in the
/// BeyondFacts Lab, and when the lab sends it.
/// </summary>
[TestFixture]
public sealed class BflFieldSuggestionRequestTests
{
    [Test]
    public async Task TheRequestOfEveryStepWhichSuggestsFromTheMaterialNamesEachEmptyField()
    {
        var template = await BflPromptLibrary.ReadAsync(BflPromptLibrary.FIELD_SUGGESTIONS_PATH);
        foreach (var step in BflStep.All.Where(step => step.SuggestsFromMaterial))
        {
            var request = BflPromptComposer.ComposeFieldSuggestionRequest(template, step, new BflStepFormData());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(request, Does.Not.Contain("{{"), step.ToString());
                foreach (var field in BflMarkdownSections.SuggestableFields(step, new BflStepFormData()))
                    Assert.That(request, Does.Contain($"- [{BflMarkdownSections.FIELD_PREFIX}{field.Id}] {field.Label} ("), $"{step}: {field.Id}");
            }
        }
    }

    [Test]
    public void TheRequestListsOnlyTheEmptyFieldsWithoutAnInstructionAroundThem()
    {
        var form = new BflStepFormData();
        form.Set(BflFieldCatalog.FORMAT, "Podium");

        var request = BflPromptComposer.ComposeFieldSuggestionRequest("{{FIELD_LIST}}", BflStep.FRAMEWORK, form);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(request, Does.StartWith($"- [{BflMarkdownSections.FIELD_PREFIX}"));
            Assert.That(request, Does.Contain($"[{BflMarkdownSections.FIELD_PREFIX}{BflFieldCatalog.AUDIENCE}]"));
            Assert.That(request, Does.Not.Contain($"[{BflMarkdownSections.FIELD_PREFIX}{BflFieldCatalog.FORMAT}]"));
            Assert.That(request, Does.Not.Contain("„Ihre Angaben“"), "The prompt says what to do with the list.");
        }
    }

    [Test]
    public void TheListOfTheRequestIsTheSameAsInTheRequestForAWorkState()
    {
        var fieldList = BflPromptComposer.ComposeFieldSuggestionRequest("{{FIELD_LIST}}", BflStep.GOALS_AND_ROLE, new BflStepFormData());
        var workState = BflPromptComposer.ComposeWorkStateRequest("{{FIELDS}}", BflStep.GOALS_AND_ROLE, new BflStepFormData());

        Assert.That(workState, Does.EndWith(fieldList));
    }

    [Test]
    public void TheRequestIsAPromptTheTestFolderMayReplaceWithItsOwnPlaceholder()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflPromptLibrary.AllPaths, Does.Contain(BflPromptLibrary.FIELD_SUGGESTIONS_PATH));
            Assert.That(BflPromptLibrary.PlaceholdersOf(BflPromptLibrary.FIELD_SUGGESTIONS_PATH), Is.EquivalentTo(new[] { BflPromptTemplate.FIELD_LIST }));
        }
    }

    [Test]
    public async Task EveryFieldTheBuiltInRequestNamesExists()
    {
        var template = await BflPromptLibrary.ReadBuiltInAsync(BflPromptLibrary.FIELD_SUGGESTIONS_PATH);
        var named = Regex.Matches(template, @"\[FIELD:(?<id>[a-z_]+)\]").Select(match => match.Groups["id"].Value).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(named, Is.Not.Empty);
            foreach (var id in named)
                Assert.That(BflFieldCatalog.FIELDS.Any(field => field.Id == id && field.Step.SuggestsFromMaterial), Is.True, id);
        }
    }

    [Test]
    public void OnlyTheEventDetailsTheGoalsAndTheKnowledgeSuggestFromTheMaterial()
    {
        var steps = BflStep.All.Where(step => step.SuggestsFromMaterial);

        Assert.That(steps, Is.EqualTo(new[] { BflStep.FRAMEWORK, BflStep.GOALS_AND_ROLE, BflStep.KNOWLEDGE }));
    }

    [Test]
    public void TheLabLooksThroughTheMaterialOnlyWhileAFieldIsEmpty()
    {
        var filled = new BflStepFormData();
        filled.Set(BflFieldCatalog.GOALS, "Ziel");
        filled.Set(BflFieldCatalog.GOAL_DIRECTIONS, BflFieldCatalog.GOAL_INFORM);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflFieldSuggestionGenerator.HasFieldsToSuggest(BflStep.GOALS_AND_ROLE, new BflStepFormData()), Is.True);
            Assert.That(BflFieldSuggestionGenerator.HasFieldsToSuggest(BflStep.GOALS_AND_ROLE, filled), Is.False);
            Assert.That(BflFieldSuggestionGenerator.HasFieldsToSuggest(BflStep.VALUES_AND_PERSPECTIVES, new BflStepFormData()), Is.False, "The material never says what matters to the person.");
        }
    }
}