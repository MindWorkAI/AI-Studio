using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.AIOperations.DataSourceChoice;
using AIStudio.Chat;
using AIStudio.Components;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;

namespace AIStudio.Tests.Serialization;

/// <summary>
/// Checks what becomes of the parts of a chat whose type only a newer version of AI Studio knows.
/// </summary>
[TestFixture]
public sealed class UnknownTypesOfAChatTests
{
    private const string UNKNOWN_TYPE = "from_a_newer_version";

    /// <summary>
    /// A message is what a chat is about: opening the chat without one and storing it would delete that message
    /// for good, so such a chat does not load, see ChatFromNewerVersionTests.
    /// </summary>
    private static readonly Type[] TYPES_WITH_A_DECISION = [typeof(FileAttachment), typeof(IDataSource), typeof(IContent)];

    [Test]
    public void EveryTypeWithDerivedTypesHasADecision()
    {
        var types = ChatTypes.Collect().Where(type => WorkspaceBehaviour.JSON_OPTIONS.GetTypeInfo(type).PolymorphismOptions is not null);

        Assert.That(types, Is.EquivalentTo(TYPES_WITH_A_DECISION), "A chat got a type of which it stores derived ones. A type which only a newer version knows keeps the whole chat from loading, so decide what becomes of one, add a test here, and name the type above.");
    }

    [Test]
    public void AnAttachmentOfAnUnknownTypeIsAPlainFile()
    {
        var provenanceId = Guid.NewGuid();
        var attachment = new FileAttachmentImage("Größe.png", "/samples/Größe.png", 2048) { ProvenanceId = provenanceId };
        var chat = new ChatThread { Draft = new() { FileAttachments = [attachment, new(FileAttachmentType.DOCUMENT, "report.pdf", "/samples/report.pdf", 1024)] } };
        var json = JsonNode.Parse(JsonSerializer.Serialize(chat, WorkspaceBehaviour.JSON_OPTIONS))!;
        json["draft"]!["file_attachments"]![0]!["$type"] = UNKNOWN_TYPE;
        json["draft"]!["file_attachments"]![0]!["type"] = "HOLOGRAM";
        json["draft"]!["file_attachments"]![0]!["depth"] = 3;

        var loaded = JsonSerializer.Deserialize<ChatThread>(json.ToJsonString(), WorkspaceBehaviour.JSON_OPTIONS)!;
        var storedAgain = JsonSerializer.Deserialize<ChatThread>(JsonSerializer.Serialize(loaded, WorkspaceBehaviour.JSON_OPTIONS), WorkspaceBehaviour.JSON_OPTIONS)!;

        Assert.That(loaded.Draft.FileAttachments, Has.Count.EqualTo(2));
        var plainFile = loaded.Draft.FileAttachments.Single(file => file.FileName is "Größe.png");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plainFile.GetType(), Is.EqualTo(typeof(FileAttachment)));
            Assert.That(plainFile.FilePath, Is.EqualTo("/samples/Größe.png"));
            Assert.That(plainFile.FileSizeBytes, Is.EqualTo(2048));
            Assert.That(plainFile.ProvenanceId, Is.EqualTo(provenanceId));
            Assert.That(plainFile.IsForbidden, Is.True, "What this version does not know must not be sent.");
            Assert.That(storedAgain.Draft.FileAttachments, Is.EquivalentTo(loaded.Draft.FileAttachments));
        }
    }

    /// <summary>
    /// Chat templates carry attachments as well, and an unreadable one would cost all settings.
    /// </summary>
    [Test]
    public void AnAttachmentOfAnUnknownTypeInAChatTemplateIsAPlainFile()
    {
        var template = new ChatTemplate { FileAttachments = [new FileAttachmentImage("chart.png", "/samples/chart.png", 2048)] };
        var json = JsonNode.Parse(JsonSerializer.Serialize(template, SettingsManager.JSON_OPTIONS))!;
        json["FileAttachments"]![0]!["$type"] = UNKNOWN_TYPE;

        var loaded = JsonSerializer.Deserialize<ChatTemplate>(json.ToJsonString(), SettingsManager.JSON_OPTIONS)!;

        Assert.That(loaded.FileAttachments.Single().GetType(), Is.EqualTo(typeof(FileAttachment)));
    }

    /// <summary>
    /// The list shows what an AI operation selected last, and the next selection replaces it.
    /// </summary>
    [Test]
    public void ASelectedDataSourceOfAnUnknownTypeIsLeftOut()
    {
        var chat = new ChatThread { AISelectedDataSources = [Selected("handbook"), Selected("archive"), Selected("notes"), Selected("minutes")] };
        var json = JsonNode.Parse(JsonSerializer.Serialize(chat, WorkspaceBehaviour.JSON_OPTIONS))!;
        json["ai_selected_data_sources"]![0]!["data_source"]!["$type_discriminator"] = "FROM_A_NEWER_VERSION";
        json["ai_selected_data_sources"]![1]!["data_source"]!.AsObject().Remove("$type_discriminator");
        json["ai_selected_data_sources"]![3]!.AsObject().Remove("ai_decision");

        var loaded = JsonSerializer.Deserialize<ChatThread>(json.ToJsonString(), WorkspaceBehaviour.JSON_OPTIONS)!;

        Assert.That(loaded.AISelectedDataSources.Select(selected => selected.DataSource.Id), Is.EqualTo(new[] { "notes" }));
    }

    [Test]
    public void AnUnknownKindOfMessageIsRefused()
    {
        var chat = new ChatThread { Blocks = [new() { ContentType = ContentType.TEXT, Role = ChatRole.AI, Content = new ContentText { Text = "An answer." } }] };
        var json = JsonNode.Parse(JsonSerializer.Serialize(chat, WorkspaceBehaviour.JSON_OPTIONS))!;
        json["blocks"]![0]!["content"]!["$type"] = UNKNOWN_TYPE;

        Assert.That(() => JsonSerializer.Deserialize<ChatThread>(json.ToJsonString(), WorkspaceBehaviour.JSON_OPTIONS), Throws.InstanceOf<JsonException>(), "Read without the message, the chat would lose it for good once it is stored again.");
    }

    private static DataSourceAISelected Selected(string id) => new()
    {
        DataSource = new DataSourceLocalDirectory { Id = id, Name = id },
        AIDecision = new SelectedDataSource(id, "The question is about it.", 0.9f),
        Selected = true,
    };
}