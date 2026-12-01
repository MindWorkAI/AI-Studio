using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools;

using SettingsProvider = AIStudio.Settings.Provider;

namespace AIStudio.Tests.Tools.DocumentTemplateFilling;

/// <summary>
/// Checks which model an export of a chat message offers the AI task which fills a document template.
/// </summary>
/// <remarks>
/// A user may write with one model and select another just to export. The chat stores a provider only when it sends a
/// message, so the export has to take the one selected right now.
/// </remarks>
[TestFixture]
public sealed class DocumentExportSourceTests
{
    private const string WRITING_PROVIDER_ID = "11111111-1111-1111-1111-111111111111";
    private const string SELECTED_PROVIDER_ID = "22222222-2222-2222-2222-222222222222";

    [Test]
    public void TheModelSelectedForTheExportFillsTheTemplate()
    {
        var chat = new ChatThread { Name = "A chat", SelectedProvider = WRITING_PROVIDER_ID };
        var selectedProvider = SettingsProvider.NONE with { Id = SELECTED_PROVIDER_ID, UsedLLMProvider = LLMProviders.MISTRAL };

        var source = DocumentExportSource.OfChat(chat, selectedProvider);

        Assert.That(source.ProviderId, Is.EqualTo(SELECTED_PROVIDER_ID));
    }

    [Test]
    public void WithoutASelectedModelTheChatOffersNone()
    {
        var chat = new ChatThread { Name = "A chat", SelectedProvider = WRITING_PROVIDER_ID };

        Assert.That(DocumentExportSource.OfChat(chat, SettingsProvider.NONE).ProviderId, Is.Null, "Then the AI task falls back to the app-wide default.");
    }

    [Test]
    public void TheSourceKeepsWhatTheChatDemands()
    {
        var chat = new ChatThread { Name = "A chat" };
        chat.RequireProviderConfidence(ConfidenceLevel.HIGH);

        var source = DocumentExportSource.OfChat(chat, SettingsProvider.NONE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(source.Name, Is.EqualTo("A chat"));
            Assert.That(source.Restrictions.ProviderConfidence, Is.EqualTo(ConfidenceLevel.HIGH));
        }
    }
}