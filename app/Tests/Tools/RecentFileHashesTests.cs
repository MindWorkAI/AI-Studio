using System.Globalization;

using AIStudio.Tools;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks that a file is hashed again only when it changed.
/// </summary>
[TestFixture]
public sealed class RecentFileHashesTests
{
    private string folder = string.Empty;

    [SetUp]
    public void CreateFolder()
    {
        this.folder = Path.Combine(Path.GetTempPath(), $"ai-studio-recent-hashes-{Guid.NewGuid():N}");
        Directory.CreateDirectory(this.folder);
    }

    [TearDown]
    public void DeleteFolder()
    {
        if (Directory.Exists(this.folder))
            Directory.Delete(this.folder, true);
    }

    /// <remarks>
    /// The content changes while the size and the write time stay, which no program does by accident. That the hash stays
    /// as well shows that nobody read the file again.
    /// </remarks>
    [Test]
    public async Task AFileWhichStaysAsItIsIsReadOnlyOnce()
    {
        var path = await this.WriteAsync("Interview ä 日本.mp3", "abc");
        var hashes = new RecentFileHashes();
        var first = await hashes.GetAsync(path, CancellationToken.None);

        var writeTime = File.GetLastWriteTimeUtc(path);
        await File.WriteAllTextAsync(path, "xyz");
        File.SetLastWriteTimeUtc(path, writeTime);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"));
            Assert.That(await hashes.GetAsync(path, CancellationToken.None), Is.EqualTo(first));
        }
    }

    [Test]
    public async Task AFileWhichChangedIsReadAgain()
    {
        var path = await this.WriteAsync("recording.mp3", "abc");
        var hashes = new RecentFileHashes();
        var first = await hashes.GetAsync(path, CancellationToken.None);

        await File.WriteAllTextAsync(path, "abcd");
        var longer = await hashes.GetAsync(path, CancellationToken.None);

        await File.WriteAllTextAsync(path, "abce");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));
        var touched = await hashes.GetAsync(path, CancellationToken.None);

        Assert.That(new[] { first, longer, touched }, Is.Unique);
    }

    [Test]
    public async Task TheFileUsedLongestAgoIsForgottenFirst()
    {
        var hashes = new RecentFileHashes();
        var kept = await this.WriteAsync("kept", "abc");
        var forgotten = await this.WriteAsync("forgotten", "abc");
        await hashes.GetAsync(kept, CancellationToken.None);
        await hashes.GetAsync(forgotten, CancellationToken.None);
        for (var index = 0; index < RecentFileHashes.CAPACITY - 1; index++)
        {
            await hashes.GetAsync(await this.WriteAsync(index.ToString(CultureInfo.InvariantCulture), "abc"), CancellationToken.None);
            await hashes.GetAsync(kept, CancellationToken.None);
        }

        // Other content with the same stamp shows whether the file is read again:
        var known = await hashes.GetAsync(kept, CancellationToken.None);
        foreach (var path in new[] { kept, forgotten })
        {
            var writeTime = File.GetLastWriteTimeUtc(path);
            await File.WriteAllTextAsync(path, "xyz");
            File.SetLastWriteTimeUtc(path, writeTime);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await hashes.GetAsync(kept, CancellationToken.None), Is.EqualTo(known));
            Assert.That(await hashes.GetAsync(forgotten, CancellationToken.None), Is.Not.EqualTo(known));
        }
    }

    [Test]
    public async Task AMissingFileHasNoHash() => await Assert.ThatAsync(() => new RecentFileHashes().GetAsync(Path.Combine(this.folder, "missing.mp3"), CancellationToken.None), Throws.TypeOf<FileNotFoundException>());

    private async Task<string> WriteAsync(string name, string content)
    {
        var path = Path.Combine(this.folder, name);
        await File.WriteAllTextAsync(path, content);
        return path;
    }
}