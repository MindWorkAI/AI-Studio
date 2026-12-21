using AIStudio.Assistants;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tests.Assistants;

/// <summary>
/// Checks how an assistant which works on documents as well as on texts starts, as its settings say.
/// </summary>
[TestFixture]
public sealed class AssistantStartModeTests
{
    [TestCase(AssistantStartMode.ASK_EVERY_TIME, AssistantContentMode.DOCUMENT, ExpectedResult = AssistantContentMode.UNDECIDED)]
    [TestCase(AssistantStartMode.DOCUMENT, AssistantContentMode.TEXT, ExpectedResult = AssistantContentMode.DOCUMENT)]
    [TestCase(AssistantStartMode.TEXT, AssistantContentMode.DOCUMENT, ExpectedResult = AssistantContentMode.TEXT)]
    [TestCase(AssistantStartMode.LAST_CHOICE, AssistantContentMode.DOCUMENT, ExpectedResult = AssistantContentMode.DOCUMENT)]
    [TestCase(AssistantStartMode.LAST_CHOICE, AssistantContentMode.TEXT, ExpectedResult = AssistantContentMode.TEXT)]
    [TestCase(AssistantStartMode.LAST_CHOICE, AssistantContentMode.UNDECIDED, ExpectedResult = AssistantContentMode.UNDECIDED)]
    public AssistantContentMode TheStartModeDecidesWhatTheAssistantStartsWith(AssistantStartMode startMode, AssistantContentMode lastChoice) => startMode.InitialContentMode(lastChoice);

    [Test]
    public void AnAssistantWithoutAChoiceAsks()
    {
        var lastContentModes = new LastContentModeService();

        Assert.That(lastContentModes.LastOf(AIStudio.Tools.Components.TRANSLATION_ASSISTANT), Is.EqualTo(AssistantContentMode.UNDECIDED));
    }

    [Test]
    public void EachAssistantKeepsItsOwnLastChoice()
    {
        var lastContentModes = new LastContentModeService();
        lastContentModes.Remember(AIStudio.Tools.Components.TRANSLATION_ASSISTANT, AssistantContentMode.DOCUMENT);
        lastContentModes.Remember(AIStudio.Tools.Components.GRAMMAR_SPELLING_ASSISTANT, AssistantContentMode.TEXT);
        lastContentModes.Remember(AIStudio.Tools.Components.TRANSLATION_ASSISTANT, AssistantContentMode.TEXT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lastContentModes.LastOf(AIStudio.Tools.Components.TRANSLATION_ASSISTANT), Is.EqualTo(AssistantContentMode.TEXT), "The newer choice counts.");
            Assert.That(lastContentModes.LastOf(AIStudio.Tools.Components.GRAMMAR_SPELLING_ASSISTANT), Is.EqualTo(AssistantContentMode.TEXT));
            Assert.That(lastContentModes.LastOf(AIStudio.Tools.Components.REWRITE_ASSISTANT), Is.EqualTo(AssistantContentMode.UNDECIDED), "A choice in another assistant decides nothing here.");
        }
    }
}