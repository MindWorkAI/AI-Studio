using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that reading a file stops soon after the file vanished, and looks at the disk seldom enough.
/// </summary>
[TestFixture]
public sealed class VanishedFileCheckTests
{
    private string filePath = string.Empty;

    [SetUp]
    public void CreateFile()
    {
        this.filePath = Path.Combine(Path.GetTempPath(), $"ai-studio-vanished-file-{Guid.NewGuid():N}.pdf");
        File.WriteAllText(this.filePath, "Atlas");
    }

    [TearDown]
    public void DeleteFile() => File.Delete(this.filePath);

    [Test]
    public void AFileWhichIsThereGoesOn()
    {
        var time = new ManualTime();
        var check = new VanishedFileCheck(this.filePath, time);

        Assert.DoesNotThrow(() =>
        {
            check.ThrowIfVanished();
            time.Advance(VanishedFileCheck.INTERVAL);
            check.ThrowIfVanished();
        });
    }

    [Test]
    public void AFileWhichVanishedStopsTheReadingOnceTheIntervalPassed()
    {
        var time = new ManualTime();
        var check = new VanishedFileCheck(this.filePath, time);
        check.ThrowIfVanished();
        File.Delete(this.filePath);

        time.Advance(VanishedFileCheck.INTERVAL / 2);
        Assert.DoesNotThrow(check.ThrowIfVanished, "Within the interval, the disk is not asked again.");

        time.Advance(VanishedFileCheck.INTERVAL / 2);
        var exception = Assert.Throws<FileVanishedException>(check.ThrowIfVanished);
        Assert.That(exception.FilePath, Is.EqualTo(this.filePath));
    }

    [Test]
    public void TheFirstCheckLooksAtTheDisk()
    {
        File.Delete(this.filePath);

        Assert.Throws<FileVanishedException>(new VanishedFileCheck(this.filePath, new ManualTime()).ThrowIfVanished);
    }

    [Test]
    public void ACheckWithoutIntervalLooksAtTheDiskEveryTime()
    {
        VanishedFileCheck.ThrowIfGone(this.filePath);
        File.Delete(this.filePath);

        Assert.Throws<FileVanishedException>(() => VanishedFileCheck.ThrowIfGone(this.filePath));
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset now = new(2026, 12, 19, 17, 31, 0, TimeSpan.Zero);

        public void Advance(TimeSpan duration) => this.now += duration;

        public override DateTimeOffset GetUtcNow() => this.now;
    }
}