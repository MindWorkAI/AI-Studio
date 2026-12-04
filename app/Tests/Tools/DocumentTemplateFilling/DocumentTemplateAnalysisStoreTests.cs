using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.Word;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.DocumentTemplateFilling;

/// <summary>
/// Checks how AI Studio keeps the analyses of Word templates in the data folder.
/// </summary>
[TestFixture]
public sealed class DocumentTemplateAnalysisStoreTests
{
    private const string HASH = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string OTHER_HASH = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    private static readonly DateTimeOffset NOW = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private static readonly Dictionary<string, string> FINGERPRINTS = new(StringComparer.Ordinal)
    {
        ["S1"] = "aaaaaaaaaaaaaaaa",
        ["S2"] = "bbbbbbbbbbbbbbbb",
    };

    private string dataDirectory = null!;

    [SetUp]
    public void CreateDataDirectory() => this.dataDirectory = Directory.CreateTempSubdirectory("template-analyses-").FullName;

    [TearDown]
    public void DeleteDataDirectory() => Directory.Delete(this.dataDirectory, true);

    [Test]
    public async Task AStoredAnalysisComesBackAsItWas()
    {
        await DocumentTemplateAnalysisStore.SaveAsync(this.dataDirectory, HASH, AnalysisUsedAt(NOW), NullLogger.Instance, CancellationToken.None);

        var analysis = await DocumentTemplateAnalysisStore.TryLoadAsync(this.dataDirectory, HASH, FINGERPRINTS, NOW, NullLogger.Instance, CancellationToken.None);

        Assert.That(analysis, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(analysis!.Structure.DocumentKind, Is.EqualTo("letter"));
            Assert.That(analysis.Structure.Slots.Single().Role, Is.EqualTo(DocumentSlotRole.VALUE));
            Assert.That(analysis.Structure.Regions.Single().Kind, Is.EqualTo(DocumentRegionKind.ALIGNED_COLUMNS));
            Assert.That(analysis.Fingerprints, Is.EquivalentTo(FINGERPRINTS));
            Assert.That(File.ReadAllText(Path.Combine(this.dataDirectory, DocumentTemplateAnalysisStore.DIRECTORY, $"{HASH}.json")), Does.Contain("\"ALIGNED_COLUMNS\""), "The file names the kinds, so that people who look into the data folder can read it.");
        }
    }

    [Test]
    public async Task AnAnalysisOfAnotherVersionOfTheOutlineIsNotUsed()
    {
        var analysis = AnalysisUsedAt(NOW);
        analysis.Version = WordTemplateOutline.VERSION + 1;
        await DocumentTemplateAnalysisStore.SaveAsync(this.dataDirectory, HASH, analysis, NullLogger.Instance, CancellationToken.None);

        Assert.That(await DocumentTemplateAnalysisStore.TryLoadAsync(this.dataDirectory, HASH, FINGERPRINTS, NOW, NullLogger.Instance, CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task AnAnalysisWhoseFingerprintsDifferIsNotUsed()
    {
        await DocumentTemplateAnalysisStore.SaveAsync(this.dataDirectory, HASH, AnalysisUsedAt(NOW), NullLogger.Instance, CancellationToken.None);
        var changed = new Dictionary<string, string>(FINGERPRINTS) { ["S2"] = "cccccccccccccccc" };
        var more = new Dictionary<string, string>(FINGERPRINTS) { ["S3"] = "dddddddddddddddd" };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DocumentTemplateAnalysisStore.TryLoadAsync(this.dataDirectory, HASH, changed, NOW, NullLogger.Instance, CancellationToken.None), Is.Null);
            Assert.That(await DocumentTemplateAnalysisStore.TryLoadAsync(this.dataDirectory, HASH, more, NOW, NullLogger.Instance, CancellationToken.None), Is.Null);
        }
    }

    [Test]
    public async Task AnUnreadableAnalysisIsNotUsed()
    {
        var folder = Directory.CreateDirectory(Path.Combine(this.dataDirectory, DocumentTemplateAnalysisStore.DIRECTORY)).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, $"{HASH}.json"), "{ not JSON");

        Assert.That(await DocumentTemplateAnalysisStore.TryLoadAsync(this.dataDirectory, HASH, FINGERPRINTS, NOW, NullLogger.Instance, CancellationToken.None), Is.Null);
    }

    [TestCase("\"fingerprints\"")]
    [TestCase("\"structure\"")]
    [TestCase("\"slots\"")]
    [TestCase("\"regions\"")]
    public async Task AnAnalysisWithNullForOneOfItsPartsIsNotUsed(string part)
    {
        await DocumentTemplateAnalysisStore.SaveAsync(this.dataDirectory, HASH, AnalysisUsedAt(NOW), NullLogger.Instance, CancellationToken.None);
        var path = Path.Combine(this.dataDirectory, DocumentTemplateAnalysisStore.DIRECTORY, $"{HASH}.json");
        var json = await File.ReadAllTextAsync(path);
        var start = json.IndexOf($"{part}:", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), $"The file names {part}.");

        // Replace the value of the part, an object or a list, by null:
        var valueStart = json.IndexOfAny(['{', '['], start);
        var depth = 0;
        var valueEnd = valueStart;
        do
        {
            depth += json[valueEnd] is '{' or '[' ? 1 : json[valueEnd] is '}' or ']' ? -1 : 0;
            valueEnd++;
        }
        while (depth > 0);

        await File.WriteAllTextAsync(path, string.Concat(json.AsSpan(0, valueStart), "null", json.AsSpan(valueEnd)));

        Assert.That(await DocumentTemplateAnalysisStore.TryLoadAsync(this.dataDirectory, HASH, FINGERPRINTS, NOW, NullLogger.Instance, CancellationToken.None), Is.Null, "The template gets analyzed again rather than the export failing.");
    }

    [Test]
    public async Task AUseKeepsTheDateOfTheLastUse()
    {
        await DocumentTemplateAnalysisStore.SaveAsync(this.dataDirectory, HASH, AnalysisUsedAt(NOW.AddDays(-30)), NullLogger.Instance, CancellationToken.None);

        await DocumentTemplateAnalysisStore.TryLoadAsync(this.dataDirectory, HASH, FINGERPRINTS, NOW, NullLogger.Instance, CancellationToken.None);
        var analysis = await DocumentTemplateAnalysisStore.TryLoadAsync(this.dataDirectory, HASH, FINGERPRINTS, NOW, NullLogger.Instance, CancellationToken.None);

        Assert.That(analysis!.LastUsed, Is.EqualTo(NOW));
    }

    [Test]
    public async Task AnalysesNobodyUsedForLongGo()
    {
        await DocumentTemplateAnalysisStore.SaveAsync(this.dataDirectory, HASH, AnalysisUsedAt(NOW.AddDays(-DocumentTemplateAnalysisStore.UNUSED_DAYS - 1)), NullLogger.Instance, CancellationToken.None);
        await DocumentTemplateAnalysisStore.SaveAsync(this.dataDirectory, OTHER_HASH, AnalysisUsedAt(NOW.AddDays(-1)), NullLogger.Instance, CancellationToken.None);

        var removed = await DocumentTemplateAnalysisStore.RemoveUnusedAsync(this.dataDirectory, NOW, NullLogger.Instance, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(removed, Is.EqualTo(1));
            Assert.That(await DocumentTemplateAnalysisStore.TryLoadAsync(this.dataDirectory, HASH, FINGERPRINTS, NOW, NullLogger.Instance, CancellationToken.None), Is.Null);
            Assert.That(await DocumentTemplateAnalysisStore.TryLoadAsync(this.dataDirectory, OTHER_HASH, FINGERPRINTS, NOW, NullLogger.Instance, CancellationToken.None), Is.Not.Null);
        }
    }

    [Test]
    public async Task AForgottenAnalysisIsGone()
    {
        await DocumentTemplateAnalysisStore.SaveAsync(this.dataDirectory, HASH, AnalysisUsedAt(NOW), NullLogger.Instance, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(DocumentTemplateAnalysisStore.Forget(this.dataDirectory, HASH), Is.True);
            Assert.That(DocumentTemplateAnalysisStore.Forget(this.dataDirectory, HASH), Is.False, "There is nothing left to forget.");
            Assert.That(await DocumentTemplateAnalysisStore.TryLoadAsync(this.dataDirectory, HASH, FINGERPRINTS, NOW, NullLogger.Instance, CancellationToken.None), Is.Null);
        }
    }

    [TestCase("../../settings")]
    [TestCase("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]
    [TestCase("")]
    public void OnlyAHashNamesAFile(string fileHash)
    {
        Assert.That(() => DocumentTemplateAnalysisStore.Forget(this.dataDirectory, fileHash), Throws.ArgumentException);
    }

    private static DocumentTemplateAnalysis AnalysisUsedAt(DateTimeOffset lastUsed) => new()
    {
        Version = WordTemplateOutline.VERSION,
        LastUsed = lastUsed,
        Fingerprints = new Dictionary<string, string>(FINGERPRINTS, StringComparer.Ordinal),
        Structure = new DocumentStructure
        {
            DocumentKind = "letter",
            Language = "en-US",
            Slots = [new DocumentSlotMeaning { Id = "S1", Role = DocumentSlotRole.VALUE, Meaning = "date of the letter", ValueType = DocumentValueType.DATE }],
            Regions = [new DocumentRegion { Id = "R1", FirstBlock = "B3", LastBlock = "B9", Kind = DocumentRegionKind.ALIGNED_COLUMNS, Meaning = "items", Columns = ["item", "note"] }],
        },
    };
}