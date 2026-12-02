using AIStudio.Tools;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks how a file export tells its notification what it does, and how the user cancels it from there.
/// </summary>
[TestFixture]
public sealed class FileExportProgressTests
{
    private const string STEP = "The AI is analyzing the document template...";

    [Test]
    public void ANewStepTellsTheNotification()
    {
        using var progress = new FileExportProgress(canCancel: false);
        var changes = 0;
        progress.Changed += () => changes++;

        progress.Report(STEP);
        progress.Report(STEP);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(progress.Step, Is.EqualTo(STEP));
            Assert.That(changes, Is.EqualTo(1), "The same step again changes nothing.");
        }
    }

    [Test]
    public void CancelingCancelsTheTokenOnce()
    {
        using var progress = new FileExportProgress(canCancel: true);
        var token = progress.Token;
        var changes = 0;
        progress.Changed += () => changes++;

        var couldCancel = progress.CanCancel;
        progress.Cancel();
        progress.Cancel();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(couldCancel, Is.True);
            Assert.That(token.IsCancellationRequested, Is.True);
            Assert.That(progress.CanCancel, Is.False, "A canceled export offers no second cancel.");
            Assert.That(changes, Is.EqualTo(1), "The notification hears once that its button is gone.");
        }
    }

    [Test]
    public void AnExportWhichCannotBeCanceledIgnoresTheRequest()
    {
        using var progress = new FileExportProgress(canCancel: false);
        var changes = 0;
        progress.Changed += () => changes++;

        progress.Cancel();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(progress.CanCancel, Is.False);
            Assert.That(progress.Token.CanBeCanceled, Is.False);
            Assert.That(changes, Is.Zero);
        }
    }

    [Test]
    public void CancelingAfterTheEndDoesNothing()
    {
        var progress = new FileExportProgress(canCancel: true);
        var token = progress.Token;
        progress.Dispose();

        Assert.DoesNotThrow(progress.Cancel, "The user may press the button while the export ends.");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(token.IsCancellationRequested, Is.False);
            Assert.That(progress.CanCancel, Is.False);
        }
    }
}