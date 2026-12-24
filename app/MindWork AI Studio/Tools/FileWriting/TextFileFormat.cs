using System.Text;

using AIStudio.Tools.Rust;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// How the text of a file is written, by the name of the file.
/// </summary>
/// <remarks>
/// The same as when the user exports a table or a code block, see FileExportFormatExtensions and SourceCodeLanguage: Excel
/// and Windows PowerShell garble every umlaut without a byte order mark, and the command prompt of Windows misses jump
/// labels without its own line endings.
/// </remarks>
/// <param name="Encoding">The encoding of the file, always UTF-8, with a byte order mark where the programs need one.</param>
/// <param name="NeedsWindowsLineEndings">Whether the lines have to end with CR LF.</param>
/// <param name="IsTable">Whether a spreadsheet opens the file and would compute a field which starts like a formula.</param>
internal sealed record TextFileFormat(Encoding Encoding, bool NeedsWindowsLineEndings, bool IsTable)
{
    /// <summary>
    /// Finds the format of a file.
    /// </summary>
    /// <remarks>
    /// Where the path leads through a link to a file of another name, programs may open the file under either name, so
    /// both count.
    /// </remarks>
    /// <param name="target">The file.</param>
    public static TextFileFormat Of(FileWriteTarget target)
    {
        string[] extensions = [ExtensionOf(target.FullPath), ExtensionOf(target.PhysicalPath)];
        if (extensions.Any(extension => FileTypes.IsAllowedExtension(extension, FileTypes.TABULAR)))
            return new(FileExportFormat.CSV.FileEncoding, false, true);

        var languages = extensions.Select(LanguageOf).ToList();
        var encoding = languages.Any(language => language.NeedsByteOrderMark) ? FileExportFormat.CSV.FileEncoding : FileExportFormat.MARKDOWN.FileEncoding;
        return new(encoding, languages.Any(language => language.NeedsWindowsLineEndings), false);
    }

    /// <summary>
    /// The text as it goes into the file: with the line endings the file needs, and without anything a spreadsheet would compute.
    /// </summary>
    /// <param name="text">The text, as the model wrote it.</param>
    public string Prepare(string text) => this.IsTable ? CsvWriter.GuardFormulas(text) : this.WithLineEndings(text);

    /// <summary>
    /// The text to add to a file which holds one already, prepared as by Prepare.
    /// </summary>
    /// <param name="text">The text, as the model wrote it.</param>
    /// <param name="end">How the file ends.</param>
    public string PrepareToFollow(string text, CsvTextEnd end) => this.IsTable ? end.Continue(text) : this.WithLineEndings(text);

    private string WithLineEndings(string text) => this.NeedsWindowsLineEndings ? text.ReplaceLineEndings("\r\n") : text;

    private static string ExtensionOf(string path) => Path.GetExtension(path).TrimStart('.');

    private static SourceCodeLanguage LanguageOf(string extension) => extension.ToLowerInvariant() switch
    {
        // Modules of PowerShell, which no code block names:
        "psm1" or "psd1" => SourceCodeLanguages.FromCodeFenceLanguage("ps1"),
        _ => SourceCodeLanguages.FromCodeFenceLanguage(extension),
    };
}