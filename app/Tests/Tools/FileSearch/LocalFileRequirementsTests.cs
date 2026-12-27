using AIStudio.Provider;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.FileSearch;
using AIStudio.Tools.RAG;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks which local data sources a file of the Files tools lies in, and what they demand of the chat.
/// </summary>
/// <remarks>
/// The Files tools reach the files of local data sources on another way than Semantic Search. A file they miss would
/// show a provider what its data source keeps from that provider, so a path counts wherever it leads, as written,
/// through a link, or in another Unicode normalization.
/// </remarks>
[TestFixture]
public sealed class LocalFileRequirementsTests
{
    private string testRoot = string.Empty;

    [SetUp]
    public void CreateTestRoot() => this.testRoot = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ai-studio-local-file-requirements-{Guid.NewGuid():N}")).FullName;

    [TearDown]
    public void DeleteTestRoot()
    {
        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public void AFileInNestedDataSourcesDemandsTheStrictestOfThem()
    {
        var outer = this.CreateFolder("Akten ä ß");
        var inner = this.CreateFolder("Akten ä ß", "Ärztin ø ş ł ж 日本 한");
        var outerSource = FolderDataSource("outer", outer, ConfidenceLevel.MEDIUM, OutboundDataRestriction.ONLY_LINKS_FROM_CHAT);
        var innerSource = FolderDataSource("inner", inner, ConfidenceLevel.HIGH, OutboundDataRestriction.ONLY_CONFIGURED_SERVICES);
        var requirements = LocalFileRequirements.Create([outerSource, innerSource], OutboundDataRestriction.UNRESTRICTED);

        var inInner = requirements.Of(Path.Combine(inner, "Befund.pdf"));
        var inOuter = requirements.Of(Path.Combine(outer, "Übersicht.pdf"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(inInner.Confidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(inInner.OutboundData, Is.EqualTo(new OutboundDataRequirement(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES, OutboundDataOrigin.DATA_SOURCE, innerSource.Id)));
            Assert.That(inOuter.Confidence, Is.EqualTo(ConfidenceLevel.MEDIUM), "The inner data source holds nothing outside its folder.");
            Assert.That(inOuter.OutboundData, Is.EqualTo(new OutboundDataRequirement(OutboundDataRestriction.ONLY_LINKS_FROM_CHAT, OutboundDataOrigin.DATA_SOURCE, outerSource.Id)));
        }
    }

    [Test]
    public void AFileDataSourceCountsForThatFileAlone()
    {
        var folder = this.CreateFolder("Verträge");
        var contract = Path.Combine(folder, "Rahmenvertrag €.pdf");
        File.WriteAllText(contract, "-");
        var requirements = LocalFileRequirements.Create([FileDataSource("contract", contract, ConfidenceLevel.HIGH)], OutboundDataRestriction.UNRESTRICTED);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(requirements.Of(contract).Confidence, Is.EqualTo(ConfidenceLevel.HIGH));
            Assert.That(requirements.Of(Path.Combine(folder, "Angebot.pdf")), Is.EqualTo(DataSourceRequirements.NONE), "The file next to it is no part of the data source.");
        }
    }

    [Test]
    public void AFolderWhoseNameBeginsLikeADataSourceLiesOutsideIt()
    {
        var dataSource = FolderDataSource("files", this.CreateFolder("Akte"), ConfidenceLevel.HIGH, OutboundDataRestriction.ONLY_CONFIGURED_SERVICES);
        var requirements = LocalFileRequirements.Create([dataSource], OutboundDataRestriction.UNRESTRICTED);

        Assert.That(requirements.Of(Path.Combine(this.CreateFolder("Akte 2"), "Befund.pdf")), Is.EqualTo(DataSourceRequirements.NONE));
    }

    [Test]
    public void ADecomposedNameLiesInTheDataSourceOfItsComposedName()
    {
        var dataSource = FolderDataSource("files", this.CreateFolder("\u00c4rztin"), ConfidenceLevel.HIGH, OutboundDataRestriction.ONLY_CONFIGURED_SERVICES);
        var requirements = LocalFileRequirements.Create([dataSource], OutboundDataRestriction.UNRESTRICTED);

        Assert.That(requirements.Of(Path.Combine(this.testRoot, "A\u0308rztin", "Befund.pdf")).Confidence, Is.EqualTo(ConfidenceLevel.HIGH), "macOS hands back decomposed names, and both name the same folder there.");
    }

    [Test]
    public void ALinkDoesNotLeadAroundADataSource()
    {
        var confidential = this.CreateFolder("Vertraulich");
        CreateDirectoryLinkOrIgnore(Path.Combine(this.testRoot, "Abkürzung"), confidential);
        var dataSource = FolderDataSource("files", confidential, ConfidenceLevel.HIGH, OutboundDataRestriction.ONLY_CONFIGURED_SERVICES);
        var requirements = LocalFileRequirements.Create([dataSource], OutboundDataRestriction.UNRESTRICTED);

        Assert.That(requirements.Of(Path.Combine(this.testRoot, "Abkürzung", "Befund.pdf")).Confidence, Is.EqualTo(ConfidenceLevel.HIGH));
    }

    [Test]
    public void ADataSourceChosenThroughALinkHoldsTheFilesOfItsTarget()
    {
        var confidential = this.CreateFolder("Vertraulich");
        var link = Path.Combine(this.testRoot, "Abkürzung");
        CreateDirectoryLinkOrIgnore(link, confidential);
        var dataSource = FolderDataSource("files", link, ConfidenceLevel.HIGH, OutboundDataRestriction.ONLY_CONFIGURED_SERVICES);
        var requirements = LocalFileRequirements.Create([dataSource], OutboundDataRestriction.UNRESTRICTED);

        Assert.That(requirements.Of(Path.Combine(confidential, "Befund.pdf")).Confidence, Is.EqualTo(ConfidenceLevel.HIGH));
    }

    [Test]
    public void ADataSourceWithoutAPathHoldsNothing()
    {
        var dataSource = FolderDataSource("files", string.Empty, ConfidenceLevel.HIGH, OutboundDataRestriction.ONLY_CONFIGURED_SERVICES);
        var requirements = LocalFileRequirements.Create([dataSource], OutboundDataRestriction.UNRESTRICTED);

        Assert.That(requirements.Of(Path.Combine(Environment.CurrentDirectory, "Befund.pdf")), Is.EqualTo(DataSourceRequirements.NONE), "An empty path would otherwise stand for the current folder.");
    }

    [Test]
    public void TheMinimumOfTheOrganizationTightensADataSource()
    {
        var dataSource = FolderDataSource("files", this.CreateFolder("Akte"), ConfidenceLevel.LOW, OutboundDataRestriction.UNRESTRICTED);
        var requirements = LocalFileRequirements.Create([dataSource], OutboundDataRestriction.ONLY_CONFIGURED_SERVICES);

        Assert.That(requirements.Of(Path.Combine(this.testRoot, "Akte", "Befund.pdf")).OutboundData.Restriction, Is.EqualTo(OutboundDataRestriction.ONLY_CONFIGURED_SERVICES));
    }

    private string CreateFolder(params string[] names) => Directory.CreateDirectory(Path.Combine([this.testRoot, ..names])).FullName;

    private static DataSourceLocalDirectory FolderDataSource(string id, string path, ConfidenceLevel confidence, OutboundDataRestriction restriction) => new()
    {
        Id = id,
        Name = id,
        Type = DataSourceType.LOCAL_DIRECTORY,
        Path = path,
        ConfidenceLevel = confidence,
        OutboundDataRestriction = restriction
    };

    private static DataSourceLocalFile FileDataSource(string id, string path, ConfidenceLevel confidence) => new()
    {
        Id = id,
        Name = id,
        Type = DataSourceType.LOCAL_FILE,
        FilePath = path,
        ConfidenceLevel = confidence,
        OutboundDataRestriction = OutboundDataRestriction.ONLY_LINKS_FROM_CHAT
    };

    private static void CreateDirectoryLinkOrIgnore(string linkPath, string targetPath)
    {
        try
        {
            Directory.CreateSymbolicLink(linkPath, targetPath);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            Assert.Ignore("Creating symbolic links needs a privilege this system does not grant.");
        }
    }
}