using AIStudio.Components;
using AIStudio.Tests.Tools.CalculationResults;
using AIStudio.Tools;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Tables;

using MudBlazor;

namespace AIStudio.Tests.Components;

/// <summary>
/// Checks what the user finds below an answer whose tools stored long results.
/// </summary>
[TestFixture]
public sealed class StoredResultsListTests
{
    private readonly TemporaryResultPlace place = new();
    private AppComponentRenderer renderer = null!;

    [OneTimeSetUp]
    public void CreateRenderer() => this.renderer = new();

    [OneTimeTearDown]
    public async Task DisposeRendererAsync()
    {
        await this.renderer.DisposeAsync();
        this.place.Dispose();
    }

    [Test]
    public async Task EachResultIsNamedByWhatItIs()
    {
        var html = await this.renderer.RenderAsync<StoredResultsList>(new()
        {
            [nameof(StoredResultsList.Results)] = new[]
            {
                Reference("r1", CalculationResultKind.MATRIX, 1_500, 120),
                Reference("r2", CalculationResultKind.VECTOR, 1_500, 1),
                Reference("r3", CalculationResultKind.TABLE, 360, 5),
                Reference("r4", CalculationResultKind.NONE, 2, 2),
            },
            [nameof(StoredResultsList.StoreFunc)] = () => this.place.Store,
        });

        var text = AppComponentRenderer.TextOf(html);
        string[] descriptions = ["Stored results", "r1: 1,500 × 120 matrix", "r2: vector with 1,500 entries", "r3: table with 360 rows and 5 columns", "r4"];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(descriptions.Select(description => text.IndexOf(description, StringComparison.Ordinal)), Is.Ordered.Ascending.And.All.GreaterThanOrEqualTo(0));
            Assert.That(text, Does.Not.Contain("Stored result r"), "The heading says so already.");
            Assert.That(this.renderer.Find<MudLink>(), Has.Count.EqualTo(4), "Each name opens its result.");
            Assert.That(this.renderer.Find<MudMenu>(), Has.Count.EqualTo(4), "Each result can be exported.");
        }
    }

    [TestCase(1_500, 1_500, new[] { FileExportFormat.MICROSOFT_EXCEL, FileExportFormat.CSV })]
    [TestCase(WorkbookCells.MAX_ROWS, 1, new[] { FileExportFormat.CSV })]
    public async Task OnlyFormatsWhichCanHoldAResultAreOffered(int rowCount, int columnCount, FileExportFormat[] formats)
    {
        await this.renderer.RenderAsync<StoredResultExportItems>(new()
        {
            [nameof(StoredResultExportItems.Result)] = Reference("r1", CalculationResultKind.MATRIX, rowCount, columnCount),
            [nameof(StoredResultExportItems.StoreFunc)] = () => this.place.Store,
        });

        Assert.That(this.renderer.Find<MudMenuItem>().Select(item => item.Label), Is.EqualTo(formats.Select(format => format.Name)));
    }

    [Test]
    public async Task TheExportMenuNamesEachOfAFewResults()
    {
        await this.RenderMenusAsync(5);

        Assert.That(this.renderer.Find<MudMenu>().Select(menu => menu.Label), Is.EqualTo(Enumerable.Range(1, 5).Select(number => $"Stored result r{number}: 120 × 5 matrix")));
    }

    [Test]
    public async Task TheExportMenuKeepsManyResultsInOneSubmenu()
    {
        await this.RenderMenusAsync(6);

        Assert.That(this.renderer.Find<MudMenu>().Select(menu => menu.Label), Is.EqualTo(new[] { "Stored results (6)" }), "The results appear once the user opens it.");
    }

    private Task RenderMenusAsync(int count) => this.renderer.RenderAsync<StoredResultExportMenus>(new()
    {
        [nameof(StoredResultExportMenus.Results)] = Enumerable.Range(1, count).Select(number => Reference($"r{number}", CalculationResultKind.MATRIX, 120, 5)).ToList(),
        [nameof(StoredResultExportMenus.StoreFunc)] = () => this.place.Store,
    });

    private static StoredCalculationResult Reference(string id, CalculationResultKind kind, int rowCount, int columnCount) => new() { Id = id, Kind = kind, RowCount = rowCount, ColumnCount = columnCount };
}