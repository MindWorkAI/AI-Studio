using System.Text;

using AIStudio.Settings;
using AIStudio.Tools.Rust;

using Version = System.Version;

namespace AIStudio.Tools.Services;

/// <summary>
/// Remembers the newest version of AI Studio which was ever installed on this computer.
/// </summary>
/// <remarks>
/// Somebody who goes back to an older version, for example, because the newest one has a serious bug,
/// must not get that version back a few seconds later. The older version therefore has to know which
/// version was here.<br/><br/>
///
/// This is a file of its own, because an older version cannot read the settings once a newer one
/// changed their format. For the same reason, the name of the file and its content, just the version
/// number as text, have to stay as they are: every older version reads what the newer ones wrote.<br/><br/>
///
/// The version only goes up. An installation raises it before it begins, so that the version is known
/// even when it never manages to start. Every start raises it, too, for a version which somebody
/// installed by hand. A missing or unreadable file means that nothing is known.
/// </remarks>
public sealed class NewestInstalledVersion(RuntimeInfoResponse runtimeInfo, ILogger<NewestInstalledVersion> logger)
{
    /// <summary>
    /// The name of the file within the data directory. It has to stay, cf. the remarks of the class.
    /// </summary>
    public const string FILENAME = "newest-installed-version.txt";

    private static readonly Encoding FILE_ENCODING = new UTF8Encoding(false);

    private readonly SemaphoreSlim fileAccess = new(1, 1);

    private bool isInstalling;
    private Version? versionBeforeInstallation;

    /// <summary>
    /// Remembers that a version of AI Studio started.
    /// </summary>
    /// <remarks>
    /// A development build shares its data directory with the installed app, but nobody installed it.
    /// It leaves the file alone.
    /// </remarks>
    /// <param name="version">The version which started.</param>
    public async Task RememberStartAsync(string version)
    {
        if (runtimeInfo.InstallationKind is InstallationKind.DEVELOPMENT)
            return;

        await this.fileAccess.WaitAsync();
        try
        {
            await this.RaiseAsync(version);
        }
        finally
        {
            this.fileAccess.Release();
        }
    }

    /// <summary>
    /// Remembers the version of an update right before its installation begins.
    /// </summary>
    /// <param name="version">The version of the update.</param>
    public async Task RememberInstallationAsync(string version)
    {
        await this.fileAccess.WaitAsync();
        try
        {
            //
            // The window of a reloaded page stays around for a while and may begin the same
            // installation. What was known before is what the first of them found:
            //
            if (!this.isInstalling)
            {
                this.versionBeforeInstallation = await this.ReadAsync();
                this.isInstalling = true;
            }

            await this.RaiseAsync(version);
        }
        finally
        {
            this.fileAccess.Release();
        }
    }

    /// <summary>
    /// Forgets the version of an update which was not installed after all, for example, because its download failed.
    /// </summary>
    public async Task ForgetInstallationAsync()
    {
        await this.fileAccess.WaitAsync();
        try
        {
            if (!this.isInstalling)
                return;

            this.isInstalling = false;
            await this.WriteAsync(this.versionBeforeInstallation);
        }
        finally
        {
            this.fileAccess.Release();
        }
    }

    /// <summary>
    /// Checks whether a version or a newer one was already installed on this computer.
    /// </summary>
    /// <param name="version">The version to check.</param>
    /// <returns>True when it was; false when it was not, or when nothing is known.</returns>
    public async Task<bool> WasThisOrNewerInstalledAsync(string version)
    {
        if (!Version.TryParse(version, out var parsedVersion))
            return false;

        await this.fileAccess.WaitAsync();
        try
        {
            return await this.ReadAsync() is { } newestVersion && parsedVersion <= newestVersion;
        }
        finally
        {
            this.fileAccess.Release();
        }
    }

    private async Task RaiseAsync(string version)
    {
        if (!Version.TryParse(version, out var parsedVersion))
        {
            logger.LogWarning("Cannot remember '{Version}' as installed on this computer, because it is no version number.", version);
            return;
        }

        if (await this.ReadAsync() is { } newestVersion && parsedVersion <= newestVersion)
            return;

        await this.WriteAsync(parsedVersion);
    }

    private async Task<Version?> ReadAsync()
    {
        if (GetFilePath() is not { } filePath || !File.Exists(filePath))
            return null;

        try
        {
            var content = await File.ReadAllTextAsync(filePath, FILE_ENCODING);
            if (Version.TryParse(content.Trim(), out var version))
                return version;

            logger.LogWarning("The file '{FilePath}' does not hold the newest version installed on this computer.", filePath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not read the newest version installed on this computer from '{FilePath}'.", filePath);
        }

        return null;
    }

    private async Task WriteAsync(Version? version)
    {
        if (GetFilePath() is not { } filePath)
            return;

        try
        {
            if (version is null)
                File.Delete(filePath);
            else
                await AtomicFile.WriteTextAsync(filePath, version.ToString(), FILE_ENCODING, CancellationToken.None, logger: logger);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // AI Studio works without this file, so neither its start nor an installation may fail because of it:
            logger.LogWarning(exception, "Could not store the newest version installed on this computer in '{FilePath}'.", filePath);
        }
    }

    private static string? GetFilePath() => string.IsNullOrWhiteSpace(SettingsManager.DataDirectory) ? null : Path.Combine(SettingsManager.DataDirectory, FILENAME);
}