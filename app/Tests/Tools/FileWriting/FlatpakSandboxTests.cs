using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Rust;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks that AI Studio recognizes the folders which a Flatpak only seems to have.
/// </summary>
/// <remarks>
/// A mistake here loses files without a word: the AI writes one, the user even opens it, and it is gone with the next
/// start of AI Studio.
/// </remarks>
[TestFixture]
public sealed class FlatpakSandboxTests
{
    /// <summary>
    /// A folder which every Linux keeps in memory, as the sandbox does with its stand-ins.
    /// </summary>
    private const string FOLDER_IN_MEMORY = "/dev/shm";

    /// <summary>
    /// What the sandbox of a Flatpak shows, once the right to write into the folder "AI Studio" was taken away.
    /// </summary>
    private static readonly string[] MOUNTS =
    [
        "500 400 0:60 / / rw,nosuid,nodev,relatime - tmpfs tmpfs rw,mode=755",
        "510 500 8:1 /home/tester /home/tester ro,nosuid,nodev,relatime master:1 - ext4 /dev/sda1 rw",
        @"511 510 8:1 /home/tester/Dokumente/AI\040Studio /home/tester/Dokumente/AI\040Studio rw,nosuid,nodev,relatime master:1 propagate_from:2 - ext4 /dev/sda1 rw",
        @"512 511 0:61 / /home/tester/Dokumente/AI\040Studio rw,nosuid,nodev,relatime - tmpfs tmpfs rw",
        @"513 510 0:62 / /home/tester/Ä\134ö\040日本 rw,relatime - btrfs /dev/sdb1 rw",
        "kaputt",
    ];

    [TestCase("/home/tester/Dokumente/AI Studio", "tmpfs", Description = "The last line hides the one before it.")]
    [TestCase("/home/tester/Dokumente/AI Studio/Berichte/2026", "tmpfs")]
    [TestCase("/home/tester/Dokumente/AI Studio 2", "ext4")]
    [TestCase("/home/tester/Dokumente", "ext4")]
    [TestCase(@"/home/tester/Ä\ö 日本/Notiz", "btrfs")]
    [TestCase("/home/other/AI Results", "tmpfs")]
    public void TheInnermostPlaceNamesTheFileSystem(string path, string expectedFileSystem)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FlatpakSandbox.FindFileSystem(MOUNTS, path), Is.EqualTo(expectedFileSystem));
            Assert.That(FlatpakSandbox.FindFileSystem([], path), Is.Null);
        }
    }

    [Test]
    public void AFolderInMemoryIsAStandIn()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Ignore("Only on Linux is there a sandbox, and a folder in memory to stand in for its stand-ins.");
            return;
        }

        var documents = Directory.CreateDirectory(Path.Combine(FOLDER_IN_MEMORY, $"ai-studio-flatpak-sandbox-{Guid.NewGuid():N}")).FullName;
        try
        {
            var writeFolder = Directory.CreateDirectory(Path.Combine(documents, "AI Studio")).FullName;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(FlatpakSandbox.IsStandIn(writeFolder), Is.True);
                Assert.That(FlatpakSandbox.IsStandIn(Path.Combine(writeFolder, "Berichte ä 日本", "2026")), Is.True, "The missing folders would be created there as well.");
                Assert.That(WriteFolder.FindDefault(LinuxPackageType.FLATPAK, documents).FullPath, Is.Null);
                Assert.That(WriteFolder.FindDefault(LinuxPackageType.APP_IMAGE, documents).FullPath, Is.EqualTo(writeFolder), "Outside of a sandbox, such a folder is what the user chose.");
            }
        }
        finally
        {
            Directory.Delete(documents, true);
        }
    }

    [Test]
    public void AFolderOnADriveIsNoStandIn()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FlatpakSandbox.IsStandIn(TestContext.CurrentContext.TestDirectory), Is.False);
            Assert.That(FlatpakSandbox.IsStandIn(Path.Combine(TestContext.CurrentContext.TestDirectory, "fehlt", "auch")), Is.False);
        }
    }
}