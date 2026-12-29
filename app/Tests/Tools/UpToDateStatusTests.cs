using AIStudio.Settings.DataModel;
using AIStudio.Tools.Services;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks when the row of a mailbox shows a later last sync, although no run synced it.
/// </summary>
/// <remarks>
/// AI Studio looks at an idle mailbox every few minutes and syncs it about once an hour. The row must
/// follow what AI Studio knows, but never make a mailbox look well whose last run failed.
/// </remarks>
[TestFixture]
public sealed class UpToDateStatusTests
{
    private static readonly DateTimeOffset LAST_SYNC = new(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public void ACompletedMailboxShowsWhenAIStudioLookedLast()
    {
        var status = Status(DataSourceEmbeddingState.COMPLETED);

        Assert.That(DataSourceEmbeddingService.AsUpToDate(status, LAST_SYNC.AddMinutes(4)), Is.EqualTo(status with { LastSyncUtc = LAST_SYNC.AddMinutes(4) }));
    }

    [Test]
    public void TheLastSyncNeverMovesBack() =>
        Assert.That(DataSourceEmbeddingService.AsUpToDate(Status(DataSourceEmbeddingState.COMPLETED), LAST_SYNC.AddMinutes(-1)), Is.Null);

    [Test]
    public void AMailboxWhichWasNeverSyncedCompletelyStaysSo() =>
        Assert.That(DataSourceEmbeddingService.AsUpToDate(Status(DataSourceEmbeddingState.COMPLETED) with { LastSyncUtc = null }, LAST_SYNC), Is.Null);

    [TestCase(DataSourceEmbeddingState.IDLE)]
    [TestCase(DataSourceEmbeddingState.QUEUED)]
    [TestCase(DataSourceEmbeddingState.RUNNING)]
    [TestCase(DataSourceEmbeddingState.FAILED)]
    [TestCase(DataSourceEmbeddingState.PAUSED)]
    public void OnlyACompletedMailboxMovesOn(DataSourceEmbeddingState state) =>
        Assert.That(DataSourceEmbeddingService.AsUpToDate(Status(state), LAST_SYNC.AddMinutes(4)), Is.Null);

    private static DataSourceEmbeddingStatus Status(DataSourceEmbeddingState state) => new(
        "9d2f4b6a-1c3e-4a5b-8d7f-2e4c6a8b0d1f",
        "Work",
        DataSourceType.MAILBOX,
        state,
        1200,
        1200,
        0,
        string.Empty,
        string.Empty,
        [],
        LastSyncUtc: LAST_SYNC);
}