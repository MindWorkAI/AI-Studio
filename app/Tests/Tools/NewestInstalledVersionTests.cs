using AIStudio.Settings;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks what AI Studio remembers about the versions installed on this computer.
/// </summary>
/// <remarks>
/// Every version of AI Studio on a computer reads and writes the same file, each with a process of its
/// own. A new object therefore stands for another start of AI Studio, or for another version.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class NewestInstalledVersionTests
{
    private const string OLDER_VERSION = "27.1.1";
    private const string NEWEST_VERSION = "27.2.1";
    private const string EVEN_NEWER_VERSION = "27.2.2";

    private string? previousDataDirectory;
    private string testDirectory = string.Empty;

    private string FilePath => Path.Combine(this.testDirectory, "newest-installed-version.txt");

    [SetUp]
    public void PrepareTestDirectory()
    {
        // The data directory is static state of the whole application, so this fixture does not run alongside others:
        this.previousDataDirectory = SettingsManager.DataDirectory;
        this.testDirectory = Path.Combine(Path.GetTempPath(), $"ai-studio-installed-version-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.testDirectory);
        SettingsManager.DataDirectory = this.testDirectory;
    }

    [TearDown]
    public void RemoveTestDirectory()
    {
        SettingsManager.DataDirectory = this.previousDataDirectory;
        Directory.Delete(this.testDirectory, true);
    }

    [Test]
    public async Task TheFileHoldsJustTheVersionNumber()
    {
        await Start(NEWEST_VERSION);

        Assert.That(await File.ReadAllBytesAsync(this.FilePath), Is.EqualTo("27.2.1"u8.ToArray()), "Versions released long ago read this file, so its name and its content must never change.");
    }

    [Test]
    public async Task AnOlderVersionDoesNotLowerWhatANewerOneWrote()
    {
        await Start(NEWEST_VERSION);
        await Start(OLDER_VERSION);

        Assert.That(await File.ReadAllTextAsync(this.FilePath), Is.EqualTo(NEWEST_VERSION));
    }

    [Test]
    public async Task ANewerVersionRaisesWhatAnOlderOneWrote()
    {
        await Start(OLDER_VERSION);
        await Start(NEWEST_VERSION);

        Assert.That(await File.ReadAllTextAsync(this.FilePath), Is.EqualTo(NEWEST_VERSION));
    }

    [TestCase("26.9.1", "26.10.1")]
    [TestCase("26.12.9", "27.1.1")]
    public async Task VersionsCompareAsNumbers(string olderVersion, string newerVersion)
    {
        await Start(olderVersion);
        await Start(newerVersion);

        Assert.That(await File.ReadAllTextAsync(this.FilePath), Is.EqualTo(newerVersion));
    }

    [Test]
    public async Task ADevelopmentBuildLeavesTheFileOfTheInstalledAppAlone()
    {
        await Create(InstallationKind.DEVELOPMENT).RememberStartAsync(NEWEST_VERSION);

        Assert.That(File.Exists(this.FilePath), Is.False, "A development build shares the data directory with the installed app, but nobody installed it.");
    }

    [Test]
    public async Task OnlyVersionsUpToTheNewestOneWereInstalled()
    {
        await Start(NEWEST_VERSION);
        var newestInstalledVersion = Create();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await newestInstalledVersion.WasThisOrNewerInstalledAsync(OLDER_VERSION), Is.True);
            Assert.That(await newestInstalledVersion.WasThisOrNewerInstalledAsync(NEWEST_VERSION), Is.True);
            Assert.That(await newestInstalledVersion.WasThisOrNewerInstalledAsync(EVEN_NEWER_VERSION), Is.False);
        }
    }

    [TestCase("")]
    [TestCase("newest")]
    [TestCase("27.3.1-beta.1")]
    public async Task ATextWhichIsNoVersionNumberChangesNothing(string version)
    {
        await Start(OLDER_VERSION);
        await Start(version);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(this.FilePath), Is.EqualTo(OLDER_VERSION));
            Assert.That(await Create().WasThisOrNewerInstalledAsync(version), Is.False);
        }
    }

    [Test]
    public async Task WithoutTheFileNothingIsKnown()
    {
        Assert.That(await Create().WasThisOrNewerInstalledAsync(OLDER_VERSION), Is.False);
    }

    [TestCase("")]
    [TestCase("not a version")]
    [TestCase("{ \"Version\": \"27.2.1\" }")]
    public async Task ADamagedFileCountsAsNothingKnownAndIsReplacedAtTheNextStart(string content)
    {
        await File.WriteAllTextAsync(this.FilePath, content);
        var wasInstalled = await Create().WasThisOrNewerInstalledAsync(OLDER_VERSION);
        await Start(OLDER_VERSION);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(wasInstalled, Is.False);
            Assert.That(await File.ReadAllTextAsync(this.FilePath), Is.EqualTo(OLDER_VERSION));
        }
    }

    [Test]
    public async Task ALineBreakAtTheEndOfTheFileDoesNotMatter()
    {
        await File.WriteAllTextAsync(this.FilePath, $"{NEWEST_VERSION}\r\n");

        Assert.That(await Create().WasThisOrNewerInstalledAsync(NEWEST_VERSION), Is.True);
    }

    [Test]
    public async Task AnUpdateIsKnownBeforeItsInstallationBegins()
    {
        await Start(OLDER_VERSION);
        await Create().RememberInstallationAsync(NEWEST_VERSION);

        Assert.That(await Create().WasThisOrNewerInstalledAsync(NEWEST_VERSION), Is.True, "The new version may never manage to start, so the installing one has to remember it.");
    }

    [Test]
    public async Task AnUpdateWhichWasNotInstalledIsForgotten()
    {
        await Start(OLDER_VERSION);
        var newestInstalledVersion = Create();
        await newestInstalledVersion.RememberInstallationAsync(NEWEST_VERSION);
        await newestInstalledVersion.ForgetInstallationAsync();

        Assert.That(await File.ReadAllTextAsync(this.FilePath), Is.EqualTo(OLDER_VERSION), "After a failed download, the next search has to install the update by itself.");
    }

    [Test]
    public async Task ForgettingAnUpdateKeepsWhatWasInstalledBefore()
    {
        await Start(NEWEST_VERSION);
        await Start(OLDER_VERSION);
        var newestInstalledVersion = Create();
        await newestInstalledVersion.RememberInstallationAsync(NEWEST_VERSION);
        await newestInstalledVersion.ForgetInstallationAsync();

        Assert.That(await File.ReadAllTextAsync(this.FilePath), Is.EqualTo(NEWEST_VERSION), "The user accepted the offer to install that version again, and only that failed.");
    }

    [Test]
    public async Task ForgettingAnUpdateWithoutAnythingKnownBeforeRemovesTheFile()
    {
        var newestInstalledVersion = Create();
        await newestInstalledVersion.RememberInstallationAsync(NEWEST_VERSION);
        await newestInstalledVersion.ForgetInstallationAsync();

        Assert.That(File.Exists(this.FilePath), Is.False);
    }

    [Test]
    public async Task TwoWindowsMayBeginTheSameInstallation()
    {
        await Start(OLDER_VERSION);
        var newestInstalledVersion = Create();
        await newestInstalledVersion.RememberInstallationAsync(NEWEST_VERSION);
        await newestInstalledVersion.RememberInstallationAsync(NEWEST_VERSION);
        await newestInstalledVersion.ForgetInstallationAsync();
        await newestInstalledVersion.ForgetInstallationAsync();

        Assert.That(await File.ReadAllTextAsync(this.FilePath), Is.EqualTo(OLDER_VERSION), "The second window must not take the version of the update for what was installed before.");
    }

    [Test]
    public async Task AFileWhichCannotBeWrittenDoesNotStopAIStudio()
    {
        // A directory of that name keeps the file from being written:
        Directory.CreateDirectory(this.FilePath);
        var newestInstalledVersion = Create();

        await newestInstalledVersion.RememberStartAsync(OLDER_VERSION);
        await newestInstalledVersion.RememberInstallationAsync(NEWEST_VERSION);
        await newestInstalledVersion.ForgetInstallationAsync();

        Assert.That(await newestInstalledVersion.WasThisOrNewerInstalledAsync(OLDER_VERSION), Is.False);
    }

    /// <summary>
    /// Plays the start of an installed version.
    /// </summary>
    private static Task Start(string version) => Create().RememberStartAsync(version);

    private static NewestInstalledVersion Create(InstallationKind installationKind = InstallationKind.USER) =>
        new(new RuntimeInfoResponse(string.Empty, string.Empty, LinuxPackageType.NOT_APPLICABLE, installationKind, null), NullLogger<NewestInstalledVersion>.Instance);
}