using AIStudio.Settings;
using AIStudio.Tools.Media;
using AIStudio.Tools.Services;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Media;

/// <summary>
/// Checks that somebody who transcribes a recording without an import learns how far AI Studio has got.
/// </summary>
[TestFixture]
public sealed class MediaTranscriptionProgressTests
{
    private string testRoot = string.Empty;

    private string mediaPath = string.Empty;

    [SetUp]
    public async Task CreateFoldersAsync()
    {
        this.testRoot = Directory.CreateTempSubdirectory("media-transcription-progress-").FullName;
        this.mediaPath = Path.Combine(this.testRoot, "Interview ä 日本.mp3");
        await File.WriteAllTextAsync(this.mediaPath, "recording");
    }

    [TearDown]
    public void DeleteFolders() => Directory.Delete(this.testRoot, true);

    /// <remarks>
    /// The provider here is none at all, so nothing leaves the test: AI Studio notices it right after it reported that the
    /// transcription starts.
    /// </remarks>
    [Test]
    public async Task EveryPhaseIsReportedWithTheShareWhichIsDone()
    {
        var (result, reports) = await this.TranscribeAsync(new FakeMediaRuntime());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(MediaTranscriptionResultStatus.FAILED));
            Assert.That(reports, Is.EqualTo(new (MediaTranscriptionPhase, double?)[]
            {
                (MediaTranscriptionPhase.PROBING, 0.0),
                (MediaTranscriptionPhase.TRANSCODING, 0.25),
                (MediaTranscriptionPhase.TRANSCODING, 0.75),
                (MediaTranscriptionPhase.UPLOADING, null),
            }));
        }
    }

    [Test]
    public async Task ARecordingWithoutSoundIsNeverReportedAsTranscribing()
    {
        var (result, reports) = await this.TranscribeAsync(new FakeMediaRuntime { HasAudibleSignal = false });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Status, Is.EqualTo(MediaTranscriptionResultStatus.NO_AUDIBLE_SIGNAL));
            Assert.That(reports.Select(report => report.Phase), Does.Not.Contain(MediaTranscriptionPhase.UPLOADING));
        }
    }

    [Test]
    public void EveryPhaseInWhichAIStudioWorksHasAName()
    {
        using (Assert.EnterMultipleScope())
            foreach (var phase in Enum.GetValues<MediaTranscriptionPhase>())
                Assert.That(phase.Name, phase is MediaTranscriptionPhase.IDLE ? Is.Empty : Is.Not.Empty, phase.ToString());
    }

    private async Task<(MediaTranscriptionResult Result, IReadOnlyList<(MediaTranscriptionPhase Phase, double? Share)> Reports)> TranscribeAsync(FakeMediaRuntime runtime)
    {
        List<(MediaTranscriptionPhase, double?)> reports = [];
        using var rustService = new RustService(runtime);
        var settingsManager = new SettingsManager(NullLogger<SettingsManager>.Instance, rustService);
        using var service = new MediaTranscriptionService(rustService, settingsManager, null!, [], NullLogger<MediaTranscriptionService>.Instance);
        var result = await service.TranscribeAsync(this.mediaPath, new TranscriptionProvider(), (phase, share) => reports.Add((phase, share)), CancellationToken.None);
        return (result, reports);
    }
}