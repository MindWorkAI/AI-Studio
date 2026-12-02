using AIStudio.Assistants;
using AIStudio.Chat;
using AIStudio.Settings;
using AIStudio.Tools.Services;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Assistants;

/// <summary>
/// Checks what the threads of assistant requests send as their system prompt.
/// </summary>
/// <remarks>
/// The requests of an assistant and the dialog which shows the system prompt of the next one start
/// from these threads. So the parts their system prompt is made of are what both the model and the
/// user get to see.
/// </remarks>
[TestFixture]
public sealed class AssistantThreadsTests
{
    private const string ASSISTANT_PROMPT = "You translate the text of the user into German.";
    private const string PROVIDER_ID = "provider";

    private static readonly string PROFILE_ID = Guid.NewGuid().ToString();

    [Test]
    public void ARunSendsThePromptOfTheAssistantWithTheSelectedProfile()
    {
        using var rustService = new RustService("1", "unused");
        var settings = Settings(rustService);
        var thread = AssistantThreads.ForRun(ASSISTANT_PROMPT, includeDateTime: false, PROVIDER_ID, PROFILE_ID, Guid.Empty, "Assistant - Translation");

        var prepared = thread.BuildSystemPrompt(settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(prepared.Parts.Select(part => part.Kind), Is.EqualTo(new[] { SystemPromptPartKind.BASE_PROMPT, SystemPromptPartKind.PROFILE }));
            Assert.That(prepared.Parts[0].Text, Is.EqualTo(ASSISTANT_PROMPT));
            Assert.That(prepared.Parts[1].SourceName, Is.EqualTo("Developer"));
        }
    }

    [Test]
    public void ARunWithoutProfileSendsThePromptOfTheAssistantAlone()
    {
        using var rustService = new RustService("1", "unused");
        var settings = Settings(rustService);
        var thread = AssistantThreads.ForRun(ASSISTANT_PROMPT, includeDateTime: false, PROVIDER_ID, Profile.NO_PROFILE.Id, Guid.Empty, "Assistant - Translation");

        var prepared = thread.BuildSystemPrompt(settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(prepared.Text, Is.EqualTo(ASSISTANT_PROMPT));
            Assert.That(prepared.Parts.Select(part => part.Kind), Is.EqualTo(new[] { SystemPromptPartKind.BASE_PROMPT }));
        }
    }

    [Test]
    public void ARunWithTheDateNamesItFirst()
    {
        using var rustService = new RustService("1", "unused");
        var settings = Settings(rustService);
        var thread = AssistantThreads.ForRun(ASSISTANT_PROMPT, includeDateTime: true, PROVIDER_ID, PROFILE_ID, Guid.Empty, "Assistant - Translation");

        var prepared = thread.BuildSystemPrompt(settings);

        Assert.That(prepared.Parts.Select(part => part.Kind), Is.EqualTo(new[] { SystemPromptPartKind.DATE_TIME, SystemPromptPartKind.BASE_PROMPT, SystemPromptPartKind.PROFILE }));
    }

    [Test]
    public void ARunKeepsItsProviderAndWorkspaceAndGetsAChatOfItsOwn()
    {
        var workspaceId = Guid.NewGuid();
        var first = AssistantThreads.ForRun(ASSISTANT_PROMPT, includeDateTime: false, PROVIDER_ID, PROFILE_ID, workspaceId, "Bias of the day");
        var second = AssistantThreads.ForRun(ASSISTANT_PROMPT, includeDateTime: false, PROVIDER_ID, PROFILE_ID, workspaceId, "Bias of the day");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.SelectedProvider, Is.EqualTo(PROVIDER_ID));
            Assert.That(first.WorkspaceId, Is.EqualTo(workspaceId));
            Assert.That(first.Name, Is.EqualTo("Bias of the day"));
            Assert.That(first.Blocks, Is.Empty);
            Assert.That(first.ChatId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(first.ChatId, Is.Not.EqualTo(second.ChatId));
        }
    }

    [Test]
    public void APrivateRequestSendsItsPromptAloneAndRunsNoTools()
    {
        using var rustService = new RustService("1", "unused");
        var settings = Settings(rustService);
        var thread = AssistantThreads.ForPrivateRequest(ASSISTANT_PROMPT, PROVIDER_ID, "Translation");

        var prepared = thread.BuildSystemPrompt(settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(prepared.Text, Is.EqualTo(ASSISTANT_PROMPT));
            Assert.That(prepared.Parts.Select(part => part.Kind), Is.EqualTo(new[] { SystemPromptPartKind.BASE_PROMPT }));
            Assert.That(thread.SelectedProfile, Is.EqualTo(Profile.NO_PROFILE.Id));
            Assert.That(thread.RuntimeSelectedToolIds, Is.Empty);
            Assert.That(thread.RuntimeToolsAreAssistantManaged, Is.True, "Nobody asked the user for tools, so an empty selection is no hidden one.");
        }
    }

    [Test]
    public void AFileOfABatchSendsItsPromptAloneAndRunsTheToolsOfTheJob()
    {
        using var rustService = new RustService("1", "unused");
        var settings = Settings(rustService);
        string[] selectedToolIds = ["web_search", "read_web_page"];
        string[] runnableToolIds = ["read_web_page"];
        var thread = AssistantThreads.ForBatchFile(ASSISTANT_PROMPT, PROVIDER_ID, "Batch Processing", selectedToolIds, runnableToolIds);

        var prepared = thread.BuildSystemPrompt(settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(prepared.Text, Is.EqualTo(ASSISTANT_PROMPT));
            Assert.That(prepared.Parts.Select(part => part.Kind), Is.EqualTo(new[] { SystemPromptPartKind.BASE_PROMPT }));
            Assert.That(thread.SelectedProfile, Is.EqualTo(Profile.NO_PROFILE.Id));
            Assert.That(thread.SelectedToolIds, Is.EquivalentTo(selectedToolIds));
            Assert.That(thread.RuntimeSelectedToolIds, Is.EquivalentTo(runnableToolIds));
            Assert.That(thread.RuntimeToolsAreAssistantManaged, Is.True, "A batch takes its tools from its policy or its own field, never from the tool selection in the footer.");
        }
    }

    [Test]
    public void EveryFileOfABatchGetsAThreadOfItsOwn()
    {
        string[] selectedToolIds = ["web_search"];
        var first = AssistantThreads.ForBatchFile(ASSISTANT_PROMPT, PROVIDER_ID, "Batch Processing", selectedToolIds, selectedToolIds);
        var second = AssistantThreads.ForBatchFile(ASSISTANT_PROMPT, PROVIDER_ID, "Batch Processing", selectedToolIds, selectedToolIds);

        first.RuntimeSelectedToolIds.Clear();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.ChatId, Is.Not.EqualTo(second.ChatId));
            Assert.That(second.RuntimeSelectedToolIds, Is.EquivalentTo(selectedToolIds), "The threads must not share their tool sets.");
            Assert.That(first.SelectedToolIds, Is.Not.SameAs(second.SelectedToolIds));
        }
    }

    private static SettingsManager Settings(RustService rustService)
    {
        var settings = new SettingsManager(NullLogger<SettingsManager>.Instance, rustService);
        settings.ConfigurationData.Profiles.Add(new Profile
        {
            Num = 1,
            Id = PROFILE_ID,
            Name = "Developer",
            NeedToKnow = "I write C# for a living.",
            Actions = "Answer briefly.",
        });

        return settings;
    }
}