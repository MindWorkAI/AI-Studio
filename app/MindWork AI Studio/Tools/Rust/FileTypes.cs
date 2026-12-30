using AIStudio.Tools.DataBackup;
using AIStudio.Tools.PluginSystem;

// ReSharper disable MemberCanBePrivate.Global

namespace AIStudio.Tools.Rust;

/// <summary>
/// Central definition of supported file types with parent/child relationships and helpers
/// to build extension whitelists (e.g., for file pickers or validation).
/// </summary>
public static class FileTypes
{
    private static string TB(string fallbackEn) => I18N.I.T(fallbackEn, typeof(FileTypes).Namespace, nameof(FileTypes));
    
    public static readonly FileTypeFilter SOURCE_LIKE_FILE_NAMES = FileTypeFilter.ByFileName(TB("Source like"),
        "Dockerfile", "Containerfile", "Jenkinsfile", "Makefile", "GNUmakefile", "Procfile", "Vagrantfile",
        "Tiltfile", "Justfile", "Brewfile", "Caddyfile", "Gemfile", "Podfile", "Fastfile", "Appfile", "Rakefile", "Dangerfile",
        "BUILD", "WORKSPACE", "BUCK");

    public static readonly FileTypeFilter SOURCE_LIKE_FILE_NAME_PREFIXES = FileTypeFilter.ByFileNamePrefix(TB("Source like prefix"),
        "Dockerfile", "Containerfile", "Jenkinsfile", "Procfile", "Caddyfile");
    
    // Source code hierarchy: SourceCode -> (.NET, Java, Python, Web, C/C++, Config, ...)
    public static readonly FileTypeFilter DOTNET     = FileTypeFilter.Leaf(".NET", "cs", "razor", "vb", "fs", "aspx", "cshtml", "csproj");
    public static readonly FileTypeFilter JAVA       = FileTypeFilter.Leaf("Java", "java");
    public static readonly FileTypeFilter PYTHON     = FileTypeFilter.Leaf("Python", "py");
    public static readonly FileTypeFilter JAVASCRIPT = FileTypeFilter.Leaf("JavaScript/TypeScript", "js", "ts");
    public static readonly FileTypeFilter CFAMILY    = FileTypeFilter.Leaf("C/C++", "c", "cpp", "h", "hpp");
    public static readonly FileTypeFilter RUBY       = FileTypeFilter.Leaf("Ruby", "rb");
    public static readonly FileTypeFilter GO         = FileTypeFilter.Leaf("Go", "go");
    public static readonly FileTypeFilter RUST       = FileTypeFilter.Leaf("Rust", "rs");
    public static readonly FileTypeFilter LUA        = FileTypeFilter.Leaf("Lua", "lua");
    public static readonly FileTypeFilter PHP        = FileTypeFilter.Leaf("PHP", "php");
    public static readonly FileTypeFilter HTML       = FileTypeFilter.Leaf("HTML", "html", "htm");
    public static readonly FileTypeFilter CSS        = FileTypeFilter.Leaf("CSS", "css");
    public static readonly FileTypeFilter WEB        = FileTypeFilter.Parent("HTML/CSS", HTML, CSS);

    /// <summary>
    /// Gets the standalone HTML filter used for visual briefing import and export.
    /// </summary>
    public static readonly FileTypeFilter VISUAL_BRIEFING_HTML = FileTypeFilter.Leaf(TB("Visual briefing"), "html");

    // Only the canonical extension, without the legacy ".htm": this is what we write when
    // exporting, whereas the HTML family above is what we accept when reading.
    public static readonly FileTypeFilter HTML_DOCUMENT = FileTypeFilter.Leaf("HTML", "html");
    public static readonly FileTypeFilter APP        = FileTypeFilter.Leaf("Swift/Kotlin", "swift", "kt");
    public static readonly FileTypeFilter SHELL      = FileTypeFilter.Leaf("Shell", "sh", "bash", "zsh");
    public static readonly FileTypeFilter LOG        = FileTypeFilter.Leaf("Log", "log");
    public static readonly FileTypeFilter JSON       = FileTypeFilter.Leaf("JSON", "json");
    public static readonly FileTypeFilter XML        = FileTypeFilter.Leaf("XML", "xml");
    public static readonly FileTypeFilter YAML       = FileTypeFilter.Leaf("YAML", "yaml", "yml");
    public static readonly FileTypeFilter CONFIG     = FileTypeFilter.Leaf(TB("Config"), "ini", "cfg", "toml", "plist");

    public static readonly FileTypeFilter SOURCE_CODE = FileTypeFilter.Parent(TB("Source Code"),
        DOTNET, JAVA, PYTHON, JAVASCRIPT, CFAMILY, RUBY, GO, RUST, LUA, PHP, WEB, APP, SHELL, LOG, JSON, XML, YAML, CONFIG, SOURCE_LIKE_FILE_NAMES, SOURCE_LIKE_FILE_NAME_PREFIXES);

    // Document hierarchy
    public static readonly FileTypeFilter PDF         = FileTypeFilter.Leaf("PDF", "pdf");
    public static readonly FileTypeFilter MARKDOWN    = FileTypeFilter.Leaf("Markdown", "md");

    /// <summary>
    /// Text whose file name or extension is not known in advance, such as LICENSE or main.tf.
    /// </summary>
    /// <remarks>
    /// It is recognized by its content, cf. ReadableTextDetection, and therefore names no extension:
    /// in a filter of the native file picker, only the extensions of the other types count. The
    /// runtime's text reader has the final say when it extracts the text.
    /// </remarks>
    public static readonly FileTypeFilter READABLE_TEXT = FileTypeFilter.Leaf(TB("Readable text"));

    public static readonly FileTypeFilter TEXT        = FileTypeFilter.Composite(TB("Text"), ["txt", "md", "rtf"], READABLE_TEXT);

    public static readonly FileTypeFilter TABULAR     = FileTypeFilter.Leaf(TB("Tabular text"), "csv", "tsv");
    public static readonly FileTypeFilter CSV         = FileTypeFilter.Leaf("CSV", "csv");
    public static readonly FileTypeFilter TSV         = FileTypeFilter.Leaf("TSV", "tsv");
    public static readonly FileTypeFilter MS_WORD     = FileTypeFilter.Leaf("Microsoft Word", "docx");
    public static readonly FileTypeFilter ODT         = FileTypeFilter.Leaf("OpenDocument Text", "odt");
    public static readonly FileTypeFilter WORD        = FileTypeFilter.Parent("Word", ODT, MS_WORD);
    public static readonly FileTypeFilter EXCEL       = FileTypeFilter.Leaf("Excel", "xls", "xlsx", "xlsm", "xlsb", "xla", "xlam");
    public static readonly FileTypeFilter MS_EXCEL    = FileTypeFilter.Leaf("Microsoft Excel", "xlsx");
    public static readonly FileTypeFilter ODS         = FileTypeFilter.Leaf("OpenDocument Spreadsheet", "ods");
    public static readonly FileTypeFilter SPREADSHEET = FileTypeFilter.Parent(TB("Spreadsheet"), EXCEL, ODS);

    // The legacy binary ".ppt" is missing on purpose: AI Studio has no reader for it, so offering
    // it would only let users attach a file which cannot be read.
    public static readonly FileTypeFilter POWER_POINT = FileTypeFilter.Leaf("PowerPoint", "pptx", "odp");

    // Only the sections of a notebook carry its pages. The table of contents (".onetoc2") holds none,
    // and a package (".onepkg") would have to be unpacked into memory as a whole.
    public static readonly FileTypeFilter ONENOTE     = FileTypeFilter.Leaf("OneNote", "one");
    public static readonly FileTypeFilter MAIL       = FileTypeFilter.Leaf(TB("Mail"), "eml", "msg", "mbox");
    public static readonly FileTypeFilter LATEX       = FileTypeFilter.Leaf("LaTeX", "tex", "bib", "sty", "cls", "log");

    // Only the LaTeX document itself, without the auxiliary files of the LaTeX family: this is
    // what we write when exporting, whereas the family above is what we accept when reading.
    public static readonly FileTypeFilter TEX         = FileTypeFilter.Leaf("LaTeX", "tex");

    // What the Slide Assistant takes its layouts from, and what it writes:
    public static readonly FileTypeFilter POWER_POINT_TEMPLATE     = FileTypeFilter.Leaf(TB("PowerPoint template"), "pptx", "potx");
    public static readonly FileTypeFilter POWER_POINT_PRESENTATION = FileTypeFilter.Leaf("PowerPoint", "pptx");

    // What a document template can be: a Word template, into which a document is exported, or a
    // PowerPoint template, whose layouts the Slide Assistant plans for. Each kind of template serves
    // the documents of its own kind, so a new kind, e.g., an OpenDocument template, joins
    // DOCUMENT_TEMPLATE as a child once something uses it:
    public static readonly FileTypeFilter MS_WORD_TEMPLATE = FileTypeFilter.Leaf("Microsoft Word", "docx", "dotx");
    public static readonly FileTypeFilter DOCUMENT_TEMPLATE  = FileTypeFilter.Parent(TB("Document template"), MS_WORD_TEMPLATE, POWER_POINT_TEMPLATE);

    public static readonly FileTypeFilter OFFICE_FILES = FileTypeFilter.Parent(TB("Office Files"),
        WORD, SPREADSHEET, POWER_POINT, ONENOTE, PDF);
    public static readonly FileTypeFilter DOCUMENT     = FileTypeFilter.Parent(TB("Document"),
        TEXT, TABULAR, OFFICE_FILES, SOURCE_CODE, LATEX);

    // Media hierarchy
    public static readonly FileTypeFilter IMAGE = FileTypeFilter.Leaf(TB("Image"),
        "jpg", "jpeg", "png", "gif", "bmp", "tif", "tiff", "svg", "webp", "heic", "avif");

    /// <summary>
    /// The image formats AI Studio can prepare for a model.
    /// </summary>
    /// <remarks>
    /// These are the formats the runtime decodes before it sends an image to a model as JPEG or
    /// PNG, see prepare_image_for_model in runtime/src/image.rs. Other images, such as HEIC, AVIF,
    /// or SVG, cannot go to a model at all. The default file patterns of the batch processing
    /// assistant list the same formats, see DataBatchProcessing.DEFAULT_FILE_PATTERNS.
    /// </remarks>
    public static readonly FileTypeFilter MODEL_IMAGE = FileTypeFilter.Leaf(TB("Image for AI models"),
        "jpg", "jpeg", "png", "webp", "gif", "bmp", "tif", "tiff");

    /// <summary>
    /// Gets the prototype visual-asset image formats.
    /// </summary>
    public static readonly FileTypeFilter VISUAL_BRIEFING_IMAGE = FileTypeFilter.Leaf(TB("Visual briefing image"),
        "jpg", "jpeg", "png", "webp");

    /// <summary>
    /// The picture formats the Slide Assistant can put on a slide.
    /// </summary>
    /// <remarks>
    /// The runtime hands the PowerPoint writer pictures in these formats only, see
    /// prepare_image in runtime/src/image.rs, and every version of PowerPoint shows them.
    /// </remarks>
    public static readonly FileTypeFilter SLIDE_PICTURE = FileTypeFilter.Leaf(TB("Picture for slides"),
        "jpg", "jpeg", "png");
    public static readonly FileTypeFilter AUDIO = FileTypeFilter.Leaf(TB("Audio"),
        "mp3", "wav", "wave", "aac", "flac", "ogg", "opus", "m4a", "m4b", "wma", "alac", "aif", "aiff", "caf");
    public static readonly FileTypeFilter VIDEO = FileTypeFilter.Leaf(TB("Video"),
        "mp4", "m4v", "avi", "mkv", "mov", "wmv", "flv", "webm");

    public static readonly FileTypeFilter MEDIA = FileTypeFilter.Parent(TB("Media"), IMAGE, AUDIO, VIDEO);

    // Other standalone types
    public static readonly FileTypeFilter CERTIFICATE_BUNDLE = FileTypeFilter.Leaf(TB("Certificate bundle"), "pem", "crt", "cer");
    public static readonly FileTypeFilter EXECUTABLES = FileTypeFilter.Leaf(TB("Executable"), "exe", "app", "bin", "appimage");
    public static readonly FileTypeFilter SHORTCUT = FileTypeFilter.Leaf(TB("Shortcut"), "lnk");
    public static readonly FileTypeFilter PLUGIN_ARCHIVE = FileTypeFilter.Leaf(TB("Plugin archive"), PluginArchive.PLUGIN_FILE_EXTENSION.TrimStart('.'), "zip");
    public static readonly FileTypeFilter BACKUP_ARCHIVE = FileTypeFilter.Leaf(TB("AI Studio backup"), DataBackupFormat.FILE_EXTENSION.TrimStart('.'), "zip");
    
    /// <summary>
    /// The file types AI Studio converts using Pandoc.
    /// </summary>
    /// <remarks>
    /// This is not a user-selectable type, it mirrors the formats the Rust runtime hands to
    /// Pandoc. Every other document type is read by the runtime itself, so it must never depend
    /// on a Pandoc installation. Word and OpenDocument text files (.docx, .odt) used to be listed
    /// here as well; the runtime reads them on its own now. The name is not localized because it
    /// is never shown.
    /// </remarks>
    private static readonly FileTypeFilter PANDOC_CONVERTED = FileTypeFilter.Leaf("Pandoc conversion", "html", "htm");

    /// <summary>
    /// Determines whether reading the given file needs Pandoc.
    /// </summary>
    /// <param name="filePath">The path of the file to check.</param>
    /// <returns>True, when reading the file needs Pandoc.</returns>
    public static bool RequiresPandoc(string filePath) => IsAllowedPath(filePath, PANDOC_CONVERTED);

    /// <summary>
    /// Turns the given file types into the one flat filter a native file dialog takes.
    /// </summary>
    /// <remarks>
    /// The filter holds the extensions of all given types and of their children. It is named after
    /// the type when there is only one. Files recognized by their name or content only, such as
    /// Dockerfile or LICENSE, cannot be expressed by extension: the dialog does not offer them once
    /// other types narrow the list, whereas drag and drop accepts them. When no extension remains at
    /// all, there is no filter, the dialog shows every file, and the caller checks the selection
    /// with IsAllowedPath.
    /// </remarks>
    /// <param name="types">The file types to show, or none for all files.</param>
    /// <returns>The filter, or null when the dialog should show all files.</returns>
    public static FileDialogFilter? ToFileDialogFilter(params FileTypeFilter[]? types)
    {
        if (types == null || types.Length == 0)
            return null;

        var extensions = OnlyAllowTypes(types);
        if (extensions.Length == 0)
            return null;

        return new FileDialogFilter(types.Length == 1 ? types[0].FilterName : TB("Custom"), extensions);
    }
    
    public static string[] OnlyAllowTypes(params FileTypeFilter[] types)
    {
        if (types.Length == 0)
            return [];

        return types
            .SelectMany(t => t.FlattenExtensions())
            .Select(ext => ext.ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static bool IsAllowedExtension(string extension, params FileTypeFilter[]? types)
    {
        if (types == null || types.Length == 0 || string.IsNullOrWhiteSpace(extension))
            return false;

        return OnlyAllowTypes(types).Contains(extension.TrimStart('.'), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Validates a file path against the provided filters.
    /// Supports extension-based matching, source-like file names (e.g. Dockerfile), and readable
    /// text recognized directly from file contents.
    /// </summary>
    /// <remarks>
    /// When a filter holds READABLE_TEXT and neither the extension nor the file name matches, this
    /// reads up to the first 8 KB of the file, cf. ReadableTextDetection. TEXT and DOCUMENT hold it.
    /// </remarks>
    public static bool IsAllowedPath(string filePath, params FileTypeFilter[]? types)
    {
        if (types == null || types.Length == 0 || string.IsNullOrWhiteSpace(filePath))
            return false;

        var extension = Path.GetExtension(filePath).TrimStart('.');
        if (IsAllowedExtension(extension, types))
            return true;

        var fileName = Path.GetFileName(filePath);
        if (string.IsNullOrWhiteSpace(fileName))
            return false;

        if (types.SelectMany(t => t.FlattenFileNames()).Contains(fileName, StringComparer.OrdinalIgnoreCase))
            return true;

        if (types.SelectMany(t => t.FlattenFileNamePrefixes()).Any(prefix => fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            return true;

        if (types.Any(type => type.ContainsType(READABLE_TEXT)) && ReadableTextDetection.IsReadableTextFile(filePath))
            return true;
        
        return false;
    }
}
