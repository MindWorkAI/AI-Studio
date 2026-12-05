using AIStudio.Assistants.BeyondFactsLab;

namespace AIStudio.Tests.BeyondFactsLab;

/// <summary>
/// Checks how the BeyondFacts Lab shows the values it suggests for empty fields, and how it keeps them.
/// </summary>
[TestFixture]
public sealed class BflFieldSuggestionTests
{
    [Test]
    public void ASuggestionForSeveralChoicesShowsTheLabelsOfItsOptions()
    {
        var field = GoalDirections();
        var suggestion = new BflFieldSuggestion(field, $"{BflFieldCatalog.GOAL_INFORM},{BflFieldCatalog.GOAL_RAISE_AWARENESS}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(suggestion.IsKnown, Is.True);
            Assert.That(suggestion.Text, Is.EqualTo($"{LabelOf(field, BflFieldCatalog.GOAL_INFORM)}, {LabelOf(field, BflFieldCatalog.GOAL_RAISE_AWARENESS)}"));
        }
    }

    [TestCase("goal_inform,goal_unknown", TestName = "ASuggestionForSeveralChoicesWithAnUnknownOptionIsNotShown")]
    [TestCase("", TestName = "ASuggestionForSeveralChoicesWithoutAnOptionIsNotShown")]
    public void ASuggestionForSeveralChoicesWhichThisVersionCannotShowIsUnknown(string value)
    {
        var suggestion = new BflFieldSuggestion(GoalDirections(), value);

        Assert.That(suggestion.IsKnown, Is.False);
    }

    [Test]
    public void ATextSuggestionShowsItsValue()
    {
        var field = BflFieldCatalog.FIELDS.Single(candidate => candidate.Id == BflFieldCatalog.GOALS);
        var suggestion = new BflFieldSuggestion(field, "Die Zuhörenden verstehen das Projekt.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(suggestion.IsKnown, Is.True);
            Assert.That(suggestion.Text, Is.EqualTo("Die Zuhörenden verstehen das Projekt."));
        }
    }

    [Test]
    public void NewSuggestionsJoinTheEarlierOnesAndReplaceOnlyThoseForTheSameField()
    {
        var workState = new BflWorkState { FieldSuggestions = { [BflFieldCatalog.GOALS] = "Altes Ziel", [BflFieldCatalog.GOAL_DIRECTIONS] = BflFieldCatalog.GOAL_INFORM } };

        workState.AddSuggestions(new Dictionary<string, string> { [BflFieldCatalog.GOALS] = "Neues Ziel" });

        Assert.That(workState.FieldSuggestions, Is.EqualTo(new Dictionary<string, string>
        {
            [BflFieldCatalog.GOALS] = "Neues Ziel",
            [BflFieldCatalog.GOAL_DIRECTIONS] = BflFieldCatalog.GOAL_INFORM,
        }));
    }

    [Test]
    public void ASuggestionForSeveralChoicesIsOpenOnlyWhileNoOptionIsChosen()
    {
        var workState = new BflWorkState { FieldSuggestions = { [BflFieldCatalog.GOAL_DIRECTIONS] = BflFieldCatalog.GOAL_INFORM } };
        var form = new BflStepFormData();
        var open = workState.OpenSuggestions(BflStep.GOALS_AND_ROLE, form).Select(suggestion => suggestion.Field.Id).ToList();

        form.SetChoices(GoalDirections(), [BflFieldCatalog.GOAL_MODERATE]);
        var afterChoosing = workState.OpenSuggestions(BflStep.GOALS_AND_ROLE, form);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(open, Is.EqualTo(new[] { BflFieldCatalog.GOAL_DIRECTIONS }));
            Assert.That(afterChoosing, Is.Empty);
        }
    }

    private static BflFieldDefinition GoalDirections() => BflFieldCatalog.FIELDS.Single(field => field.Id == BflFieldCatalog.GOAL_DIRECTIONS);

    private static string LabelOf(BflFieldDefinition field, string optionId) => field.Options.Single(option => option.Id == optionId).Label;
}