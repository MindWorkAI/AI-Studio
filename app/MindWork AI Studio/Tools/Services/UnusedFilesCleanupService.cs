using AIStudio.Settings;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.Media;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

namespace AIStudio.Tools.Services;

/// <summary>
/// One-shot startup service that removes what AI Studio keeps to save work and nobody used for a while, see UnusedFiles.
/// </summary>
/// <remarks>
/// It goes by the modification times alone and opens no file, so it stays quick with many of them.
/// </remarks>
public sealed class UnusedFilesCleanupService(ILogger<UnusedFilesCleanupService> logger) : BackgroundService
{
    /// <summary>Waits for the data directory, removes the unused files once, and then exits.</summary>
    /// <param name="stoppingToken">Host shutdown token.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (string.IsNullOrWhiteSpace(SettingsManager.DataDirectory))
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);

            // On the thread pool, since the start of the app waits for a hosted service until its first await:
            await Task.Run(() => this.RemoveUnused(SettingsManager.DataDirectory, stoppingToken), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // The app is shutting down; the next start cleans up.
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "The startup cleanup of unused files failed. The next start tries again.");
        }
    }

    private void RemoveUnused(string dataDirectory, CancellationToken token)
    {
        var removed = UnusedFiles.Remove(Path.Combine(dataDirectory, ImageDescriptionStore.DIRECTORY), TimeSpan.FromDays(ImageDescriptionStore.UNUSED_DAYS), DateTimeOffset.UtcNow, logger, token);
        if (removed > 0)
            logger.LogInformation("Removed {Count} descriptions of images which nobody used for {Days} days.", removed, ImageDescriptionStore.UNUSED_DAYS);

        removed = UnusedFiles.Remove(FileTranscriptStore.DirectoryIn(dataDirectory), TimeSpan.FromDays(FileTranscriptStore.UNUSED_DAYS), DateTimeOffset.UtcNow, logger, token);
        if (removed > 0)
            logger.LogInformation("Removed {Count} transcripts of recordings which nobody used for {Days} days.", removed, FileTranscriptStore.UNUSED_DAYS);

        // A paper goes some time after AI Studio loaded it, whether anybody used it since or not:
        removed = UnusedFiles.Remove(ScholarlyDocumentCache.DirectoryIn(dataDirectory), TimeSpan.FromDays(ScholarlyDocumentCache.KEPT_DAYS), DateTimeOffset.UtcNow, logger, token);
        if (removed > 0)
            logger.LogInformation("Removed {Count} files of papers which AI Studio loaded more than {Days} days ago.", removed, ScholarlyDocumentCache.KEPT_DAYS);
    }
}