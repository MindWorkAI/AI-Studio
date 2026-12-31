using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.RAG;

public static class SourcePassageExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(SourcePassageExtensions).Namespace, nameof(SourcePassageExtensions));

    /// <param name="passage">The passage.</param>
    extension(SourcePassage passage)
    {
        /// <summary>
        /// Whether the passage comes from a transcript, e.g., of an audio or a video file.
        /// </summary>
        /// <value>True for a transcript.</value>
        public bool IsTranscript => passage.Type is RetrievalContentType.TEXT_TRANSCRIPT;

        /// <summary>
        /// Whether the passage holds the description of an image, which the AI received instead of the image.
        /// </summary>
        /// <remarks>
        /// An image which a data source found comes without a text: the AI was only told about it.
        /// </remarks>
        /// <value>True for a description, whether its text lies in the passage or in the provenance store.</value>
        public bool IsImageDescription => passage.Category is RetrievalContentCategory.IMAGE && (passage.Text.Length > 0 || passage.ProvenanceId is not null);

        /// <summary>
        /// What sort of content the passage is, as the provenance store files it.
        /// </summary>
        /// <remarks>
        /// Told by what the content is rather than by where it came from: a mail is a mail, whether a
        /// mailbox data source or a tool handed it over.
        /// </remarks>
        /// <value>The kind of its entry.</value>
        public ProvenanceKind ProvenanceKind => passage.Type switch
        {
            RetrievalContentType.TEXT_EMAIL => ProvenanceKind.MAIL,
            RetrievalContentType.TEXT_WEBSITE => ProvenanceKind.WEB_PAGE,
            _ => ProvenanceKind.DATA_SOURCE_PASSAGE,
        };

        /// <summary>
        /// Whether the passage holds texts which belong into the provenance store, see SourcePassage.ProvenanceId.
        /// </summary>
        /// <value>False once the texts are stored, and for a passage without any, such as an image.</value>
        public bool HoldsTextsToStore => passage.ProvenanceId is null && (passage.Text.Length > 0 || passage.SurroundingContent.Count > 0);

        /// <summary>
        /// Names where the passage is in its document, e.g., "Page 4", "Pages 4–5", "Slide 7", "Budget: rows 3–9", "Web version: 3.2 Methods", "Lines 40–85", or "Part 3".
        /// </summary>
        /// <returns>The location, or an empty string when the data source does not say.</returns>
        public string GetLocationLabel() => GetLocationLabel([passage]);

        /// <summary>
        /// Where the passage is in its document, as numbers only, e.g., its pages 4–5, its slide 7, its lines 40–85, or its part 3.
        /// </summary>
        /// <remarks>
        /// Orders the passages of one document, in the order of the document. The passages of the
        /// sheets of a spreadsheet give their parts, since rows start anew in every sheet.
        /// </remarks>
        /// <returns>The numbers, or null when the data source does not say.</returns>
        public LocationRange? GetLocationRange() => GetLocation([passage])?.Ranges[0];
    }

    /// <param name="source">The source of the page or the mail, as the tool lists it.</param>
    extension(Source source)
    {
        /// <summary>
        /// Makes the passage of a web page which a tool read for the AI, so that the user can read under
        /// the source of the page what the AI received from it.
        /// </summary>
        /// <remarks>
        /// Listed under the source by its address, see GetPassagesOf, and named by its title in the
        /// dialog of its passages. A page says nothing about pages or lines, so its source keeps the
        /// title the tool gave it, see NamePassagesInTitles.
        /// </remarks>
        /// <param name="content">The content of the page as the model received it: filtered for prompt injections, and cut where the tool cut it.</param>
        /// <returns>The passage of the page.</returns>
        public SourcePassage ToWebPagePassage(string content) => new()
        {
            SourceUrl = source.URL,
            DataSourceName = source.Title,
            Path = source.URL,
            Category = RetrievalContentCategory.TEXT,
            Type = RetrievalContentType.TEXT_WEBSITE,
            Text = content,
        };

        /// <summary>
        /// Makes the passage of a scientific publication which a tool found or read for the AI, so that the
        /// user can read under the source of the publication what the AI received of it.
        /// </summary>
        /// <remarks>
        /// Listed and named like the passage of a web page, see ToWebPagePassage.
        /// </remarks>
        /// <param name="content">What the model received of the publication, such as its abstract, filtered for prompt injections.</param>
        /// <param name="form">The form in which the model read the full text, or NONE for anything else, such as the abstract.</param>
        /// <returns>The passage of the publication.</returns>
        public SourcePassage ToPaperPassage(string content, PaperForm form = PaperForm.NONE) => new()
        {
            SourceUrl = source.URL,
            DataSourceName = source.Title,
            Path = source.URL,
            Category = RetrievalContentCategory.TEXT,
            Type = RetrievalContentType.TEXT_PAPER,
            Text = content,
            PaperForm = form,
        };

        /// <summary>
        /// Makes the passage of a mail which a tool handed to the AI, so that the user can read under
        /// the source of the mail what the AI received of it.
        /// </summary>
        /// <remarks>
        /// Listed and named like the passage of a web page, see ToWebPagePassage. A mail has no path:
        /// its address names it for AI Studio only, which shows the mail by the address of its source.
        /// </remarks>
        /// <param name="content">What the model received of the mail, filtered for prompt injections.</param>
        /// <returns>The passage of the mail.</returns>
        public SourcePassage ToMailPassage(string content) => new()
        {
            SourceUrl = source.URL,
            DataSourceName = source.Title,
            Category = RetrievalContentCategory.TEXT,
            Type = RetrievalContentType.TEXT_EMAIL,
            Text = content,
        };
    }

    /// <summary>
    /// What stands between the sheets of a spreadsheet or the sections of a paper in a location, e.g., "Budget: rows 3–9 · Summary: row 2".
    /// </summary>
    private const string PLACE_SEPARATOR = " · ";

    /// <summary>
    /// What stands between the forms of a paper which the AI read in both of them.
    /// </summary>
    private const string FORM_SEPARATOR = "; ";

    /// <summary>
    /// How many sections a location names. More of them say less than the number of passages does.
    /// </summary>
    private const int MAX_NAMED_SECTIONS = 3;

    /// <param name="passages">The passages.</param>
    extension(IEnumerable<SourcePassage> passages)
    {
        /// <summary>
        /// Names where several passages are in their document, e.g., "Pages 1, 11", "Budget: rows 3–9 · Summary: row 2", "Web version: 2 Data · 3.2 Methods", "Lines 40–85, 120" or "Parts 2, 5".
        /// </summary>
        /// <remarks>
        /// The places of a paper come with its form. Its abstract then goes unmentioned, since the paper holds it.
        /// </remarks>
        /// <returns>The location, or an empty string when the data source does not say, or when the passages are from too many sections to name them.</returns>
        public string GetLocationLabel()
        {
            var passagesOfDocument = passages.ToList();
            var forms = passagesOfDocument
                .Where(passage => passage.PaperForm is not PaperForm.NONE)
                .GroupBy(passage => passage.PaperForm)
                .OrderBy(form => form.Key)
                .Select(form => GetFormLabel(form.Key, [..form]))
                .ToList();

            return forms.Count > 0 ? string.Join(FORM_SEPARATOR, forms) : passagesOfDocument.GetPlaceLabel();
        }

        /// <summary>
        /// Names the places of passages, without the form of a paper.
        /// </summary>
        private string GetPlaceLabel()
        {
            var passagesOfDocument = passages.ToList();
            if (passagesOfDocument.All(passage => passage.PageNumber is not > 0) && GetSheetsLabel(passagesOfDocument) is { } sheets)
                return sheets;

            var sections = passagesOfDocument.OrderBy(passage => passage.StartLine).Select(passage => passage.Section).OfType<string>().Where(section => section.Length > 0).Distinct(StringComparer.Ordinal).ToList();
            if (sections.Count > 0)
                return sections.Count <= MAX_NAMED_SECTIONS ? string.Join(PLACE_SEPARATOR, sections) : string.Empty;

            return passagesOfDocument.GetLocation()?.ToString() ?? string.Empty;
        }

        /// <summary>
        /// Finds where several passages are in their document, in parts, so that each page can be shown
        /// as a link.
        /// </summary>
        /// <remarks>
        /// A document with pages is named by its pages: they are what the user finds again in the
        /// document, and what a program can open it at. A presentation is named by its slides, a table
        /// without sheets, such as a CSV file, by its rows, and a text by its lines. Slides, rows, and
        /// lines are nothing a program can open a document at, so they become no links. A document which says none of them is named by the
        /// parts it was split into for the search. Either way, the numbers follow the order of the
        /// document, each once: two passages on the same page name that page once, and pages which
        /// follow each other form one range, see Merge. An end which is not after the start names no
        /// range.<br/><br/>
        /// The rows of a spreadsheet start anew in every sheet, so they need the name of their sheet
        /// and are named by GetLocationLabel, sheet by sheet. Here, its passages give their parts.
        /// </remarks>
        /// <returns>The location, or null when the data source says nothing about it.</returns>
        public PassageLocation? GetLocation()
        {
            var passagesOfDocument = passages.ToList();
            var pages = passagesOfDocument
                .Where(passage => passage.PageNumber is > 0)
                .Select(passage => RangeOf(passage.PageNumber!.Value, passage.EndPageNumber))
                .ToList();

            if (pages.Count > 0)
                return CreateLocation(pages, TB("Page {0}"), TB("Pages {0}"), arePages: true);

            var slides = passagesOfDocument
                .Where(passage => passage.StartSlide is > 0)
                .Select(passage => RangeOf(passage.StartSlide!.Value, passage.EndSlide))
                .ToList();

            if (slides.Count > 0)
                return CreateLocation(slides, TB("Slide {0}"), TB("Slides {0}"), arePages: false);

            var rows = passagesOfDocument
                .Where(passage => passage is { StartRow: > 0, SheetName: null or "" })
                .Select(passage => RangeOf(passage.StartRow!.Value, passage.EndRow))
                .ToList();

            if (rows.Count > 0)
                return CreateLocation(rows, TB("Row {0}"), TB("Rows {0}"), arePages: false);

            var lines = passagesOfDocument
                .Where(passage => passage.StartLine is > 0)
                .Select(passage => RangeOf(passage.StartLine!.Value, passage.EndLine))
                .ToList();

            if (lines.Count > 0)
                return CreateLocation(lines, TB("Line {0}"), TB("Lines {0}"), arePages: false);

            var parts = passagesOfDocument
                .Where(passage => passage.ChunkNumber is > 0)
                .Select(passage => new LocationRange(passage.ChunkNumber!.Value, passage.ChunkNumber!.Value))
                .ToList();

            return parts.Count > 0 ? CreateLocation(parts, TB("Part {0}"), TB("Parts {0}"), arePages: false) : null;
        }

        /// <summary>
        /// Finds the passages listed under a source.
        /// </summary>
        /// <remarks>
        /// The list of sources keeps one entry per document, whichever page its link names, see
        /// SourceExtensions.MergeSources. The passages are matched the same way, so the entry of a
        /// document shows the passages of all its pages, and every passage shows up under its source.
        /// </remarks>
        /// <param name="source">The source.</param>
        /// <returns>The passages of the source, in their order; empty when it has none.</returns>
        public IReadOnlyList<SourcePassage> GetPassagesOf(ISource source) => passages.SortBySource().GetPassagesOf(source);

        /// <summary>
        /// Sorts passages by the source they are listed under, to find the passages of many sources.
        /// </summary>
        /// <returns>The passages by the identity of their source, see SourceExtensions.GetSourceIdentity.</returns>
        public ILookup<string, SourcePassage> SortBySource() => passages.ToLookup(passage => SourceExtensions.GetSourceIdentity(passage.SourceUrl), StringComparer.Ordinal);
    }

    /// <summary>
    /// Names a form of a paper and where the passages are in it, e.g., "Web version: 2 Data" or "PDF: Pages 1, 11".
    /// </summary>
    /// <param name="form">The form, any but NONE.</param>
    /// <param name="passages">The passages the AI read in this form.</param>
    /// <returns>The form with the places, with the number of the passages when there are too many places to name, or alone when nothing is known about the only passage.</returns>
    private static string GetFormLabel(PaperForm form, IReadOnlyList<SourcePassage> passages)
    {
        var place = passages.GetPlaceLabel();
        if (place.Length is 0 && passages.Count > 1)
            place = CountPassages(passages.Count);

        if (place.Length is 0)
            return form is PaperForm.PDF_FILE ? TB("PDF") : TB("Web version");

        return string.Format(form is PaperForm.PDF_FILE ? TB("PDF: {0}") : TB("Web version: {0}"), place);
    }

    private static string CountPassages(int count) => string.Format(TB("{0} passages"), count.CompactCount());

    /// <summary>
    /// Names the rows of passages from the sheets of a spreadsheet, sheet by sheet, e.g., "Budget: rows 3–9, 20 · Summary: row 2".
    /// </summary>
    /// <remarks>
    /// The sheets follow the order of the document, which is the order of the parts the passages
    /// are. A passage never runs from one sheet into the next, cf. TextChunker.SplitBySheets.
    /// </remarks>
    /// <param name="passages">The passages of one document.</param>
    /// <returns>The location, or null when no passage names a sheet.</returns>
    private static string? GetSheetsLabel(IReadOnlyList<SourcePassage> passages)
    {
        var sheets = passages
            .Where(passage => passage is { StartRow: > 0, SheetName.Length: > 0 })
            .OrderBy(passage => passage.ChunkNumber ?? int.MaxValue)
            .GroupBy(passage => passage.SheetName!, StringComparer.Ordinal)
            .Select(sheet => GetSheetLabel(sheet.Key, sheet.Select(passage => RangeOf(passage.StartRow!.Value, passage.EndRow))))
            .ToList();

        return sheets.Count > 0 ? string.Join(PLACE_SEPARATOR, sheets) : null;
    }

    private static string GetSheetLabel(string sheetName, IEnumerable<LocationRange> rows)
    {
        var orderedRows = Merge(rows);

        var format = orderedRows is [var single] && single.First == single.Last ? TB("{0}: row {1}") : TB("{0}: rows {1}");
        return string.Format(format, sheetName, string.Join(PassageLocation.RANGE_SEPARATOR, orderedRows));
    }

    /// <summary>
    /// The numbers from a start to an end; an end which is not after the start names no range.
    /// </summary>
    private static LocationRange RangeOf(int first, int? last) => new(first, Math.Max(first, last ?? 0));

    /// <summary>
    /// Puts ranges into the order of the document, and joins those which overlap or follow each other.
    /// </summary>
    /// <remarks>
    /// A search may find something on each of the pages 11 to 28: naming them one by one would make a
    /// title of eighteen numbers. As one range, its link opens the first of them, and the dialog of the
    /// passages reaches every one.
    /// </remarks>
    /// <param name="ranges">The ranges, in any order.</param>
    /// <returns>The ranges in the order of the document, none of which overlaps or follows another.</returns>
    private static List<LocationRange> Merge(IEnumerable<LocationRange> ranges)
    {
        var merged = new List<LocationRange>();
        foreach (var range in ranges.OrderBy(range => range.First).ThenBy(range => range.Last))
        {
            if (merged.Count > 0 && range.First <= merged[^1].Last + 1)
                merged[^1] = merged[^1] with { Last = Math.Max(merged[^1].Last, range.Last) };
            else
                merged.Add(range);
        }

        return merged;
    }

    private static PassageLocation CreateLocation(IEnumerable<LocationRange> ranges, string oneFormat, string severalFormat, bool arePages)
    {
        var orderedRanges = Merge(ranges);

        //
        // The words around the numbers come from the translation, which may put them before or after
        // the numbers. A translation which lost its placeholder still gets the numbers, after its words:
        //
        const string PLACEHOLDER = "{0}";
        var format = orderedRanges is [var single] && single.First == single.Last ? oneFormat : severalFormat;
        var placeholderAt = format.IndexOf(PLACEHOLDER, StringComparison.Ordinal);
        return placeholderAt < 0
            ? new PassageLocation($"{format} ", orderedRanges, string.Empty, arePages)
            : new PassageLocation(format[..placeholderAt], orderedRanges, format[(placeholderAt + PLACEHOLDER.Length)..], arePages);
    }

    /// <param name="sources">The sources of an answer.</param>
    extension(IList<Source> sources)
    {
        /// <summary>
        /// Names in the title of each source where its passages are, e.g., "handbook.pdf (Pages 1, 11)".
        /// </summary>
        /// <remarks>
        /// The list of sources keeps one entry per document, see SourceExtensions.MergeSources, and its
        /// title came from the passage found first, e.g., "handbook.pdf (Page 1)". A second passage on
        /// page 11 would go unmentioned, so the title is made anew from all passages of the source. A
        /// spreadsheet is named by its sheets and rows the same way, a text file by its lines, see
        /// GetLocationLabel. Passages whose data source
        /// says neither, e.g., an external one, are counted instead as soon as there are several of
        /// them. Otherwise, a source keeps the title its data source gave it, and so does every source
        /// without passages, such as a web page.
        /// </remarks>
        /// <param name="passages">The passages of the same answer.</param>
        public void NamePassagesInTitles(IReadOnlyCollection<SourcePassage> passages)
        {
            if (passages.Count is 0)
                return;

            var passagesBySource = passages.SortBySource();
            for (var index = 0; index < sources.Count; index++)
            {
                var passagesOfSource = passagesBySource.GetPassagesOf(sources[index]);
                if (passagesOfSource.Count is 0 || string.IsNullOrWhiteSpace(passagesOfSource[0].DataSourceName))
                    continue;

                var location = passagesOfSource.GetLocationLabel();
                if (location.Length is 0 && passagesOfSource.Count > 1)
                    location = CountPassages(passagesOfSource.Count);

                if (location.Length is 0)
                    continue;

                sources[index] = sources[index] with { Title = $"{passagesOfSource[0].DataSourceName} ({location})" };
            }
        }
    }

    /// <param name="passages">The existing list of passages to merge into.</param>
    extension(IList<SourcePassage> passages)
    {
        /// <summary>
        /// Merges added passages into an existing list of passages, leaving out those it holds already.
        /// </summary>
        /// <remarks>
        /// A passage is known when one with the same address and the same text is, e.g., the same chunk
        /// found by two searches for one answer. Unlike the sources, the address counts with its page:
        /// the same sentence on two pages of a document is two passages. A stored passage is told
        /// apart by its entry, since its text lies in the provenance store.
        /// </remarks>
        /// <param name="addedPassages">The passages to add.</param>
        public void MergePassages(IEnumerable<SourcePassage> addedPassages)
        {
            var knownPassages = passages
                .Select(passage => (passage.SourceUrl, passage.Text, passage.ProvenanceId))
                .ToHashSet();

            foreach (var addedPassage in addedPassages)
            {
                if (knownPassages.Add((addedPassage.SourceUrl, addedPassage.Text, addedPassage.ProvenanceId)))
                    passages.Add(addedPassage);
            }
        }
    }

    /// <param name="passagesBySource">The passages of an answer, see SortBySource.</param>
    extension(ILookup<string, SourcePassage> passagesBySource)
    {
        /// <summary>
        /// Finds the passages listed under a source, among passages sorted by their sources.
        /// </summary>
        /// <param name="source">The source.</param>
        /// <returns>The passages of the source, in their order; empty when it has none.</returns>
        public IReadOnlyList<SourcePassage> GetPassagesOf(ISource source) => [..passagesBySource[SourceExtensions.GetSourceIdentity(source.URL)]];
    }
}