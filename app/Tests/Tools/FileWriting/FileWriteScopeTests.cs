using AIStudio.Tools.FileWriting;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks the budget which work out of sight sets for the files it writes.
/// </summary>
[TestFixture]
public sealed class FileWriteScopeTests
{
    [Test]
    public void TheNumberOfFilesIsLimited()
    {
        var scope = new FileWriteScope([], maxFiles: 2, maxBytes: 100);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scope.TryReserve(1), Is.True);
            Assert.That(scope.TryReserve(0), Is.True, "An empty file is a file, too.");
            Assert.That(scope.TryReserve(1), Is.False);
            Assert.That(scope.RemainingBytes, Is.EqualTo(99), "A refused file takes nothing.");
        }
    }

    [Test]
    public void TheSizeOfAllFilesIsLimited()
    {
        var scope = new FileWriteScope([], maxFiles: 10, maxBytes: 100);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scope.TryReserve(60), Is.True);
            Assert.That(scope.TryReserve(41), Is.False);
            Assert.That(scope.TryReserve(long.MaxValue), Is.False);
            Assert.That(scope.TryReserve(40), Is.True);
            Assert.That(scope.RemainingBytes, Is.Zero);
        }
    }

    [Test]
    public void AFileWhichWasNotWrittenGivesItsShareBack()
    {
        var scope = new FileWriteScope([], maxFiles: 1, maxBytes: 100);
        scope.TryReserve(80);
        scope.Release(80);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scope.RemainingBytes, Is.EqualTo(100));
            Assert.That(scope.TryReserve(100), Is.True);
        }
    }

    [Test]
    public void ThreadsWhichShareABudgetNeverExceedIt()
    {
        var scope = new FileWriteScope([], maxFiles: 50, maxBytes: 1_000);
        var written = 0;
        Parallel.For(0, 500, _ =>
        {
            if (scope.TryReserve(10))
                Interlocked.Increment(ref written);
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(written, Is.EqualTo(50));
            Assert.That(scope.RemainingBytes, Is.EqualTo(500));
        }
    }
}