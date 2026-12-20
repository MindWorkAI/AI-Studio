using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools;
using AIStudio.Tools.Services.Indexing;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks which data sources the warnings about an embedding provider name.
/// </summary>
/// <remarks>
/// Mailboxes live in a list of their own, next to the data sources. An embedding provider serves
/// both, so deleting it costs a mailbox just as much, and the warning has to say so.<br/><br/>
///
/// A new embedding provider which computes the stored vectors keeps the prepared documents, so the
/// question before saving names only the data sources which lose them, and those which could not be
/// compared on their own.
/// </remarks>
[TestFixture]
public sealed class DataSourceReindexWarningTests
{
    private const string EMBEDDING_ID = "5c0e8a4f-2d6b-4e1a-9f3c-7b8d9e0a1b2c";

    [Test]
    public void DeletingAnEmbeddingProviderNamesTheMailboxesUsingIt()
    {
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, null!);
        var embeddingProvider = new EmbeddingProvider() with { Id = EMBEDDING_ID, Name = "Local embedding" };

        settingsManager.ConfigurationData.DataSources.Add(new DataSourceLocalDirectory { Id = Guid.NewGuid().ToString(), Name = "Reports", Type = DataSourceType.LOCAL_DIRECTORY, EmbeddingId = EMBEDDING_ID });
        settingsManager.ConfigurationData.Mailboxes.Add(new DataSourceMailbox { Id = Guid.NewGuid().ToString(), Name = "Work mail", EmbeddingId = EMBEDDING_ID });
        settingsManager.ConfigurationData.Mailboxes.Add(new DataSourceMailbox { Id = Guid.NewGuid().ToString(), Name = "Private mail", EmbeddingId = Guid.NewGuid().ToString() });

        var description = DataSourceReindexWarning.DescribeDataSourcesLosingTheirProvider(settingsManager, embeddingProvider);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(description, Does.Contain("- Reports"), "The data source using the provider is not named.");
            Assert.That(description, Does.Contain("- Work mail"), "The mailbox using the provider is not named.");
            Assert.That(description, Does.Not.Contain("Private mail"), "A mailbox using another provider is named.");
        }
    }

    [Test]
    public void OnlyTheDataSourcesWhichLoseTheirDocumentsAreNamedAsLost()
    {
        var kept = CreateDataSource("Kept");
        var different = CreateDataSource("Different");
        var uncompared = CreateDataSource("Uncompared");
        var notComparable = CreateDataSource("Not comparable");
        var verdicts = new Dictionary<string, EmbeddingEquivalenceVerdict>
        {
            [kept.Id] = EmbeddingEquivalenceVerdict.EQUIVALENT,
            [different.Id] = EmbeddingEquivalenceVerdict.DIFFERENT,
            [uncompared.Id] = EmbeddingEquivalenceVerdict.UNAVAILABLE,
        };

        var outlook = DataSourceReindexWarning.Sort([kept, different, uncompared, notComparable], verdicts);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(outlook.Lost, Is.EqualTo(new[] { different, notComparable }), "Lost are those with other vectors and those which could not be compared at all.");
            Assert.That(outlook.Uncompared, Is.EqualTo(new[] { uncompared }), "A data source whose comparison failed is not named on its own.");
            Assert.That(outlook.LostAfterComparison, Is.EqualTo(1), "Only the data source with other vectors was compared and lost.");
            Assert.That(outlook.AsksNothing, Is.False);
        }
    }

    [Test]
    public void NothingIsAskedWhenTheNewProviderKeepsEveryIndex()
    {
        var reports = CreateDataSource("Reports");
        var mails = CreateDataSource("Mails");
        var verdicts = new Dictionary<string, EmbeddingEquivalenceVerdict>
        {
            [reports.Id] = EmbeddingEquivalenceVerdict.EQUIVALENT,
            [mails.Id] = EmbeddingEquivalenceVerdict.EQUIVALENT,
        };

        Assert.That(DataSourceReindexWarning.Sort([reports, mails], verdicts).AsksNothing, Is.True);
    }

    [Test]
    public void TheQuestionNamesTheDataSourcesWhichCouldNotBeComparedApart()
    {
        var different = CreateDataSource("Different");
        var uncompared = CreateDataSource("Uncompared");
        var outlook = new StoredIndexOutlook([different], [uncompared], 1);

        var question = DataSourceReindexWarning.BuildQuestion(outlook, false);
        var lostHeading = question.IndexOf("unusable", StringComparison.Ordinal);
        var uncomparedHeading = question.IndexOf("could not compare", StringComparison.Ordinal);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(lostHeading, Is.GreaterThanOrEqualTo(0), "The question does not name the lost data sources.");
            Assert.That(uncomparedHeading, Is.GreaterThan(lostHeading), "The question does not name the data sources which could not be compared after the lost ones.");
            Assert.That(question.IndexOf("- Different", StringComparison.Ordinal), Is.InRange(lostHeading, uncomparedHeading), "The lost data source is not named among the lost ones.");
            Assert.That(question.IndexOf("- Uncompared", StringComparison.Ordinal), Is.GreaterThan(uncomparedHeading), "The data source which could not be compared is not named among them.");
            Assert.That(question, Does.Contain("For 1 of them"), "The question does not say that the lost data source was compared.");
        }
    }

    [Test]
    public void WithoutAComparisonTheQuestionStaysAsBefore()
    {
        var question = DataSourceReindexWarning.BuildQuestion(new StoredIndexOutlook([CreateDataSource("Reports")], [], 0), true);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(question, Does.Contain("- Reports"));
            Assert.That(question, Does.Contain("costs money"), "The question does not name the costs of a cloud provider.");
            Assert.That(question, Does.Not.Contain("compare"), "The question speaks of a comparison which did not happen.");
        }
    }

    private static DataSourceLocalDirectory CreateDataSource(string name) => new() { Id = Guid.NewGuid().ToString(), Name = name, Type = DataSourceType.LOCAL_DIRECTORY, EmbeddingId = EMBEDDING_ID };
}