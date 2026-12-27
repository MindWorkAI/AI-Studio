using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Tests.Tools.FileSearch;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools;
using AIStudio.Tools.FileReading;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Rust;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks what Write File does with the files of the user: which calls it refuses, how firmly the user has to confirm the
/// others, and what the file holds afterward.
/// </summary>
/// <remarks>
/// The tests write below a temporary folder of their own and never into the folders of whoever runs them: they pass a
/// home folder and a write folder of their own.
/// </remarks>
[TestFixture]
public sealed class WriteFileToolTests
{
    private const string NAME = "Übersicht ä ß € ø ł ж 日本 한.md";
    private const string TEXT = "# Übersicht\n\n  Größe: 5 € 日本 😀\n";

    private string testRoot = string.Empty;
    private string home = string.Empty;
    private string projects = string.Empty;
    private ChatThread chat = null!;
    private KnownFileContents known = null!;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-write-file-{Guid.NewGuid():N}");
        this.home = Directory.CreateDirectory(Path.Combine(this.testRoot, "home")).FullName;
        Directory.CreateDirectory(Path.Combine(this.home, "Documents"));
        this.projects = Directory.CreateDirectory(Path.Combine(this.testRoot, "Projekte")).FullName;
        this.chat = new ChatThread { Folders = [ChatFolders.ReadAndWrite(this.projects)] };
        this.known = new KnownFileContents();
    }

    [TearDown]
    public void DeleteTestRoot()
    {
        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public async Task ANewFileHoldsExactlyWhatTheModelWroteAndItsFoldersAreCreated()
    {
        var request = Request($"Projekte/Berichte/2026/{NAME}", TEXT);
        var plan = WriteFileTool.Plan(request, this.Access());

        var outcome = await this.WriteAsync(request, ToolApprovalRequirement.ALWAYS);

        var path = Path.Combine(this.projects, "Berichte", "2026", NAME);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan, Is.EqualTo(new FileWritePlan(plan.Target, FileWriteAction.CREATE, 0, true, true, ToolApprovalRequirement.ALWAYS)));
            Assert.That(await File.ReadAllBytesAsync(path), Is.EqualTo(Encoding.UTF8.GetBytes(TEXT)), "UTF-8 without a byte order mark, with every space and line break of the model.");
            Assert.That(Directory.GetFileSystemEntries(Path.GetDirectoryName(path)!), Has.Length.EqualTo(1), "No temporary file stays behind.");
            Assert.That(outcome.File.Path, Is.EqualTo(path));
            Assert.That(outcome.File.SizeBytes, Is.EqualTo(Encoding.UTF8.GetByteCount(TEXT)));
            Assert.That(outcome.File.LastWriteUtc.UtcDateTime, Is.EqualTo(File.GetLastWriteTimeUtc(path)));
            Assert.That(outcome.File.IsByAIAlone, Is.True);
        }
    }

    [Test]
    public async Task TheModelLearnsThePathTheActionAndTheSizeButNeverAFullPath()
    {
        var outcome = await this.WriteAsync(Request($"Projekte/{NAME}", TEXT), ToolApprovalRequirement.ALWAYS);

        var result = FileWritingToolCalls.DescribeResult(outcome);

        Assert.That(JsonNode.DeepEquals(result, new JsonObject { ["path"] = $"Projekte/{NAME}", ["action"] = "created", ["bytes"] = Encoding.UTF8.GetByteCount(TEXT) }), Is.True, result.ToJsonString());
    }

    [Test]
    public async Task TheAIKnowsWhatItWroteAndNothingItOnlyAddedTo()
    {
        this.CreateFile("Vom Nutzer.md", "Vom Nutzer.");

        this.known.AddFinishedCall((await this.WriteAsync(Request("Projekte/Neu.md", "Eins."), ToolApprovalRequirement.ALWAYS)).KnownContents);
        var created = this.KnowledgeOf("Neu.md");
        this.known.AddFinishedCall((await this.WriteAsync(Request("Projekte/Neu.md", "Zwei.", FileWriteMode.APPEND), ToolApprovalRequirement.EVERY_CALL)).KnownContents);
        this.known.AddFinishedCall((await this.WriteAsync(Request("Projekte/Vom Nutzer.md", "Zwei.", FileWriteMode.APPEND), ToolApprovalRequirement.EVERY_CALL)).KnownContents);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(created, Is.EqualTo(FileContentKnowledge.WHOLE));
            Assert.That(this.KnowledgeOf("Neu.md"), Is.EqualTo(FileContentKnowledge.WHOLE), "The first text and the second one are from the AI.");
            Assert.That(this.KnowledgeOf("Vom Nutzer.md"), Is.EqualTo(FileContentKnowledge.NONE), "The AI never saw what stood in the file before.");
        }
    }

    [Test]
    public async Task TheWriteFolderIsCreatedWithTheFirstFile()
    {
        await this.WriteAsync(Request("~/Documents/AI Studio/Notiz.txt", TEXT), ToolApprovalRequirement.ALWAYS);

        Assert.That(File.Exists(Path.Combine(this.home, "Documents", "AI Studio", "Notiz.txt")), Is.True);
    }

    [Test]
    public async Task AnExistingFileIsRefusedByDefaultWithAFreeNameNextToIt()
    {
        this.CreateFile("Bericht.md", "alt");
        this.CreateFile("Bericht (2).md", "alt");

        var refusal = await this.AssertRefusedAsync(Request("Projekte/Bericht.md", TEXT), ToolApprovalRequirement.EVERY_CALL, FileWritingErrorCodes.EXISTS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.Contain("'Projekte/Bericht (3).md'"));
            Assert.That(this.ReadFile("Bericht.md"), Is.EqualTo("alt"));
        }
    }

    [Test]
    public async Task OverwritingHasToBeConfirmedByItself()
    {
        this.CreateFile("Bericht.md", "Der alte Text.");
        this.ReadByAI("Bericht.md");
        var request = Request("Projekte/Bericht.md", TEXT, FileWriteMode.OVERWRITE);
        var plan = WriteFileTool.Plan(request, this.Access());

        await this.AssertRefusedAsync(request, ToolApprovalRequirement.ALWAYS, FileWritingErrorCodes.NOT_CONFIRMED);
        var unchanged = this.ReadFile("Bericht.md");
        var outcome = await this.WriteAsync(request, ToolApprovalRequirement.EVERY_CALL);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Requirement, Is.EqualTo(ToolApprovalRequirement.EVERY_CALL), "An allowance for the whole chat never covers it.");
            Assert.That(plan.PreviousBytes, Is.EqualTo("Der alte Text.".Length));
            Assert.That(unchanged, Is.EqualTo("Der alte Text."));
            Assert.That(this.ReadFile("Bericht.md"), Is.EqualTo(TEXT));
            Assert.That(outcome.Plan.Action, Is.EqualTo(FileWriteAction.OVERWRITE));
        }
    }

    /// <remarks>
    /// The AI writes a file anew from what it remembers, so whatever the user changed in it meanwhile would be lost.
    /// </remarks>
    [Test]
    public async Task OnlyAFileTheAIReadAsItIsNowIsOverwritten()
    {
        this.CreateFile("Bericht.md", "Vom Nutzer.");
        var request = Request("Projekte/Bericht.md", TEXT, FileWriteMode.OVERWRITE);

        var unread = await this.AssertRefusedAsync(request, ToolApprovalRequirement.EVERY_CALL, FileWritingErrorCodes.NOT_READ);
        Assert.That(() => this.Describe(request), Throws.TypeOf<ToolExecutionBlockedException>().With.Message.EqualTo(unread), "The user is not asked about a call which never runs.");

        this.ReadByAI("Bericht.md");
        var plan = WriteFileTool.Plan(request, this.Access());
        this.CreateFile("Bericht.md", "Danach vom Nutzer geändert.");
        await this.AssertRefusedAsync(request, plan.Requirement, FileWritingErrorCodes.NOT_READ);
        var changed = this.ReadFile("Bericht.md");

        this.ReadByAI("Bericht.md");
        await this.WriteAsync(request, ToolApprovalRequirement.EVERY_CALL);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unread, Is.EqualTo("The AI has not read the file 'Projekte/Bericht.md' as it is now, so AI Studio did not overwrite it. Otherwise, changes to the file could get lost."));
            Assert.That(changed, Is.EqualTo("Danach vom Nutzer geändert."), "The user saved the file while the confirmation was open.");
            Assert.That(this.ReadFile("Bericht.md"), Is.EqualTo(TEXT));
        }
    }

    [Test]
    public async Task TheAIReadsItsOwnFileAgainInALaterAnswer()
    {
        var written = await this.WriteAsync(Request("Projekte/Bericht.md", "Erster Entwurf."), ToolApprovalRequirement.ALWAYS);
        this.Remember(written);
        this.known.AddFinishedCall(written.KnownContents);

        var rewritten = await this.WriteAsync(Request("Projekte/Bericht.md", TEXT, FileWriteMode.OVERWRITE), ToolApprovalRequirement.EVERY_CALL);
        this.Remember(rewritten);
        this.known = new KnownFileContents();

        await this.AssertRefusedAsync(Request("Projekte/Bericht.md", "Ein dritter Text.", FileWriteMode.OVERWRITE), ToolApprovalRequirement.EVERY_CALL, FileWritingErrorCodes.NOT_READ);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rewritten.Plan.Action, Is.EqualTo(FileWriteAction.OVERWRITE), "Within one answer, the AI knows what it wrote.");
            Assert.That(this.ReadFile("Bericht.md"), Is.EqualTo(TEXT), "The content of the file does not go along with the next message, so the AI would write it from its imagination.");
        }
    }

    [Test]
    public void WhoeverReplacesAFileReadOnlyInPartLearnsSo()
    {
        const string WARNING = "The AI has read only a part of the file, so it does not know everything that gets lost.";
        this.CreateFile("Lang.md", TEXT);
        this.CreateFile("Kurz.md", TEXT);
        this.ReadByAI("Lang.md", new KnownFilePart(FilePosition.START, new FilePosition(0, 2, 0)));
        this.ReadByAI("Kurz.md");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Describe(Request("Projekte/Lang.md", "Neu.", FileWriteMode.OVERWRITE)), Does.Contain($"{WARNING} Its previous content cannot be restored."), "A long file may never fit into the context window as a whole, so the user decides.");
            Assert.That(this.Describe(Request("Projekte/Kurz.md", "Neu.", FileWriteMode.OVERWRITE)), Does.Not.Contain(WARNING));
        }
    }

    [Test]
    public async Task AnEmptyFileHoldsNothingToReadFirst()
    {
        this.CreateFile("Leer.md", string.Empty);

        await this.WriteAsync(Request("Projekte/Leer.md", TEXT, FileWriteMode.OVERWRITE), ToolApprovalRequirement.EVERY_CALL);

        Assert.That(this.ReadFile("Leer.md"), Is.EqualTo(TEXT));
    }

    [Test]
    public async Task AFileWhichAppearsAfterTheConfirmationIsNotOverwritten()
    {
        var request = Request("Projekte/Bericht.md", TEXT, FileWriteMode.OVERWRITE);
        var confirmed = WriteFileTool.Plan(request, this.Access()).Requirement;
        this.CreateFile("Bericht.md", "Inzwischen vom Nutzer gespeichert.");

        await this.AssertRefusedAsync(request, confirmed, FileWritingErrorCodes.NOT_READ);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(confirmed, Is.EqualTo(ToolApprovalRequirement.ALWAYS), "The user confirmed a new file.");
            Assert.That(this.ReadFile("Bericht.md"), Is.EqualTo("Inzwischen vom Nutzer gespeichert."));
        }
    }

    [Test]
    public async Task AFileWhichAppearsWhileTheCallWritesStaysAsItIs()
    {
        var access = this.Access();
        var target = access.ResolveTarget("Projekte/Bericht.md");

        var refusal = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await FileWriter.WriteAsync(access, target, FileWriteMode.REFUSE, ToolApprovalRequirement.ALWAYS, 3, async (_, stream, token) =>
        {
            await stream.WriteAsync("neu"u8.ToArray(), token);
            this.CreateFile("Bericht.md", "Inzwischen vom Nutzer gespeichert.");
        }, NullLogger.Instance, CancellationToken.None));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal!.ErrorCode, Is.EqualTo(FileWritingErrorCodes.NOT_CONFIRMED));
            Assert.That(this.ReadFile("Bericht.md"), Is.EqualTo("Inzwischen vom Nutzer gespeichert."));
            Assert.That(Directory.GetFileSystemEntries(this.projects), Has.Length.EqualTo(1));
        }
    }

    [Test]
    public async Task AddingToAFileTheAIWroteInThisChatNeedsNoConfirmationOfItsOwn()
    {
        var first = await this.WriteAsync(Request("Projekte/Lang.md", "Teil 1\n"), ToolApprovalRequirement.ALWAYS);
        this.Remember(first);
        var request = Request("Projekte/Lang.md", "Teil 2\n", FileWriteMode.APPEND);
        var plan = WriteFileTool.Plan(request, this.Access());

        var second = await this.WriteAsync(request, ToolApprovalRequirement.ALWAYS);
        this.Remember(second);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Requirement, Is.EqualTo(ToolApprovalRequirement.ALWAYS));
            Assert.That(this.ReadFile("Lang.md"), Is.EqualTo("Teil 1\nTeil 2\n"));
            Assert.That(second.File.IsByAIAlone, Is.True);
            Assert.That(WriteFileTool.Plan(request, this.Access()).Requirement, Is.EqualTo(ToolApprovalRequirement.ALWAYS), "The third part follows the second one as the second followed the first.");
        }
    }

    [Test]
    public async Task OnceTheUserChangedAFileOfTheAIAddingToItHasToBeConfirmedByItself()
    {
        this.Remember(await this.WriteAsync(Request("Projekte/Lang.md", "Teil 1\n"), ToolApprovalRequirement.ALWAYS));
        this.CreateFile("Lang.md", "Teil eins, vom Nutzer umgeschrieben\n");

        var plan = WriteFileTool.Plan(Request("Projekte/Lang.md", "Teil 2\n", FileWriteMode.APPEND), this.Access());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Requirement, Is.EqualTo(ToolApprovalRequirement.EVERY_CALL));
            Assert.That(plan.IsByAIAlone, Is.False);
        }
    }

    [Test]
    public async Task AFileOfTheUserStaysOneAfterTheAIAddedToIt()
    {
        this.CreateFile("Notizen.md", "Vom Nutzer\n");
        var request = Request("Projekte/Notizen.md", "Von der KI\n", FileWriteMode.APPEND);
        await this.AssertRefusedAsync(request, ToolApprovalRequirement.ALWAYS, FileWritingErrorCodes.NOT_CONFIRMED);

        this.Remember(await this.WriteAsync(request, ToolApprovalRequirement.EVERY_CALL));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.ReadFile("Notizen.md"), Is.EqualTo("Vom Nutzer\nVon der KI\n"));
            Assert.That(WriteFileTool.Plan(request, this.Access()).Requirement, Is.EqualTo(ToolApprovalRequirement.EVERY_CALL));
        }
    }

    [Test]
    public async Task AppendingToAFileWhichDoesNotExistCreatesIt()
    {
        var outcome = await this.WriteAsync(Request("Projekte/Neu.md", TEXT, FileWriteMode.APPEND), ToolApprovalRequirement.ALWAYS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcome.Plan.Action, Is.EqualTo(FileWriteAction.CREATE));
            Assert.That(this.ReadFile("Neu.md"), Is.EqualTo(TEXT));
        }
    }

    [Test]
    public async Task NothingIsAddedToAFileInAnotherEncoding()
    {
        byte[][] contents =
        [
            [0x47, 0x72, 0xF6, 0xDF, 0x65], // "Größe" in Windows-1252
            [..Encoding.Unicode.GetPreamble(), ..Encoding.Unicode.GetBytes("Größe")],
            [0x61, 0x00, 0x62],
            [0x61, 0xE6, 0x97], // ends in the middle of a character
        ];

        using (Assert.EnterMultipleScope())
        {
            foreach (var content in contents)
            {
                var path = Path.Combine(this.projects, "Fremd.txt");
                File.WriteAllBytes(path, content);

                await this.AssertRefusedAsync(Request("Projekte/Fremd.txt", TEXT, FileWriteMode.APPEND), ToolApprovalRequirement.EVERY_CALL, FileWritingErrorCodes.NOT_TEXT);
                Assert.That(File.ReadAllBytes(path), Is.EqualTo(content));
            }
        }
    }

    [Test]
    public async Task ALongTextIsCopiedWithEveryCharacterAtTheEdgeOfABuffer()
    {
        // Every character takes three bytes, so the buffers end within one:
        var existing = new string('日', 50_000);
        this.CreateFile("Lang.txt", existing);

        await this.WriteAsync(Request("Projekte/Lang.txt", "本", FileWriteMode.APPEND), ToolApprovalRequirement.EVERY_CALL);

        Assert.That(this.ReadFile("Lang.txt"), Is.EqualTo(existing + "本"));
    }

    [Test]
    public async Task ATableIsReadableByASpreadsheetAndComputesNothing()
    {
        await this.WriteAsync(Request("Projekte/Umsätze.csv", "Name;Wert\n=1+1;5\n"), ToolApprovalRequirement.ALWAYS);
        await this.WriteAsync(Request("Projekte/Umsätze.csv", "+cmd;6\n", FileWriteMode.APPEND), ToolApprovalRequirement.EVERY_CALL);

        var bytes = await File.ReadAllBytesAsync(Path.Combine(this.projects, "Umsätze.csv"));

        Assert.That(bytes, Is.EqualTo((byte[])[..Encoding.UTF8.GetPreamble(), .."Name;Wert\n'=1+1;5\n'+cmd;6\n"u8]), "One byte order mark, at the beginning, and a guard before each formula.");
    }

    [Test]
    public async Task ABatchFileGetsTheLineEndingsOfWindows()
    {
        await this.WriteAsync(Request("Projekte/Start.bat", "@echo off\ngoto ende\r\n:ende\n"), ToolApprovalRequirement.EVERY_CALL);

        Assert.That(this.ReadFile("Start.bat"), Is.EqualTo("@echo off\r\ngoto ende\r\n:ende\r\n"));
    }

    [Test]
    public void AFileWhichTheSystemRunsHasToBeConfirmedByItself()
    {
        var request = Request("Projekte/Start.command", "echo Hallo");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(WriteFileTool.Plan(request, this.Access()).Requirement, Is.EqualTo(ToolApprovalRequirement.EVERY_CALL));
            Assert.That(this.Describe(request), Does.Contain("The system does not show a file of this type but runs it"));
        }
    }

    [Test]
    public async Task AFileOfTheAIWhichTheSystemRunsHasToBeConfirmedByItselfForEveryPart()
    {
        this.Remember(await this.WriteAsync(Request("Projekte/Start.command", "echo Hallo\n"), ToolApprovalRequirement.EVERY_CALL));

        Assert.That(WriteFileTool.Plan(Request("Projekte/Start.command", "echo Welt\n", FileWriteMode.APPEND), this.Access()).Requirement, Is.EqualTo(ToolApprovalRequirement.EVERY_CALL));
    }

    [Test]
    public async Task ANewFileIsNeverExecutableAndAnOverwrittenOneKeepsItsRights()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("On Windows, a file takes its rights from its folder.");
            return;
        }

        const UnixFileMode EXECUTE = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        const UnixFileMode PRIVATE = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        this.CreateFile("Geheim.md", "alt");
        File.SetUnixFileMode(Path.Combine(this.projects, "Geheim.md"), PRIVATE);
        this.ReadByAI("Geheim.md");

        await this.WriteAsync(Request("Projekte/skript.sh", "echo Hallo"), ToolApprovalRequirement.EVERY_CALL);
        await this.WriteAsync(Request("Projekte/Geheim.md", TEXT, FileWriteMode.OVERWRITE), ToolApprovalRequirement.EVERY_CALL);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.GetUnixFileMode(Path.Combine(this.projects, "skript.sh")) & EXECUTE, Is.EqualTo(UnixFileMode.None));
            Assert.That(File.GetUnixFileMode(Path.Combine(this.projects, "Geheim.md")), Is.EqualTo(PRIVATE), "Otherwise, others could read a file which only the user could read before.");
        }
    }

    [TestCase("Bericht.docx")]
    [TestCase("Bericht.PDF")]
    [TestCase("Bild.png")]
    [TestCase("Archiv.zip")]
    [TestCase("Programm.exe")]
    public async Task AFileWhichHoldsNoTextIsRefused(string name)
    {
        await this.AssertRefusedAsync(Request($"Projekte/{name}", TEXT), ToolApprovalRequirement.EVERY_CALL, FileWritingErrorCodes.UNSUPPORTED_FORMAT);

        Assert.That(Directory.GetFileSystemEntries(this.projects), Is.Empty);
    }

    [TestCase("Unbekannt/Notiz.md")]
    [TestCase("~/Notiz.md", Description = "The home folder is only read.")]
    [TestCase("Projekte/../Notiz.md")]
    [TestCase("Projekte/.versteckt.md")]
    [TestCase("Projekte/CON.txt")]
    [TestCase("Projekte")]
    [TestCase("/etc/hosts")]
    public async Task APathOutOfReachIsRefusedWithoutAFullPath(string path)
    {
        var refusal = await this.AssertRefusedAsync(Request(path, TEXT), ToolApprovalRequirement.EVERY_CALL, FileWritingErrorCodes.PATH_NOT_ALLOWED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.Contain(path));
            Assert.That(refusal, Does.Not.Contain(this.testRoot), "The model never learns a full path.");
        }
    }

    [Test]
    public void AFileOverTheLimitIsRefused()
    {
        var access = this.Access(new() { [FileWritingSettings.MAX_FILE_MEGABYTES_SETTING] = "1" });
        this.CreateFile("Fast voll.txt", new string('a', 1024 * 1024 - 1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => WriteFileTool.Plan(Request("Projekte/Groß.txt", new string('a', 1024 * 1024 + 1)), access), Throws.TypeOf<ToolExecutionBlockedException>().With.Property(nameof(ToolExecutionBlockedException.ErrorCode)).EqualTo(FileWritingErrorCodes.TOO_LARGE));
            Assert.That(() => WriteFileTool.Plan(Request("Projekte/Fast voll.txt", "ab", FileWriteMode.APPEND), access), Throws.TypeOf<ToolExecutionBlockedException>().With.Property(nameof(ToolExecutionBlockedException.ErrorCode)).EqualTo(FileWritingErrorCodes.TOO_LARGE), "Adding again and again gets around no limit.");
            Assert.That(() => WriteFileTool.Plan(Request("Projekte/Fast voll.txt", "a", FileWriteMode.APPEND), access), Throws.Nothing);
        }
    }

    [Test]
    public async Task WorkWithABudgetWritesOnlyIntoItsFoldersAndNoMoreThanItMay()
    {
        var target = Directory.CreateDirectory(Path.Combine(this.testRoot, "Auftrag")).FullName;
        this.chat.RuntimeFileWriteScope = new([target], maxFiles: 2, maxBytes: 10);

        await this.AssertRefusedAsync(Request("Projekte/Notiz.md", "a"), ToolApprovalRequirement.ALWAYS, FileWritingErrorCodes.PATH_NOT_ALLOWED);
        await this.AssertRefusedAsync(Request("Auftrag/Groß.md", "12345678901"), ToolApprovalRequirement.ALWAYS, FileWritingErrorCodes.BUDGET_EXCEEDED);
        await this.WriteAsync(Request("Auftrag/1.md", "12345"), ToolApprovalRequirement.ALWAYS);
        await this.AssertRefusedAsync(Request("Auftrag/1.md", "x"), ToolApprovalRequirement.ALWAYS, FileWritingErrorCodes.EXISTS);
        await this.WriteAsync(Request("Auftrag/2.md", "12345"), ToolApprovalRequirement.ALWAYS);
        await this.AssertRefusedAsync(Request("Auftrag/3.md", string.Empty), ToolApprovalRequirement.ALWAYS, FileWritingErrorCodes.BUDGET_EXCEEDED);

        Assert.That(Directory.GetFiles(target).Select(Path.GetFileName), Is.EquivalentTo(new[] { "1.md", "2.md" }));
    }

    [Test]
    public async Task AFailedCallGivesItsBudgetBack()
    {
        this.CreateFile("Fremd.txt", "a\0b");
        this.chat.RuntimeFileWriteScope = new([this.projects], maxFiles: 1, maxBytes: 10);

        await this.AssertRefusedAsync(Request("Projekte/Fremd.txt", "c", FileWriteMode.APPEND), ToolApprovalRequirement.EVERY_CALL, FileWritingErrorCodes.NOT_TEXT);

        Assert.That(this.chat.RuntimeFileWriteScope.RemainingBytes, Is.EqualTo(10));
    }

    [Test]
    public async Task OnlyOneCallWritesAFileAtATime()
    {
        var access = this.Access();
        var target = access.ResolveTarget("Projekte/Bericht.md");

        using (FileWriteLocks.TryAcquire(target.PhysicalPath))
            await this.AssertRefusedAsync(Request("Projekte/Bericht.md", TEXT), ToolApprovalRequirement.ALWAYS, FileWritingErrorCodes.BUSY);

        await this.WriteAsync(Request("Projekte/Bericht.md", TEXT), ToolApprovalRequirement.ALWAYS);

        Assert.That(this.ReadFile("Bericht.md"), Is.EqualTo(TEXT), "A refused call leaves no lock behind.");
    }

    [Test]
    public async Task AStoppedCallLeavesNothingBehind()
    {
        this.CreateFile("Alt.md", "alt");
        this.ReadByAI("Alt.md");
        using var cancellation = new CancellationTokenSource();
        var access = this.Access();

        var created = await StopAsync("Projekte/Neuer Ordner/Unterordner/Bericht.md", FileWriteMode.REFUSE);
        var overwritten = await StopAsync("Projekte/Alt.md", FileWriteMode.OVERWRITE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(created, Is.InstanceOf<OperationCanceledException>());
            Assert.That(overwritten, Is.InstanceOf<OperationCanceledException>());
            Assert.That(Directory.GetFileSystemEntries(this.projects).Select(Path.GetFileName), Is.EqualTo(new[] { "Alt.md" }), "Neither a half file nor the folders created for it.");
            Assert.That(this.ReadFile("Alt.md"), Is.EqualTo("alt"));
        }

        return;

        Task<Exception?> StopAsync(string path, FileWriteMode mode) => Assert.CatchAsync(async () => await FileWriter.WriteAsync(access, access.ResolveTarget(path), mode, ToolApprovalRequirement.EVERY_CALL, 5, async (_, stream, token) =>
        {
            await stream.WriteAsync("halb"u8.ToArray(), token);
            await cancellation.CancelAsync();
            token.ThrowIfCancellationRequested();
        }, NullLogger.Instance, cancellation.Token));
    }

    [Test]
    public async Task AWriteProtectedFileIsNotReplaced()
    {
        this.CreateFile("Geschützt.md", "alt");
        this.ReadByAI("Geschützt.md");
        var path = Path.Combine(this.projects, "Geschützt.md");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            await this.AssertRefusedAsync(Request("Projekte/Geschützt.md", TEXT, FileWriteMode.OVERWRITE), ToolApprovalRequirement.EVERY_CALL, FileWritingErrorCodes.NOT_WRITABLE);

            Assert.That(this.ReadFile("Geschützt.md"), Is.EqualTo("alt"));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [TestCase(LinuxPackageType.NOT_APPLICABLE, "may be write-protected")]
    [TestCase(LinuxPackageType.FLATPAK, "As a Flatpak, it may write only into the default folder for new files and into folders which were chosen through the folder dialog.")]
    public async Task AFolderTheSystemProtectsIsNamedByItsLabel(LinuxPackageType packageType, string expectedReason)
    {
        if (OperatingSystem.IsWindows() || Environment.UserName is "root")
        {
            Assert.Ignore("Only the rights of a folder on macOS and Linux keep AI Studio from writing, and never the administrator.");
            return;
        }

        File.SetUnixFileMode(this.projects, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var refusal = await this.AssertRefusedAsync(Request("Projekte/Unterordner/Bericht.md", TEXT), ToolApprovalRequirement.ALWAYS, FileWritingErrorCodes.NOT_WRITABLE, packageType);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(refusal, Does.Contain("'Projekte/Unterordner/Bericht.md'").And.Contain(expectedReason));
                Assert.That(refusal, Does.Not.Contain(this.testRoot));
            }
        }
        finally
        {
            File.SetUnixFileMode(this.projects, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Test]
    public async Task AFlatpakWritesNoFileWhichWouldBeGoneOnceItStops()
    {
        // The folder in memory which Linux offers, /dev/shm, lies in /dev, where the tools write nothing anyway. So this one only counts as such; FlatpakSandboxTests checks a real one:
        var standIn = Directory.CreateDirectory(Path.Combine(this.testRoot, "Ablage")).FullName;
        var physicalStandIn = PathTools.ResolveLinks(standIn);
        this.chat.Folders.Add(ChatFolders.ReadAndWrite(standIn));

        await this.AssertRefusedAsync(Request("Ablage/Unterordner/Bericht.md", TEXT), ToolApprovalRequirement.ALWAYS, FileWritingErrorCodes.NOT_WRITABLE, LinuxPackageType.FLATPAK, IsStandIn);
        Assert.That(Directory.GetFileSystemEntries(standIn), Is.Empty);

        await this.WriteAsync(Request("Projekte/Bericht.md", TEXT), ToolApprovalRequirement.ALWAYS, LinuxPackageType.FLATPAK, IsStandIn);
        Assert.That(this.ReadFile("Bericht.md"), Is.EqualTo(TEXT), "Every other folder takes the file.");

        await this.WriteAsync(Request("Ablage/Bericht.md", TEXT), ToolApprovalRequirement.ALWAYS, LinuxPackageType.APP_IMAGE, IsStandIn);
        Assert.That(File.Exists(Path.Combine(standIn, "Bericht.md")), Is.True, "Outside of a sandbox, such a folder is what the user chose.");
        return;

        bool IsStandIn(string folderPath) => folderPath.StartsWith(physicalStandIn, StringComparison.Ordinal);
    }

    [Test]
    public void TheUserReadsTheFullPathAndWhatWouldBeLost()
    {
        this.CreateFile("Alt.md", "alt");
        this.CreateFile("Notizen.md", "Vom Nutzer\n");
        this.ReadByAI("Alt.md");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Describe(Request("Projekte/Neu/Bericht.md", TEXT)), Does.StartWith($"The AI wants to create the file '[{Path.Combine(this.projects, "Neu", "Bericht.md")}]' with a size of [").And.Contain($"The folder '[{Path.Combine(this.projects, "Neu")}]' does not exist yet, so it will be created."));
            Assert.That(this.Describe(Request("Projekte/Alt.md", TEXT, FileWriteMode.OVERWRITE)), Does.StartWith($"The AI wants to overwrite the file '[{Path.Combine(this.projects, "Alt.md")}]'.").And.Contain("Its previous content cannot be restored."));
            Assert.That(this.Describe(Request("Projekte/Notizen.md", TEXT, FileWriteMode.APPEND)), Does.Contain("to the end of the file").And.Contain("which exists already"));
            Assert.That(() => this.Describe(Request("Projekte/Alt.md", TEXT)), Throws.TypeOf<ToolExecutionBlockedException>().With.Property(nameof(ToolExecutionBlockedException.ErrorCode)).EqualTo(FileWritingErrorCodes.EXISTS).And.Message.Contains("'Projekte/Alt (2).md'"), "The model learns a free name without anybody being asked.");
        }
    }

    [Test]
    public void APathThroughALinkSaysWhereTheFileReallyLies()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("On Windows, creating a link needs rights which a test run may lack.");
            return;
        }

        var archive = Directory.CreateDirectory(Path.Combine(this.projects, "Archiv")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(this.projects, "Aktuell"), archive);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.Describe(Request("Projekte/Aktuell/Bericht.md", TEXT)), Does.Contain("The path leads through a link, so the file really lies at '[").And.Contain(Path.Combine("Archiv", "Bericht.md")));
            Assert.That(this.Describe(Request("Projekte/Archiv/Bericht.md", TEXT)), Does.Not.Contain("link"), "A link above the folder the user chose is no news, e.g., /var on a Mac.");
        }
    }

    [Test]
    public void TheModelReadsWhichFoldersItMayWriteInto()
    {
        var function = new WriteFileTool(null!, null!, NullLogger<WriteFileTool>.Instance).GetDefinition().Function;

        var offered = FileWritingToolCalls.DescribeFolders(function, this.Access().Roots);
        this.chat.Folders.Clear();
        var withoutFolders = FileWritingToolCalls.DescribeFolders(function, new FileWritingAccess(FileWritingSettings.Read(new Dictionary<string, string>()), this.chat, this.home, null, LinuxPackageType.FLATPAK).Roots);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offered!.DescriptionForLLM, Does.StartWith(function.DescriptionForLLM).And.EndWith("- Projekte (chosen by the user for this chat)\n- ~/Documents/AI Studio (for files which belong into none of the other folders)"));
            Assert.That(offered.DescriptionForLLM, Does.Not.Contain(this.testRoot));
            Assert.That(withoutFolders, Is.Null, "The model should not learn about a tool which can only fail.");
        }
    }

    [Test]
    public async Task TheUserChoosesAnotherFolderOnTheConfirmation()
    {
        var other = Directory.CreateDirectory(Path.Combine(this.testRoot, "Laufwerk ø ş 한", "Ablage")).FullName;
        var arguments = Arguments(new() { ["path"] = "Projekte/Berichte/Bericht.md", ["content"] = TEXT, ["if_exists"] = "overwrite" });
        var adjustment = FileWritingToolCalls.OfferOtherFolder(arguments.GetRawText(), "Projekte/Berichte/Bericht.md", FileWriteMode.OVERWRITE, this.Access())!;

        var result = await adjustment.ApplyAsync(other);

        Assert.That(result.RefusalMessage, Is.Null);
        var changed = WriteFileTool.ReadRequest(DescribedToolCall.Arguments(result.ArgumentsJson!));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(adjustment.Folders, Is.EqualTo(new[] { this.projects }), "The dialog opens at the nearest folder which exists.");
            Assert.That(changed, Is.EqualTo(new WriteFileRequest("Ablage/Bericht.md", TEXT, FileWriteMode.OVERWRITE)));
            Assert.That(this.chat.Folders, Is.EqualTo(new[] { ChatFolders.ReadAndWrite(this.projects), ChatFolders.ReadAndWrite(other) }), "The folder shows in the tool selection, where the user can remove it again.");
            Assert.That(this.Access().ResolveTarget(changed.Path).FullPath, Is.EqualTo(Path.Combine(other, "Bericht.md")));
        }
    }

    [Test]
    public async Task AFolderForReadingOnlyTakesNoFileUntilTheUserChoosesItOnTheConfirmation()
    {
        var sources = Directory.CreateDirectory(Path.Combine(this.testRoot, "Quellen ä 日本")).FullName;
        this.chat.Folders.Add(ChatFolders.Read(sources));

        var refusal = await this.AssertRefusedAsync(Request("Quellen ä 日本/Bericht.md", TEXT), ToolApprovalRequirement.ALWAYS, FileWritingErrorCodes.PATH_NOT_ALLOWED);
        Assert.That(refusal, Does.Contain("which the AI may read, but not write into").And.Contain("'Projekte'"), "The model learns where its files may go.");
        Assert.That(Directory.GetFileSystemEntries(sources), Is.Empty);

        var adjustment = FileWritingToolCalls.OfferOtherFolder("""{"path":"Projekte/Bericht.md","content":"a"}""", "Projekte/Bericht.md", FileWriteMode.REFUSE, this.Access())!;
        var result = await adjustment.ApplyAsync(sources);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(JsonNode.Parse(result.ArgumentsJson!)!["path"]!.GetValue<string>(), Is.EqualTo("Quellen ä 日本/Bericht.md"));
            Assert.That(this.chat.Folders, Is.EqualTo(new[] { ChatFolders.ReadAndWrite(this.projects), ChatFolders.ReadAndWrite(sources) }), "The folder keeps its place in the list and is opened for writing.");
        }

        await this.WriteAsync(Request("Quellen ä 日本/Bericht.md", TEXT), ToolApprovalRequirement.ALWAYS);
        Assert.That(File.Exists(Path.Combine(sources, "Bericht.md")), Is.True);
    }

    [Test]
    public async Task AFolderForReadingOnlyStaysSoWhenTheFileCannotGoThere()
    {
        var sources = Directory.CreateDirectory(Path.Combine(this.testRoot, "Quellen")).FullName;
        await File.WriteAllTextAsync(Path.Combine(sources, "Bericht.md"), "Vom Nutzer");
        this.chat.Folders.Add(ChatFolders.Read(sources));
        var adjustment = FileWritingToolCalls.OfferOtherFolder("""{"path":"Projekte/Bericht.md","content":"a"}""", "Projekte/Bericht.md", FileWriteMode.REFUSE, this.Access())!;

        var result = await adjustment.ApplyAsync(sources);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.RefusalMessage, Is.Not.Null);
            Assert.That(this.chat.Folders, Is.EqualTo(new[] { ChatFolders.ReadAndWrite(this.projects), ChatFolders.Read(sources) }));
        }
    }

    [Test]
    public async Task AFolderInsideOfOneOfTheChatDoesNotJoinIt()
    {
        var subfolder = Directory.CreateDirectory(Path.Combine(this.projects, "Berichte", "2026")).FullName;
        var adjustment = FileWritingToolCalls.OfferOtherFolder("""{"path":"Projekte/Bericht.md","content":"a"}""", "Projekte/Bericht.md", FileWriteMode.REFUSE, this.Access())!;

        var result = await adjustment.ApplyAsync(subfolder);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(JsonNode.Parse(result.ArgumentsJson!)!["path"]!.GetValue<string>(), Is.EqualTo("Projekte/Berichte/2026/Bericht.md"));
            Assert.That(this.chat.Folders, Is.EqualTo(new[] { ChatFolders.ReadAndWrite(this.projects) }));
        }
    }

    [Test]
    public async Task AFolderOutOfReachIsRefusedOnTheConfirmation()
    {
        var finances = Directory.CreateDirectory(Path.Combine(this.testRoot, "Finanzen")).FullName;
        var access = this.Access(new() { ["exclusions"] = "*finanzen*/" });
        var adjustment = FileWritingToolCalls.OfferOtherFolder("""{"path":"Projekte/Bericht.md","content":"a"}""", "Projekte/Bericht.md", FileWriteMode.REFUSE, access)!;

        var excluded = await adjustment.ApplyAsync(finances);
        var missing = await adjustment.ApplyAsync(Path.Combine(this.testRoot, "Weg"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(excluded.RefusalMessage, Does.Contain("Finanzen"));
            Assert.That(missing.RefusalMessage, Does.Contain("Weg"));
            Assert.That(this.chat.Folders, Is.EqualTo(new[] { ChatFolders.ReadAndWrite(this.projects) }));
        }
    }

    [TestCase(FileWriteMode.REFUSE, false, "The folder '{0}' already contains a file named 'Bericht.md', and the AI did not ask to overwrite it.")]
    [TestCase(FileWriteMode.APPEND, false, null)]
    [TestCase(FileWriteMode.OVERWRITE, false, "The folder '{0}' already contains a file named 'Bericht.md'. The AI has not read that file, so it cannot overwrite it.")]
    [TestCase(FileWriteMode.OVERWRITE, true, null)]
    public async Task AFolderWhichHoldsAFileOfThisNameJoinsTheChatOnlyWhenTheCallMayChangeTheFile(FileWriteMode mode, bool wasRead, string? expectedRefusal)
    {
        var archive = Directory.CreateDirectory(Path.Combine(this.testRoot, "Archiv ä 日本")).FullName;
        await File.WriteAllTextAsync(Path.Combine(archive, "Bericht.md"), "Vom Nutzer");
        if (wasRead)
            this.known.AddReadFile(Path.Combine(archive, "Bericht.md"));

        var adjustment = FileWritingToolCalls.OfferOtherFolder("""{"path":"Projekte/Bericht.md","content":"a"}""", "Projekte/Bericht.md", mode, this.Access())!;

        var result = await adjustment.ApplyAsync(archive);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.RefusalMessage, Is.EqualTo(expectedRefusal is null ? null : string.Format(expectedRefusal, archive)));
            Assert.That(this.chat.Folders.Select(folder => folder.Path), Is.EqualTo(expectedRefusal is null ? [this.projects, archive] : new[] { this.projects }), "The AI must not reach a folder because of a change which never came about.");
        }
    }

    [Test]
    public void NoOtherFolderIsOfferedWhereItWouldNotHelp()
    {
        var forInvalidName = FileWritingToolCalls.OfferOtherFolder("""{"path":"Projekte/CON.txt","content":"a"}""", "Projekte/CON.txt", FileWriteMode.REFUSE, this.Access());
        var forUnknownFolder = FileWritingToolCalls.OfferOtherFolder("""{"path":"~/Bericht.md","content":"a"}""", "~/Bericht.md", FileWriteMode.REFUSE, this.Access());
        this.chat.RuntimeFileWriteScope = new([this.projects], 1, 10);
        var forWorkWithItsOwnFolders = FileWritingToolCalls.OfferOtherFolder("""{"path":"Projekte/a.txt","content":"a"}""", "Projekte/a.txt", FileWriteMode.REFUSE, this.Access());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forInvalidName, Is.Null);
            Assert.That(forUnknownFolder, Is.Null, "The model learns which folders there are and calls the tool again.");
            Assert.That(forWorkWithItsOwnFolders, Is.Null);
        }
    }

    [TestCase("""{"content":"a"}""", "Missing required argument 'path'")]
    [TestCase("""{"path":"Projekte/a.md"}""", "Missing required argument 'content'")]
    [TestCase("""{"path":"Projekte/a\nb.md","content":"a"}""", "'path' must not contain control characters")]
    [TestCase("""{"path":"Projekte/a.md","content":5}""", "'content' must be a string")]
    [TestCase("""{"path":"Projekte/a.md","content":"a\u0000b"}""", "NUL")]
    [TestCase("""{"path":"Projekte/a.md","content":"a","if_exists":"replace"}""", "'if_exists' must be one of")]
    [TestCase("""{"path":"Projekte/a.md","content":"","if_exists":"append"}""", "nothing to append")]
    public void ABrokenCallIsRefused(string json, string expectedReason) =>
        Assert.That(() => WriteFileTool.ReadRequest(DescribedToolCall.Arguments(json)), Throws.ArgumentException.With.Message.Contains(expectedReason));

    [Test]
    public async Task AnEmptyFileMayBeCreated()
    {
        await this.WriteAsync(WriteFileTool.ReadRequest(DescribedToolCall.Arguments("""{"path":"Projekte/leer.txt","content":""}""")), ToolApprovalRequirement.ALWAYS);

        Assert.That(new FileInfo(Path.Combine(this.projects, "leer.txt")).Length, Is.Zero);
    }

    private static WriteFileRequest Request(string path, string content, FileWriteMode mode = FileWriteMode.REFUSE) => new(path, content, mode);

    private static JsonElement Arguments(JsonObject arguments) => DescribedToolCall.Arguments(arguments.ToJsonString());

    /// <summary>
    /// Where the tools may write: into the folders of the chat, and into the folder "AI Studio" in the documents of the test home.
    /// </summary>
    private FileWritingAccess Access(Dictionary<string, string>? settingsValues = null, LinuxPackageType packageType = LinuxPackageType.NOT_APPLICABLE, Func<string, bool>? isStandIn = null) =>
        new(FileWritingSettings.Read(settingsValues ?? []), this.chat, this.home, Path.Combine(this.home, "Documents", "AI Studio"), packageType, isStandIn: isStandIn, knownContents: this.known);

    /// <summary>
    /// Lets the AI know a file as it is now, as if it had read it.
    /// </summary>
    private void ReadByAI(string name, KnownFilePart? part = null) => this.known.AddReadFile(Path.Combine(this.projects, name), part);

    private FileContentKnowledge KnowledgeOf(string name) => KnownFileContents.KnowledgeOf(this.known.FindParts(FileState.Read(Path.Combine(this.projects, name))!));

    private Task<FileWriteOutcome> WriteAsync(WriteFileRequest request, ToolApprovalRequirement confirmed, LinuxPackageType packageType = LinuxPackageType.NOT_APPLICABLE, Func<string, bool>? isStandIn = null) => WriteFileTool.WriteAsync(request, this.Access(packageType: packageType, isStandIn: isStandIn), confirmed, NullLogger.Instance, CancellationToken.None);

    private async Task<string> AssertRefusedAsync(WriteFileRequest request, ToolApprovalRequirement confirmed, string expectedCode, LinuxPackageType packageType = LinuxPackageType.NOT_APPLICABLE, Func<string, bool>? isStandIn = null)
    {
        var refusal = await Assert.ThrowsAsync<ToolExecutionBlockedException>(async () => await WriteFileTool.WriteAsync(request, this.Access(packageType: packageType, isStandIn: isStandIn), confirmed, NullLogger.Instance, CancellationToken.None));
        Assert.That(refusal!.ErrorCode, Is.EqualTo(expectedCode), refusal.Message);
        return refusal.Message;
    }

    private string Describe(WriteFileRequest request) => DescribedToolCall.Show(WriteFileTool.DescribeRequest(request, this.Access()));

    /// <summary>
    /// Puts a written file into an answer of the chat, as the loop does after each call.
    /// </summary>
    private void Remember(FileWriteOutcome outcome) => this.chat.Blocks.Add(new ContentBlock
    {
        Role = ChatRole.AI,
        ContentType = ContentType.TEXT,
        Content = new ContentText { ToolInvocations = [new ToolInvocationTrace { WrittenFiles = [outcome.File] }] },
    });

    private void CreateFile(string name, string content) => File.WriteAllText(Path.Combine(this.projects, name), content);

    private string ReadFile(string name) => File.ReadAllText(Path.Combine(this.projects, name));
}