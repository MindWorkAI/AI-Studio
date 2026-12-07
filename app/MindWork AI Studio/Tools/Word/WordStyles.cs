using DocumentFormat.OpenXml.Packaging;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Finds the styles of a Word template which the converted content uses, and adds those it lacks.
/// </summary>
/// <remarks>
/// A style is found by the name Word gives its built-in styles, e.g., "heading 1", rather than by
/// its ID: the ID depends on the language of the Word which saved the template, so that a German
/// Word stores the first heading as "berschrift1", whereas the name stays the same in every
/// language. The ID serves only as a second guess, for files of programs which write no names.
///
/// When the template lacks a style, a plain definition of it is added, much as Pandoc does with a
/// reference document. Apart from these, the content carries no formatting of its own, so that the
/// design of the template applies to all of it.
/// </remarks>
internal sealed class WordStyles
{
    /// <summary>
    /// The font sizes of the headings which a template lacks, in half points: 16 pt down to 11 pt.
    /// </summary>
    private static readonly string[] HEADING_FONT_SIZES = ["32", "28", "26", "24", "22", "22"];

    private readonly W.Styles styles;
    private readonly string? defaultParagraphStyleId;
    private readonly string? defaultTableStyleId;
    private readonly Dictionary<string, string> idsByName = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The IDs of the styles added because the template lacks them.
    /// </summary>
    private readonly HashSet<string> addedIds = new(StringComparer.OrdinalIgnoreCase);

    private WordStyles(W.Styles styles, string? defaultTableStyleId)
    {
        this.styles = styles;
        this.defaultTableStyleId = defaultTableStyleId;
        var defaultParagraphStyle = styles.Elements<W.Style>().FirstOrDefault(style => style.StyleType is "paragraph" && style.Default?.Value is true);
        this.defaultParagraphStyleId = defaultParagraphStyle?.StyleId?.Value;
        this.LeavesNoSpaceAfterParagraphs = LeavesNoSpaceAfter(defaultParagraphStyle?.StyleParagraphProperties?.SpacingBetweenLines, styles.DocDefaults?.ParagraphPropertiesDefault?.ParagraphPropertiesBaseStyle?.SpacingBetweenLines);
    }

    /// <summary>
    /// Whether a paragraph of the default style leaves no space below itself.
    /// </summary>
    /// <remarks>
    /// Templates which set their text tightly, e.g., with an exact line height, separate their
    /// paragraphs with empty ones instead; MarkdownWordConverter does the same then.
    /// </remarks>
    public bool LeavesNoSpaceAfterParagraphs { get; }

    /// <summary>
    /// Reads the styles of a document, and adds a part for them when it has none.
    /// </summary>
    /// <param name="mainPart">The main part of the document.</param>
    /// <returns>The styles.</returns>
    public static WordStyles Of(MainDocumentPart mainPart)
    {
        var stylesPart = mainPart.StyleDefinitionsPart ?? mainPart.AddNewPart<StyleDefinitionsPart>();
        var defaultTableStyleId = mainPart.DocumentSettingsPart?.Settings?.GetFirstChild<W.DefaultTableStyle>()?.Val?.Value;
        return new WordStyles(stylesPart.Styles ??= new W.Styles(), defaultTableStyleId);
    }

    /// <summary>
    /// Returns the ID of the paragraph style of a heading.
    /// </summary>
    /// <remarks>
    /// A heading level the template lacks looks like the nearest one above it which the template
    /// has, so that it fits the design: a template with a first level in 11 pt would look odd with a
    /// second level in 14 pt. When the template numbers that heading, e.g., its chapters, the added
    /// level is numbered as many levels deeper, e.g., 1.1 below chapter 1; it would otherwise inherit
    /// the level of the numbering as well and count as a chapter of its own. Only a template without
    /// any heading gets plain definitions which step down in size.
    /// </remarks>
    /// <param name="level">The level of the heading, from 1 to 6.</param>
    /// <returns>The ID of the style.</returns>
    public string HeadingOf(int level)
    {
        level = Math.Clamp(level, 1, HEADING_FONT_SIZES.Length);
        return this.IdOf("paragraph", $"heading {level}", () => this.TemplateHeadingAbove(level) is { } headingAbove ? new W.Style
        {
            StyleName = new W.StyleName { Val = $"heading {level}" },
            BasedOn = new W.BasedOn { Val = headingAbove.StyleId },
            NextParagraphStyle = this.DefaultParagraphNext(),
            UIPriority = new W.UIPriority { Val = 9 },
            PrimaryStyle = new W.PrimaryStyle(),
            StyleParagraphProperties = new W.StyleParagraphProperties
            {
                NumberingProperties = this.NumberingBelow(headingAbove, level),
                OutlineLevel = new W.OutlineLevel { Val = level - 1 },
            },
        } : new W.Style
        {
            StyleName = new W.StyleName { Val = $"heading {level}" },
            BasedOn = this.DefaultParagraphBase(),
            NextParagraphStyle = this.DefaultParagraphNext(),
            UIPriority = new W.UIPriority { Val = 9 },
            PrimaryStyle = new W.PrimaryStyle(),
            StyleParagraphProperties = new W.StyleParagraphProperties
            {
                KeepNext = new W.KeepNext(),
                KeepLines = new W.KeepLines(),
                SpacingBetweenLines = new W.SpacingBetweenLines { Before = "240", After = "60" },
                OutlineLevel = new W.OutlineLevel { Val = level - 1 },
            },
            StyleRunProperties = new W.StyleRunProperties
            {
                Bold = new W.Bold(),
                FontSize = new W.FontSize { Val = HEADING_FONT_SIZES[level - 1] },
                FontSizeComplexScript = new W.FontSizeComplexScript { Val = HEADING_FONT_SIZES[level - 1] },
            },
        });
    }

    /// <summary>
    /// Makes a paragraph after a heading or a quotation take the default style of the template again.
    /// </summary>
    /// <returns>The reference to the default paragraph style; null when the template has none.</returns>
    private W.NextParagraphStyle? DefaultParagraphNext() => this.defaultParagraphStyleId is { } id ? new W.NextParagraphStyle { Val = id } : null;

    /// <summary>
    /// Makes a style which the template lacks build on the default paragraph style of the template, e.g., its font.
    /// </summary>
    /// <returns>The reference to the default paragraph style; null when the template has none.</returns>
    private W.BasedOn? DefaultParagraphBase() => this.defaultParagraphStyleId is { } id ? new W.BasedOn { Val = id } : null;

    /// <summary>
    /// Returns the nearest heading above the given level which the template itself defines.
    /// </summary>
    /// <param name="level">The level of the heading.</param>
    /// <returns>The style and its level; null when the template defines no heading above the level.</returns>
    private TemplateHeading? TemplateHeadingAbove(int level)
    {
        for (var above = level - 1; above >= 1; above--)
            if (this.FindId("paragraph", $"heading {above}") is { } id && !this.addedIds.Contains(id))
                return new(id, above);

        return null;
    }

    /// <summary>
    /// Returns the numbering of a heading level the template lacks, as many levels deeper as it is below the heading of the template.
    /// </summary>
    /// <param name="headingAbove">The heading of the template which the added level looks like.</param>
    /// <param name="level">The level of the added heading.</param>
    /// <returns>The numbering; null when the template does not number that heading.</returns>
    private W.NumberingProperties? NumberingBelow(TemplateHeading headingAbove, int level)
    {
        var numbering = this.ParagraphStyleOf(headingAbove.StyleId)?.StyleParagraphProperties?.NumberingProperties;
        if (numbering?.NumberingId?.Val?.Value is not (> 0 and var instance))
            return null;

        var numberingLevel = (numbering.NumberingLevelReference?.Val?.Value ?? 0) + level - headingAbove.Level;
        return new W.NumberingProperties
        {
            NumberingLevelReference = new W.NumberingLevelReference { Val = Math.Min(numberingLevel, WordNumbering.LEVELS - 1) },
            NumberingId = new W.NumberingId { Val = instance },
        };
    }

    /// <summary>
    /// The ID of the character style of a link.
    /// </summary>
    public string Hyperlink => this.IdOf("character", "Hyperlink", () => new W.Style
    {
        StyleName = new W.StyleName { Val = "Hyperlink" },
        UIPriority = new W.UIPriority { Val = 99 },
        UnhideWhenUsed = new W.UnhideWhenUsed(),
        StyleRunProperties = new W.StyleRunProperties
        {
            Color = new W.Color { Val = "0563C1", ThemeColor = W.ThemeColorValues.Hyperlink },
            Underline = new W.Underline { Val = W.UnderlineValues.Single },
        },
    });

    /// <summary>
    /// The ID of the character style of code within a line of text.
    /// </summary>
    public string InlineCode => this.IdOf("character", "HTML Code", () => new W.Style
    {
        StyleName = new W.StyleName { Val = "HTML Code" },
        UIPriority = new W.UIPriority { Val = 99 },
        UnhideWhenUsed = new W.UnhideWhenUsed(),
        StyleRunProperties = CodeRunProperties(),
    });

    /// <summary>
    /// The ID of the paragraph style of a block of code.
    /// </summary>
    public string CodeBlock => this.IdOf("paragraph", "HTML Preformatted", () => new W.Style
    {
        StyleName = new W.StyleName { Val = "HTML Preformatted" },
        BasedOn = this.DefaultParagraphBase(),
        UIPriority = new W.UIPriority { Val = 99 },
        UnhideWhenUsed = new W.UnhideWhenUsed(),
        StyleParagraphProperties = new W.StyleParagraphProperties
        {
            SpacingBetweenLines = new W.SpacingBetweenLines { After = "120" },
        },
        StyleRunProperties = CodeRunProperties(),
    });

    /// <summary>
    /// The ID of the paragraph style of the items of a list.
    /// </summary>
    public string ListParagraph => this.IdOf("paragraph", "List Paragraph", () => new W.Style
    {
        StyleName = new W.StyleName { Val = "List Paragraph" },
        BasedOn = this.DefaultParagraphBase(),
        UIPriority = new W.UIPriority { Val = 34 },
        PrimaryStyle = new W.PrimaryStyle(),
        StyleParagraphProperties = new W.StyleParagraphProperties
        {
            ContextualSpacing = new W.ContextualSpacing(),
            Indentation = new W.Indentation { Left = WordNumbers.Write(WordNumbering.IndentationOf(0)) },
        },
    });

    /// <summary>
    /// Returns the ID of the style Word keeps for the items of a list of the given kind.
    /// </summary>
    /// <param name="isOrdered">Whether the list counts its items rather than marking them with bullets.</param>
    /// <returns>The ID of "List Number" or "List Bullet"; null when the template has none.</returns>
    public string? DedicatedListStyleOf(bool isOrdered) => this.FindId("paragraph", isOrdered ? "List Number" : "List Bullet");

    /// <summary>
    /// Returns the numbering a paragraph style carries, e.g., the bullets of the organization which a
    /// template gives "List Paragraph".
    /// </summary>
    /// <param name="styleId">The ID of the paragraph style.</param>
    /// <returns>The ID of the numbering instance; null when the style carries none.</returns>
    public int? NumberingOf(string styleId) => this.ParagraphStyleOf(styleId)?.StyleParagraphProperties?.NumberingProperties?.NumberingId?.Val?.Value is > 0 and var id ? id : null;

    /// <summary>
    /// Returns the numbering a paragraph of a style shows, which the style carries itself or takes from the
    /// styles it is based on, e.g., the numbers of the chapters of a template.
    /// </summary>
    /// <remarks>
    /// A style which names the numbering 0 switches off what the styles it is based on carry.
    /// </remarks>
    /// <param name="styleId">The ID of the paragraph style.</param>
    /// <returns>The numbering; null when the paragraphs of the style carry none.</returns>
    public W.NumberingProperties? ShownNumberingOf(string styleId)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var style = this.ParagraphStyleOf(styleId); style?.StyleId?.Value is { } id && seen.Add(id); style = style.BasedOn?.Val?.Value is { } basedOn ? this.ParagraphStyleOf(basedOn) : null)
            if (style.StyleParagraphProperties?.NumberingProperties?.NumberingId?.Val?.Value is { } instance)
                return instance > 0 ? style.StyleParagraphProperties.NumberingProperties : null;

        return null;
    }

    /// <summary>
    /// Returns the indentation a paragraph style states itself, e.g., one with which "List Paragraph"
    /// of a template pulls its bullets out to the margin.
    /// </summary>
    /// <param name="styleId">The ID of the paragraph style.</param>
    /// <returns>The indentation; null when the style states none.</returns>
    public W.Indentation? IndentationOf(string styleId) => this.ParagraphStyleOf(styleId)?.StyleParagraphProperties?.Indentation;

    /// <summary>
    /// Finds the paragraph style of a heading level, without adding one the document lacks.
    /// </summary>
    /// <param name="level">The level of the heading, from 1 on.</param>
    /// <returns>The ID of the style; null when the document has no such style.</returns>
    public string? FindHeading(int level) => this.FindId("paragraph", $"heading {level}");

    /// <summary>
    /// Determines whether a paragraph style is one of the headings Word brings along, e.g., "heading 1".
    /// </summary>
    /// <param name="styleId">The ID of the paragraph style; null for the default style.</param>
    public bool IsHeading(string? styleId) => styleId is not null && this.ParagraphStyleOf(styleId)?.StyleName?.Val?.Value is { } name && name.StartsWith("heading ", StringComparison.OrdinalIgnoreCase);

    private W.Style? ParagraphStyleOf(string styleId) => this.styles.Elements<W.Style>().FirstOrDefault(candidate => candidate.StyleId?.Value == styleId && candidate.StyleType is "paragraph");

    /// <summary>
    /// The ID of the paragraph style of a title, e.g., in a box on the first page; null when the template has none.
    /// </summary>
    public string? Title => this.FindId("paragraph", "Title");

    /// <summary>
    /// The ID of the paragraph style of a subtitle; null when the template has none.
    /// </summary>
    public string? Subtitle => this.FindId("paragraph", "Subtitle");

    /// <summary>
    /// The ID of the paragraph style of a quotation.
    /// </summary>
    public string Quote => this.IdOf("paragraph", "Quote", () => new W.Style
    {
        StyleName = new W.StyleName { Val = "Quote" },
        BasedOn = this.DefaultParagraphBase(),
        NextParagraphStyle = this.DefaultParagraphNext(),
        UIPriority = new W.UIPriority { Val = 29 },
        PrimaryStyle = new W.PrimaryStyle(),
        StyleParagraphProperties = new W.StyleParagraphProperties
        {
            Indentation = new W.Indentation { Left = "864", Right = "864" },
        },
        StyleRunProperties = new W.StyleRunProperties { Italic = new W.Italic() },
    });

    /// <summary>
    /// The ID of the table style: the one the template names for new tables, otherwise the plain
    /// grid which Word offers first.
    /// </summary>
    public string Table => this.defaultTableStyleId is { } defaultId && this.styles.Elements<W.Style>().Any(style => style.StyleType is "table" && style.StyleId?.Value == defaultId)
        ? defaultId
        : this.IdOf("table", "Table Grid", () => new W.Style
        {
            StyleName = new W.StyleName { Val = "Table Grid" },
            UIPriority = new W.UIPriority { Val = 39 },
            StyleParagraphProperties = new W.StyleParagraphProperties
            {
                SpacingBetweenLines = new W.SpacingBetweenLines { After = "0" },
            },
            StyleTableProperties = new W.StyleTableProperties
            {
                TableBorders = new W.TableBorders
                {
                    TopBorder = new W.TopBorder { Val = W.BorderValues.Single, Size = 4U, Space = 0U, Color = "auto" },
                    LeftBorder = new W.LeftBorder { Val = W.BorderValues.Single, Size = 4U, Space = 0U, Color = "auto" },
                    BottomBorder = new W.BottomBorder { Val = W.BorderValues.Single, Size = 4U, Space = 0U, Color = "auto" },
                    RightBorder = new W.RightBorder { Val = W.BorderValues.Single, Size = 4U, Space = 0U, Color = "auto" },
                    InsideHorizontalBorder = new W.InsideHorizontalBorder { Val = W.BorderValues.Single, Size = 4U, Space = 0U, Color = "auto" },
                    InsideVerticalBorder = new W.InsideVerticalBorder { Val = W.BorderValues.Single, Size = 4U, Space = 0U, Color = "auto" },
                },
            },
        });

    /// <summary>
    /// The look of code which the template lacks a style for: 10 pt in a font with letters of one width.
    /// </summary>
    private static W.StyleRunProperties CodeRunProperties() => new()
    {
        RunFonts = new W.RunFonts { Ascii = "Courier New", HighAnsi = "Courier New", ComplexScript = "Courier New" },
        FontSize = new W.FontSize { Val = "20" },
        FontSizeComplexScript = new W.FontSizeComplexScript { Val = "20" },
    };

    /// <summary>
    /// Finds a style by its name, and adds it when the template lacks it.
    /// </summary>
    /// <param name="type">The type of the style as the file states it: "paragraph", "character", or "table".</param>
    /// <param name="name">The name of the built-in style, as Word stores it.</param>
    /// <param name="createStyle">Creates a plain definition of the style, without type and ID.</param>
    /// <returns>The ID of the style.</returns>
    private string IdOf(string type, string name, Func<W.Style> createStyle)
    {
        if (this.FindId(type, name) is { } existingId)
            return existingId;

        var style = createStyle();
        style.Type = type switch
        {
            "character" => W.StyleValues.Character,
            "table" => W.StyleValues.Table,

            _ => W.StyleValues.Paragraph,
        };

        var addedId = this.UnusedId(IdFrom(name));
        style.StyleId = addedId;
        this.styles.Append(style);
        this.addedIds.Add(addedId);
        this.idsByName[$"{type}:{name}"] = addedId;
        return addedId;
    }

    /// <summary>
    /// Finds a style by its name.
    /// </summary>
    /// <param name="type">The type of the style as the file states it: "paragraph", "character", or "table".</param>
    /// <param name="name">The name of the built-in style, as Word stores it.</param>
    /// <returns>The ID of the style; null when the document has no such style.</returns>
    private string? FindId(string type, string name)
    {
        var key = $"{type}:{name}";
        if (this.idsByName.TryGetValue(key, out var id))
            return id;

        var candidates = this.styles.Elements<W.Style>().Where(candidate => candidate.StyleType == type && candidate.StyleId?.Value is not null).ToList();
        var guessedId = IdFrom(name);
        var found = candidates.FirstOrDefault(candidate => string.Equals(candidate.StyleName?.Val?.Value, name, StringComparison.OrdinalIgnoreCase))
                    ?? candidates.FirstOrDefault(candidate => string.Equals(candidate.StyleId!.Value, guessedId, StringComparison.OrdinalIgnoreCase));

        if (found is null)
            return null;

        id = found.StyleId!.Value!;
        this.idsByName[key] = id;
        return id;
    }

    /// <summary>
    /// Determines whether spacing leaves no space after a paragraph.
    /// </summary>
    /// <remarks>
    /// The default style states only what differs from the defaults of the document, so each
    /// value it lacks comes from there. Without any value, Word leaves no space.
    /// </remarks>
    /// <param name="own">The spacing of the default paragraph style; null when it states none.</param>
    /// <param name="defaults">The spacing of the defaults of the document; null when they state none.</param>
    /// <returns>True, when a paragraph of the default style leaves no space below itself.</returns>
    private static bool LeavesNoSpaceAfter(W.SpacingBetweenLines? own, W.SpacingBetweenLines? defaults)
    {
        var after = own?.After?.Value ?? defaults?.After?.Value;
        var afterLines = own?.AfterLines?.Value ?? defaults?.AfterLines?.Value;
        var afterAutomatically = own?.AfterAutoSpacing?.Value ?? defaults?.AfterAutoSpacing?.Value;
        return afterAutomatically is not true && afterLines is null or <= 0 && (!WordNumbers.TryRead(after, out var twips) || twips <= 0);
    }

    /// <summary>
    /// Returns an ID no style of the document uses yet.
    /// </summary>
    /// <param name="wantedId">The ID the style would get in an English Word.</param>
    /// <returns>The wanted ID, or the wanted ID with a number when another style uses it already.</returns>
    private string UnusedId(string wantedId)
    {
        var usedIds = this.styles.Elements<W.Style>()
            .Select(style => style.StyleId?.Value)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var id = wantedId;
        for (var number = 2; usedIds.Contains(id); number++)
            id = $"{wantedId}{number}";

        return id;
    }

    /// <summary>
    /// Returns the ID an English Word gives a built-in style: its name without spaces, starting
    /// with a capital letter, e.g., "Heading1" for "heading 1".
    /// </summary>
    private static string IdFrom(string name)
    {
        var id = name.Replace(" ", string.Empty);
        return id.Length is 0 ? id : $"{char.ToUpperInvariant(id[0])}{id[1..]}";
    }

    /// <summary>
    /// A heading style which the template itself defines.
    /// </summary>
    /// <param name="StyleId">The ID of the style.</param>
    /// <param name="Level">The level of the heading, from 1 on.</param>
    private readonly record struct TemplateHeading(string StyleId, int Level);
}