using System.Text.Json;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks how the settings keep whether the user paused the updates of a data source.
/// </summary>
[TestFixture]
public sealed class UpdatesPausedSettingsTests
{
    private static readonly DateTimeOffset PAUSED_SINCE = new(2026, 12, 19, 9, 30, 0, TimeSpan.Zero);

    [Test]
    public void DataSourcesFromBeforeThePauseKeepTheirUpdates()
    {
        var directory = JsonSerializer.Deserialize<DataSourceLocalDirectory>("{}", SettingsManager.JSON_OPTIONS);
        var file = JsonSerializer.Deserialize<DataSourceLocalFile>("{}", SettingsManager.JSON_OPTIONS);
        var mailbox = JsonSerializer.Deserialize<DataSourceMailbox>("{}", SettingsManager.JSON_OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(directory.AreUpdatesPaused, Is.False, "An update must not pause a folder the user never paused.");
            Assert.That(file.AreUpdatesPaused, Is.False, "An update must not pause a file the user never paused.");
            Assert.That(mailbox.AreUpdatesPaused, Is.False, "An update must not pause a mailbox the user never paused.");
        }
    }

    [Test]
    public void APauseSurvivesStoringTheSettings()
    {
        IDataSource writtenDirectory = new DataSourceLocalDirectory { Type = DataSourceType.LOCAL_DIRECTORY, UpdatesPausedSinceUtc = PAUSED_SINCE };
        IDataSource writtenFile = new DataSourceLocalFile { Type = DataSourceType.LOCAL_FILE, UpdatesPausedSinceUtc = PAUSED_SINCE };
        var writtenMailbox = new DataSourceMailbox { UpdatesPausedSinceUtc = PAUSED_SINCE };

        var readDirectory = JsonSerializer.Deserialize<IDataSource>(JsonSerializer.Serialize(writtenDirectory, SettingsManager.JSON_OPTIONS), SettingsManager.JSON_OPTIONS);
        var readFile = JsonSerializer.Deserialize<IDataSource>(JsonSerializer.Serialize(writtenFile, SettingsManager.JSON_OPTIONS), SettingsManager.JSON_OPTIONS);
        var readMailbox = JsonSerializer.Deserialize<DataSourceMailbox>(JsonSerializer.Serialize(writtenMailbox, SettingsManager.JSON_OPTIONS), SettingsManager.JSON_OPTIONS);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(((DataSourceLocalDirectory)readDirectory!).UpdatesPausedSinceUtc, Is.EqualTo(PAUSED_SINCE));
            Assert.That(((DataSourceLocalFile)readFile!).UpdatesPausedSinceUtc, Is.EqualTo(PAUSED_SINCE));
            Assert.That(readMailbox.UpdatesPausedSinceUtc, Is.EqualTo(PAUSED_SINCE));
        }
    }
}