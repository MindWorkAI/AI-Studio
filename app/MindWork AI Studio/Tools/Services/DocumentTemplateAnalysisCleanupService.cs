using AIStudio.Settings;
using AIStudio.Tools.DocumentTemplateFilling;

namespace AIStudio.Tools.Services;

/// <summary>
/// One-shot startup service that removes the analyses of Word templates which nobody used for long, see
/// DocumentTemplateAnalysisStore.RemoveUnusedAsync.
/// </summary>
/// <remarks>
/// A new analysis cleans up as well, but somebody who no longer exports into new templates would keep the analyses of
/// the old ones for good, e.g., of templates which a configuration plugin took away.
/// </remarks>
public sealed class DocumentTemplateAnalysisCleanupService(ILogger<DocumentTemplateAnalysisCleanupService> logger) : BackgroundService
{
    /// <summary>Waits for the data directory, removes the unused analyses once, and then exits.</summary>
    /// <param name="stoppingToken">Host shutdown token.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (string.IsNullOrWhiteSpace(SettingsManager.DataDirectory))
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);

            await DocumentTemplateAnalysisStore.RemoveUnusedAsync(SettingsManager.DataDirectory, DateTimeOffset.UtcNow, logger, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // The app is shutting down; the next start cleans up.
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "The startup cleanup of the analyses of document templates failed. The next start tries again.");
        }
    }
}