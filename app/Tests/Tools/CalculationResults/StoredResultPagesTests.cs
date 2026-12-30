using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.CalculationResults;

/// <summary>
/// Checks that the user reaches every page of a stored result, in any order.
/// </summary>
[TestFixture]
public sealed class StoredResultPagesTests
{
    private const int ROW_COUNT = 120;

    private readonly TemporaryResultPlace place = new();

    [TearDown]
    public void DeletePlace() => this.place.Dispose();

    [Test]
    public async Task EveryPageIsReadInAnyOrder()
    {
        await using var pages = await this.OpenAsync();

        using (Assert.EnterMultipleScope())
        {
            foreach (var (firstRow, lastRow) in new[] { (1, 50), (101, 120), (51, 100), (120, 120), (1, 50) })
            {
                var page = await pages.ReadAsync(firstRow, CancellationToken.None);
                Assert.That(page.FirstRow, Is.EqualTo(firstRow));
                Assert.That(page.Rows.Select(row => row.Exact![0]), Is.EqualTo(Enumerable.Range(firstRow, lastRow - firstRow + 1).Select(number => $"{number}")));
            }
        }
    }

    [Test]
    public async Task ACancelledPageLeavesTheOthersReadable()
    {
        await using var pages = await this.OpenAsync();

        var cancelledRead = pages.ReadAsync(101, new(canceled: true));
        await Task.WhenAny(cancelledRead);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(cancelledRead.IsCanceled);
            Assert.That((await pages.ReadAsync(51, CancellationToken.None)).Rows[0].Exact, Is.EqualTo(new[] { "51" }));
        }
    }

    [Test]
    public async Task PagesWantedAtTheSameTimeDoNotMix()
    {
        await using var pages = await this.OpenAsync();

        var read = await ReadFromEveryRowAsync(pages);

        Assert.That(read.Select(page => page.Rows[0].Exact![0]), Is.EqualTo(Enumerable.Range(1, ROW_COUNT).Select(number => $"{number}")));
    }

    private static Task<StoredResultPage[]> ReadFromEveryRowAsync(StoredResultPages pages) => Task.WhenAll(Enumerable.Range(1, ROW_COUNT).Select(row => Task.Run(() => pages.ReadAsync(row, CancellationToken.None))));

    private async Task<StoredResultPages> OpenAsync()
    {
        var rows = Enumerable.Range(1, ROW_COUNT).Select(number => new CalculationResultRow { Exact = [$"{number}"] });
        var result = await this.place.AddAsync(new("call-1", ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, "solve", "solution", CalculationResultKind.VECTOR, ROW_COUNT, 1, null, null, SymbolicVerification.PROVED, rows));
        return new(await this.place.Store.OpenAsync(result, CancellationToken.None));
    }
}