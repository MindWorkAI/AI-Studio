using AIStudio.Settings.DataModel;

namespace AIStudio.Tests.Settings;

/// <summary>
/// Checks which data sources a chat searches which continues the result of an assistant.
/// </summary>
/// <remarks>
/// The chat starts with a copy of the assistant's thread, the data source options of its run included. Before
/// assistants searched data sources, those options were always switched off, so "no data sources" needed no code of
/// its own. Now it does: otherwise, the chat would quietly search the data sources of the assistant.
/// </remarks>
[TestFixture]
public sealed class SendToChatDataSourceBehaviorTests
{
    private static readonly DataSourceOptions OPTIONS_OF_THE_ASSISTANT = new() { DisableDataSources = false, PreselectedDataSourceIds = ["papers"] };
    private static readonly DataSourceOptions CHAT_DEFAULTS = new() { DisableDataSources = false, AutomaticDataSourceSelection = true };

    [Test]
    public void NoDataSourcesSwitchesTheDataSourcesOfTheAssistantOff()
    {
        var options = SendToChatDataSourceBehavior.NO_DATA_SOURCES.ChooseDataSourceOptions(OPTIONS_OF_THE_ASSISTANT, CHAT_DEFAULTS);

        Assert.That(options.IsEnabled(), Is.False);
    }

    [Test]
    public void TheStandardOptionsAreThoseOfNewChats()
    {
        var options = SendToChatDataSourceBehavior.APPLY_STANDARD_CHAT_DATA_SOURCE_OPTIONS.ChooseDataSourceOptions(OPTIONS_OF_THE_ASSISTANT, CHAT_DEFAULTS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(options.AutomaticDataSourceSelection, Is.True);
            Assert.That(options.PreselectedDataSourceIds, Is.Empty);
            Assert.That(options, Is.Not.SameAs(CHAT_DEFAULTS), "The chat must not change the defaults of new chats.");
        }
    }

    [Test]
    public void KeepingTheDataSourcesOfTheAssistantCopiesThem()
    {
        var options = SendToChatDataSourceBehavior.KEEP_ASSISTANT_DATA_SOURCES.ChooseDataSourceOptions(OPTIONS_OF_THE_ASSISTANT, CHAT_DEFAULTS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(options.PreselectedDataSourceIds, Is.EqualTo(new[] { "papers" }));
            Assert.That(options.IsEnabled(), Is.True);
            Assert.That(options, Is.Not.SameAs(OPTIONS_OF_THE_ASSISTANT));
        }
    }

    [Test]
    public void EveryBehaviorHasADescription()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var behavior in Enum.GetValues<SendToChatDataSourceBehavior>())
                Assert.That(behavior.Description, Is.Not.EqualTo("Unknown behavior"), behavior.ToString());
        }
    }
}