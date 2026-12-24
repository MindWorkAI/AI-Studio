using AIStudio.Tools.FileWriting;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks that only one writer at a time works on a file.
/// </summary>
[TestFixture]
public sealed class FileWriteLocksTests
{
    [Test]
    public void ASecondWriterGetsNoLockUntilTheFirstOneIsDone()
    {
        var path = UniquePath("Notiz.md");
        var first = FileWriteLocks.TryAcquire(path);
        var second = FileWriteLocks.TryAcquire(path);
        first?.Dispose();
        using var third = FileWriteLocks.TryAcquire(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.Not.Null);
            Assert.That(second, Is.Null);
            Assert.That(third, Is.Not.Null);
        }
    }

    [Test]
    public void ALockDisposedTwiceLeavesTheNextWriterAlone()
    {
        var path = UniquePath("Notiz.md");
        var first = FileWriteLocks.TryAcquire(path);
        first?.Dispose();
        using var second = FileWriteLocks.TryAcquire(path);
        first?.Dispose();

        Assert.That(FileWriteLocks.TryAcquire(path), Is.Null, "The second writer still holds the file.");
    }

    [Test]
    public void NamesWhichMayBeTheSameFileShareALock()
    {
        var folder = UniquePath(string.Empty);
        using var composed = FileWriteLocks.TryAcquire(Path.Combine(folder, "M\u00e4rz.md"));
        using var other = FileWriteLocks.TryAcquire(Path.Combine(folder, "Mai.md"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FileWriteLocks.TryAcquire(Path.Combine(folder, "Ma\u0308rz.md")), Is.Null, "macOS takes both normalizations for the same file.");
            Assert.That(FileWriteLocks.TryAcquire(Path.Combine(folder, "m\u00e4rz.MD")), Is.Null, "Windows and macOS ignore the case.");
            Assert.That(other, Is.Not.Null);
        }
    }

    [Test]
    public void OfManyWritersAtOnceOneGetsTheLock()
    {
        var path = UniquePath("Notiz.md");
        var locks = new FileWriteLock?[64];
        Parallel.For(0, locks.Length, index => locks[index] = FileWriteLocks.TryAcquire(path));

        Assert.That(locks.Count(fileLock => fileLock is not null), Is.EqualTo(1));
        locks.Single(fileLock => fileLock is not null)?.Dispose();
    }

    private static string UniquePath(string name) => Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}", name);
}