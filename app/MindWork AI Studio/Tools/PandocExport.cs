using System.Diagnostics;

using AIStudio.Tools.Services;

namespace AIStudio.Tools;

public static class PandocExport
{
    private static readonly ILogger LOGGER = Program.LOGGER_FACTORY.CreateLogger(nameof(PandocExport));

    /// <summary>
    /// Converts the given Markdown text into a document at the given path.
    /// </summary>
    /// <remarks>
    /// This says nothing to the user: it reports what happened and lets the caller decide. A batch
    /// run over hundreds of documents would otherwise bury the user under notifications. Pandoc
    /// must be available, which PandocAvailabilityService.EnsureAvailabilityAsync takes care of.
    /// The text is converted as it is, except for how its formulas are written, see MarkdownFormulaBlocks:
    /// whether it ends with the notice that AI generated it is up to the caller, which knows what the
    /// text is.
    /// </remarks>
    /// <param name="rustService">The Rust service, used to build the Pandoc call.</param>
    /// <param name="markdownText">The Markdown text to convert.</param>
    /// <param name="targetFilePath">Where to write the document.</param>
    /// <param name="format">The format to write. Must be a format which uses Pandoc.</param>
    /// <param name="token">The token to cancel the conversion, which stops Pandoc.</param>
    /// <returns>True, when the document was written; false as well when the conversion was canceled.</returns>
    public static async Task<bool> ConvertAsync(RustService rustService, string markdownText, string targetFilePath, FileExportFormat format, CancellationToken token = default)
    {
        if (!format.UsesPandoc)
            throw new ArgumentOutOfRangeException(nameof(format), format, "Pandoc cannot write this format.");

        try
        {
            // Call Pandoc to create the document:
            using var filter = await PandocExportFilter.CreateAsync(token);
            var pandoc = await PrepareAsync(rustService, filter, targetFilePath, format);

            using var process = Process.Start(pandoc.StartInfo);
            if (process is null)
            {
                LOGGER.LogError("Failed to start Pandoc process.");
                return false;
            }

            // Without this, Pandoc would run on after the conversion was canceled:
            await using var stop = token.Register(static state => Stop((Process)state!), process);

            // Read output streams asynchronously while the process runs (prevents deadlock):
            var outputTask = process.StandardOutput.ReadToEndAsync(token);
            var errorTask = process.StandardError.ReadToEndAsync(token);

            try
            {
                await using var input = process.StandardInput;
                await input.WriteAsync(MarkdownFormulaBlocks.ForPandoc(markdownText).AsMemory(), token);
            }
            catch (IOException)
            {
                // Pandoc stopped reading before the end of the text, e.g., over an invalid argument. Its exit code and error output below tell why.
            }

            // Wait for the process to exit AND for streams to be fully read:
            await process.WaitForExitAsync(token);
            await outputTask;
            var error = await errorTask;

            if (process.ExitCode is not 0)
            {
                LOGGER.LogError("Pandoc failed with exit code {ProcessExitCode}: '{ErrorText}'", process.ExitCode, error);
                return false;
            }

            LOGGER.LogInformation("Pandoc conversion to {ExportFormat} successful.", format);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            LOGGER.LogInformation("The conversion to {ExportFormat} was canceled.", format);
            return false;
        }
        catch (Exception ex)
        {
            LOGGER.LogError(ex, "Error during {ExportFormat} conversion.", format);
            return false;
        }
    }

    private static void Stop(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception)
        {
            // Pandoc may have ended by itself in the meantime:
            LOGGER.LogDebug(exception, "Pandoc could not be stopped.");
        }
    }

    /// <summary>
    /// Puts the call of Pandoc together. Pandoc reads the text from its standard input, so the text needs no temporary file.
    /// </summary>
    /// <param name="rustService">The Rust service, used to build the Pandoc call.</param>
    /// <param name="filter">The filter which keeps the document from loading what the text names.</param>
    /// <param name="targetFilePath">Where to write the document.</param>
    /// <param name="format">The format to write.</param>
    /// <returns>The call.</returns>
    internal static async Task<PandocPreparedProcess> PrepareAsync(RustService rustService, PandocExportFilter filter, string targetFilePath, FileExportFormat format)
    {
        var pandocBuilder = PandocProcessBuilder
            .Create()
            .UseStandaloneMode()
            .WithInputFormat("gfm+emoji+tex_math_dollars")
            .WithOutputFormat(format.PandocOutputFormat)
            .WithOutputFile(Path.GetFullPath(targetFilePath))
            .WithLuaFilter(filter.FilePath)
            .WithStandardInput();

        //
        // The document is named after the file it is written to. Set as metadata, the name
        // reaches the page as a string which Pandoc escapes; only a file named true or false
        // is read as a switch, and the page gets the title Pandoc falls back to.
        //
        if (format.NeedsPageTitle)
            pandocBuilder.AddArgument("-M").AddArgument($"pagetitle={Path.GetFileNameWithoutExtension(targetFilePath)}");

        // Every browser draws MathML itself, so the page needs no script for its formulas. Without it, Pandoc writes a fraction as the text \frac{1}{2}:
        if (format is FileExportFormat.HTML)
            pandocBuilder.AddArgument("--mathml");

        return await pandocBuilder.BuildAsync(rustService);
    }
}
