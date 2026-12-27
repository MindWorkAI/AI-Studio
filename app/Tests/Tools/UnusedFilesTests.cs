using AIStudio.Tools;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that files which nobody used for a while go, and only those.
/// </summary>
[TestFixture]
public sealed class UnusedFilesTests
{
    private static readonly DateTimeOffset NOW = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private static readonly TimeSpan KEEP_FOR = TimeSpan.FromDays(30);

    private string folder = null!;

    [SetUp]
    public void CreateFolder() => this.folder = Directory.CreateTempSubdirectory("unused-files-").FullName;

    [TearDown]
    public void DeleteFolder() => Directory.Delete(this.folder, true);

    [Test]
    public void AFileGoesOnceNobodyUsedItForLongerThanItsTime()
    {
        var old = this.FileUsedAt("old.json", NOW - KEEP_FOR - TimeSpan.FromHours(1));
        var recent = this.FileUsedAt("recent.json", NOW - KEEP_FOR + TimeSpan.FromHours(1));

        var removed = UnusedFiles.Remove(this.folder, KEEP_FOR, NOW, NullLogger.Instance, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(removed, Is.EqualTo(1));
            Assert.That(File.Exists(old), Is.False);
            Assert.That(File.Exists(recent), Is.True);
        }
    }

    [Test]
    public void AUseLetsAFileStay()
    {
        var path = this.FileUsedAt("description.json", NOW - KEEP_FOR - TimeSpan.FromDays(1));

        UnusedFiles.MarkAsUsed(path, NOW, NullLogger.Instance);
        var removed = UnusedFiles.Remove(this.folder, KEEP_FOR, NOW + KEEP_FOR - TimeSpan.FromHours(1), NullLogger.Instance, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(removed, Is.Zero);
            Assert.That(File.Exists(path), Is.True);
        }
    }

    [Test]
    public void WhatACrashLeftBehindGoesAsWell()
    {
        var leftover = this.FileUsedAt($"description.json.{Guid.NewGuid():N}.tmp", NOW - KEEP_FOR - TimeSpan.FromDays(1));

        UnusedFiles.Remove(this.folder, KEEP_FOR, NOW, NullLogger.Instance, CancellationToken.None);

        Assert.That(File.Exists(leftover), Is.False);
    }

    [Test]
    public void AMissingFolderHoldsNothingToRemove() =>
        Assert.That(UnusedFiles.Remove(Path.Combine(this.folder, "missing"), KEEP_FOR, NOW, NullLogger.Instance, CancellationToken.None), Is.Zero);

    [Test]
    public void AFileWhichIsGoneMeanwhileFailsNothing() =>
        Assert.That(() => UnusedFiles.MarkAsUsed(Path.Combine(this.folder, "gone.json"), NOW, NullLogger.Instance), Throws.Nothing);

    private string FileUsedAt(string name, DateTimeOffset time)
    {
        var path = Path.Combine(this.folder, name);
        File.WriteAllText(path, "{}");
        File.SetLastWriteTimeUtc(path, time.UtcDateTime);
        return path;
    }
}