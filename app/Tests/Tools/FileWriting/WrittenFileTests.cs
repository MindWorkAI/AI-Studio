using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Tools;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks what an answer keeps of the files the AI wrote while it answered.
/// </summary>
[TestFixture]
public sealed class WrittenFileTests
{
    [Test]
    public void AFileWrittenSeveralTimesIsListedOnceAsItWasLeft()
    {
        ToolInvocationTrace[] invocations =
        [
            new() { Order = 3, WrittenFiles = [File("/home/user/Notiz.md", 30)] },
            new() { Order = 1, WrittenFiles = [File("/home/user/Notiz.md", 10)] },
            new() { Order = 2, WrittenFiles = [File("/home/user/Übersicht 日本.md", 20)] },
            new() { Order = 4 },
        ];

        var files = invocations.CollectWrittenFiles();

        Assert.That(files.Select(file => (file.Path, file.SizeBytes)), Is.EqualTo(new[] { ("/home/user/Notiz.md", 30L), ("/home/user/Übersicht 日本.md", 20L) }));
    }

    [Test]
    public void AStoredChatBringsTheFilesBack()
    {
        var file = File("/home/user/Übersicht 日本.md", 20);
        var json = JsonSerializer.Serialize(ChatWith(file), WorkspaceBehaviour.JSON_OPTIONS);

        Assert.That(InvocationOf(JsonSerializer.Deserialize<ChatThread>(json, WorkspaceBehaviour.JSON_OPTIONS)!).WrittenFiles, Is.EqualTo(new[] { file }));
    }

    [Test]
    public void AChatFromAFormerVersionHasNoFiles()
    {
        var json = JsonSerializer.SerializeToNode(ChatWith(File("/home/user/Notiz.md", 20)), WorkspaceBehaviour.JSON_OPTIONS)!;
        var wasRemoved = json["blocks"]![0]!["content"]!["tool_invocations"]![0]!.AsObject().Remove("written_files");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(wasRemoved, Is.True);
            Assert.That(InvocationOf(json.Deserialize<ChatThread>(WorkspaceBehaviour.JSON_OPTIONS)!).WrittenFiles, Is.Empty);
        }
    }

    [Test]
    public void ACopyOfAnAnswerKeepsTheFiles()
    {
        var file = File("/home/user/Notiz.md", 20);
        var original = new ContentText { Text = "Answer.", ToolInvocations = [new() { Order = 1, WrittenFiles = [file] }] };

        var copy = (ContentText)original.DeepClone();
        original.ToolInvocations[0].WrittenFiles.Clear();

        Assert.That(copy.ToolInvocations[0].WrittenFiles, Is.EqualTo(new[] { file }));
    }

    [TestCase("Start.bat", true)]
    [TestCase("start.PS1", true)]
    [TestCase("Übersicht 日本.command", true)]
    [TestCase("app.desktop", true)]
    [TestCase("Rechnung.pdf.url", true)]
    [TestCase("main.py", false)]
    [TestCase("index.js", false)]
    [TestCase("Notiz.md", false)]
    [TestCase("Makefile", false)]
    public void AFileWhichTheSystemRunsWhenOpenedIsKnown(string name, bool isLaunchable) => Assert.That(LaunchableFiles.IsLaunchable(name), Is.EqualTo(isLaunchable));

    private static WrittenFile File(string path, long sizeBytes) => new() { Path = path, SizeBytes = sizeBytes, LastWriteUtc = new(2026, 12, 24, 9, 30, 0, TimeSpan.Zero), IsByAIAlone = true };

    private static ChatThread ChatWith(WrittenFile file) => new()
    {
        Blocks =
        [
            new()
            {
                Role = ChatRole.AI,
                ContentType = ContentType.TEXT,
                Content = new ContentText { Text = "Answer.", ToolInvocations = [new() { Order = 1, ToolId = "write_file", WrittenFiles = [file] }] },
            },
        ],
    };

    private static ToolInvocationTrace InvocationOf(ChatThread chat) => ((ContentText)chat.Blocks.Single().Content!).ToolInvocations.Single();
}