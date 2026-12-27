using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Tools;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that the tools the user allowed for the rest of a chat stay allowed when the chat is stored and read again.
/// </summary>
/// <remarks>
/// The chat is read from the disk again whenever the user switches to another chat and back, or restarts AI Studio.
/// An allowance which got lost there would ask again for what the user allowed for the rest of the chat.
/// </remarks>
[TestFixture]
public sealed class ChatThreadToolAllowanceTests
{
    [Test]
    public void TheAllowanceForTheRestOfTheChatIsStoredWithIt()
    {
        var thread = new ChatThread { ChatId = Guid.NewGuid(), Name = "Market research" };
        thread.ApprovedToolCollectionIds.Add("web_search");
        thread.ApprovedToolIds.Add("find_files");

        var stored = JsonSerializer.Serialize(thread, WorkspaceBehaviour.JSON_OPTIONS);
        var loaded = JsonSerializer.Deserialize<ChatThread>(stored, WorkspaceBehaviour.JSON_OPTIONS)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.ApprovedToolCollectionIds, Is.EquivalentTo(new[] { "web_search" }));
            Assert.That(loaded.ApprovedToolIds, Is.EquivalentTo(new[] { "find_files" }), "A tool which asks in every mode is allowed by itself, and stays so.");
            Assert.That(stored, Does.Contain("\"approved_tool_collection_ids\""));
            Assert.That(stored, Does.Contain("\"approved_tool_ids\""));
        }
    }

    [Test]
    public void AChatStoredWithoutAnAllowanceHasNone()
    {
        const string STORED_BEFORE = """
                                     {
                                       "chat_id": "2f6d0c4e-8b1a-4e7d-9c3f-5a2b7e9d1c04",
                                       "name": "Market research",
                                       "blocks": []
                                     }
                                     """;

        var loaded = JsonSerializer.Deserialize<ChatThread>(STORED_BEFORE, WorkspaceBehaviour.JSON_OPTIONS)!;
        loaded.ApprovedToolCollectionIds.Add("web_search");
        loaded.ApprovedToolIds.Add("find_files");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.ApprovedToolCollectionIds, Is.EquivalentTo(new[] { "web_search" }), "A chat stored before the allowance was stored starts without one, and the user can still give one.");
            Assert.That(loaded.ApprovedToolIds, Is.EquivalentTo(new[] { "find_files" }), "The same holds for a tool allowed by itself.");
        }
    }
}