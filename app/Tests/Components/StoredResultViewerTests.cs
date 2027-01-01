using AIStudio.Components;
using AIStudio.Tests.Tools.CalculationResults;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Tables;
using AIStudio.Tools.ToolCallingSystem;

using Microsoft.AspNetCore.Components;

using MudBlazor;

using TableColumn = AIStudio.Tools.Tables.TableColumn;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks what the user sees of a stored result, and how they get to the rest of it.
/// </summary>
[TestFixture]
public sealed class StoredResultViewerTests
{
    private readonly TemporaryResultPlace place = new();

    [TearDown]
    public void DeletePlace() => this.place.Dispose();

    [Test]
    public async Task ASmallResultShowsAllOfItsValuesWithoutFurtherControls()
    {
        var result = await this.AddMatrixAsync(3, 2, withDecimals: false);

        await using var renderer = new AppComponentRenderer();
        var text = AppComponentRenderer.TextOf(await renderer.RenderAsync<StoredResultViewer>(this.ParametersFor(result)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("The AI received a summary of this result and can look up its values. The values are exact. The result is proved."));
            Assert.That(text, Does.EndWith("1 2 1 1/1 1/2 2 2/1 2/2 3 3/1 3/2"), "The numbers of the columns, then each row behind its number.");
            Assert.That(renderer.Find<StoredResultRange>(), Is.Empty);
            Assert.That(renderer.Find<MudToggleGroup<bool>>(), Is.Empty);
        }
    }

    [Test]
    public async Task TheUserGoesToAnyRowAndColumnOfALargeResult()
    {
        var result = await this.AddMatrixAsync(1_200, 25);

        await using var renderer = new AppComponentRenderer();
        var html = await renderer.RenderAsync<StoredResultViewer>(this.ParametersFor(result), async () =>
        {
            var ranges = renderer.Find<StoredResultRange>();
            Assert.That(ranges.Select(range => range.ShowsColumns), Is.EqualTo(new[] { false, true }));
            await ranges[0].FirstChanged.InvokeAsync(1_199);
            await ranges[1].FirstChanged.InvokeAsync(24);
        });

        var text = AppComponentRenderer.TextOf(html);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("Rows 1,199 to 1,200 of 1,200"));
            Assert.That(text, Does.Contain("Columns 24 to 25 of 25"));
            Assert.That(text, Does.EndWith("24 25 1,199 1199.24 1199.25 1,200 1200.24 1200.25"));
        }
    }

    [Test]
    public async Task TheUserChoosesBetweenDecimalsAndExactValues()
    {
        var result = await this.AddMatrixAsync(2, 2);

        await using var renderer = new AppComponentRenderer();
        var decimals = AppComponentRenderer.TextOf(await renderer.RenderAsync<StoredResultViewer>(this.ParametersFor(result)));
        var exact = AppComponentRenderer.TextOf(await renderer.RenderAsync<StoredResultViewer>(this.ParametersFor(result), () => renderer.Find<MudToggleGroup<bool>>()[0].ValueChanged.InvokeAsync(true)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(decimals, Does.EndWith("1 2 1 1.1 1.2 2 2.1 2.2"));
            Assert.That(exact, Does.EndWith("1 2 1 1/1 1/2 2 2/1 2/2"));
        }
    }

    [Test]
    public async Task ATableHasTheNamesOfItsColumns()
    {
        IReadOnlyList<TableColumn> columns = [new("Due", TableColumnType.DATE), new("Balance", TableColumnType.NUMBER), new("Paid", TableColumnType.BOOLEAN)];
        var result = await this.place.AddAsync(NewCalculationResult.OfTable("call-1", "finance", "amortize", "schedule", columns, 2, SymbolicVerification.PASSED, [["2027-01-31", "900.5", "true"], ["2027-02-28", null, "false"]]));

        await using var renderer = new AppComponentRenderer();
        var text = AppComponentRenderer.TextOf(await renderer.RenderAsync<StoredResultViewer>(this.ParametersFor(result)));

        Assert.That(text, Does.EndWith("Due Balance Paid 1 01/31/2027 900.5 Yes 2 02/28/2027 – No"));
    }

    [Test]
    public async Task AnAmountOfMoneyHasTheFormatOfItsColumn()
    {
        var dollars = TableNumberFormat.TryRead("$#,##0.00", out var format) ? format : throw new AssertionException("The format is unknown.");
        IReadOnlyList<TableColumn> columns = [new("Number", TableColumnType.NUMBER), new("Balance", TableColumnType.NUMBER, dollars)];
        var result = await this.place.AddAsync(NewCalculationResult.OfTable("call-1", "finance", "amortize", "schedule", columns, 1, SymbolicVerification.PASSED, [["12345", "-1900.5"]]));

        await using var renderer = new AppComponentRenderer();
        var text = AppComponentRenderer.TextOf(await renderer.RenderAsync<StoredResultViewer>(this.ParametersFor(result)));

        Assert.That(text, Does.EndWith("Number Balance 1 12345 -$1,900.50"));
    }

    [Test]
    public async Task AMissingFileIsNamedInsteadOfATable()
    {
        var result = await this.AddMatrixAsync(2, 2);
        File.Delete(this.place.PathOf(result.Id));

        await using var renderer = new AppComponentRenderer();
        var html = await renderer.RenderAsync<StoredResultViewer>(this.ParametersFor(result));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(AppComponentRenderer.TextOf(html), Does.EndWith("The file of this result no longer exists."));
            Assert.That(html, Does.Not.Contain("<table"));
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OnlyAFileWhichCanBeReadIsToldAsOpened(bool exists)
    {
        var result = await this.AddMatrixAsync(2, 2);
        if (!exists)
            File.Delete(this.place.PathOf(result.Id));

        var openedCount = 0;
        await using var renderer = new AppComponentRenderer();
        await renderer.RenderAsync<StoredResultViewer>(new(this.ParametersFor(result))
        {
            [nameof(StoredResultViewer.OnOpened)] = EventCallback.Factory.Create(this, () => openedCount++),
        });

        Assert.That(openedCount, Is.EqualTo(exists ? 1 : 0), "The dialog offers the export then.");
    }

    private Task<StoredCalculationResult> AddMatrixAsync(int rowCount, int columnCount, bool withDecimals = true)
    {
        var rows = Enumerable.Range(1, rowCount).Select(row => new CalculationResultRow
        {
            Exact = [..Enumerable.Range(1, columnCount).Select(column => $"{row}/{column}")],
            Decimals = withDecimals ? [..Enumerable.Range(1, columnCount).Select(column => $"{row}.{column}")] : null,
        });

        return this.place.AddAsync(new("call-1", ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, "inverse", "inverse", CalculationResultKind.MATRIX, rowCount, columnCount, withDecimals ? 15 : null, null, SymbolicVerification.PROVED, rows));
    }

    private Dictionary<string, object?> ParametersFor(StoredCalculationResult result) => new()
    {
        [nameof(StoredResultViewer.Result)] = result,
        [nameof(StoredResultViewer.Store)] = this.place.Store,
    };
}