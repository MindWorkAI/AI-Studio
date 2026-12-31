using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Tools;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Chat;

/// <summary>
/// Checks that a copied and a stored answer keep what their tool calls did.
/// </summary>
[TestFixture]
public sealed class ContentTextToolInvocationsTests
{
    /// <summary>
    /// Goes through all properties, so that a new one which the copy forgets fails here.
    /// </summary>
    [Test]
    public void ACopiedAnswerKeepsEverythingAboutItsToolCalls()
    {
        var invocation = new ToolInvocationTrace
        {
            Order = 2,
            ToolId = "write_file",
            ToolName = "Write File",
            ToolIcon = AppIcons.CREATE_FILES,
            ToolCallId = "call-1",
            Status = ToolInvocationTraceStatus.SUCCESS,
            WasExecuted = true,
            StatusMessage = "Fertig.",
            Approval = ToolApprovalDecision.RUN_ALWAYS_IN_THIS_CHAT,
            Arguments = new() { ["path"] = "Projekte/Größe 日本.md" },
            ArgumentsJson = """{"path":"Projekte/Größe 日本.md"}""",
            WrittenFiles = [new() { Path = "/home/user/Projekte/Größe 日本.md", SizeBytes = 5, IsByAIAlone = true }],
            MailboxChangeIds = [Guid.Parse("5b0f2c5e-8f0e-4c59-9b1a-6f6a3d1f7a10")],
            ComputedFormulas = 67,
            Result = "Größe",
            JsonResult = new JsonObject { ["bytes"] = 5 },
        };

        var copy = ((ContentText)new ContentText { ToolInvocations = [invocation] }.DeepClone()).ToolInvocations.Single();

        var unset = new ToolInvocationTrace();
        using (Assert.EnterMultipleScope())
        {
            foreach (var property in typeof(ToolInvocationTrace).GetProperties().Where(property => property.CanWrite))
            {
                var original = ComparableValue(property.GetValue(invocation));
                Assert.That(original, Is.Not.EqualTo(ComparableValue(property.GetValue(unset))), $"This test has to set {property.Name}, or it would not notice when the copy loses it.");
                Assert.That(ComparableValue(property.GetValue(copy)), Is.EqualTo(original), $"The copy lost {property.Name}.");
            }
        }
    }

    [Test]
    public void AStoredAnswerStillSaysHowManyFormulasAIStudioComputed()
    {
        var chat = new ChatThread
        {
            Blocks = [new() { Role = ChatRole.AI, ContentType = ContentType.TEXT, Content = new ContentText { Text = "Fertig.", ToolInvocations = [new() { Order = 1, ToolId = "create_table", ComputedFormulas = 67 }] } }],
        };

        var stored = JsonSerializer.Serialize(chat, WorkspaceBehaviour.JSON_OPTIONS);
        var loaded = JsonSerializer.Deserialize<ChatThread>(stored, WorkspaceBehaviour.JSON_OPTIONS)!;

        Assert.That(((ContentText)loaded.Blocks.Single().Content!).ToolInvocations.Single().ComputedFormulas, Is.EqualTo(67));
    }

    private static object? ComparableValue(object? value) => value is JsonNode node ? node.ToJsonString() : value;
}