using AIStudio.Tools.DocumentSegments;
using AIStudio.Tools.OpenXml;
using AIStudio.Tools.TemplatePlaceholders;

using DocumentFormat.OpenXml.Packaging;

using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace AIStudio.Tools.PowerPoint;

internal sealed partial class PresentationTemplate
{
    /// <summary>
    /// The slide size PowerPoint assumes when a file states none: 16:9, 13.333 by 7.5 inches.
    /// </summary>
    private const long DEFAULT_SLIDE_WIDTH = 12_192_000;

    private const long DEFAULT_SLIDE_HEIGHT = 6_858_000;

    /// <summary>
    /// 18 pt, in the hundredths of a point the file uses. PowerPoint's own default.
    /// </summary>
    private const int DEFAULT_FONT_SIZE = 1800;

    private const double EMU_PER_POINT = 12_700;

    /// <summary>
    /// The space a text box keeps free at its left and right edges unless it says otherwise: 0.1 inch.
    /// </summary>
    private const long DEFAULT_HORIZONTAL_INSET = 91_440;

    /// <summary>
    /// The space a text box keeps free at its top and bottom edges unless it says otherwise: 0.05 inch.
    /// </summary>
    private const long DEFAULT_VERTICAL_INSET = 45_720;

    /// <summary>
    /// A line of text takes about 1.2 times the font size.
    /// </summary>
    private const double LINE_HEIGHT_FACTOR = 1.2;

    /// <summary>
    /// An average character takes about half the font size in width.
    /// </summary>
    private const double CHARACTER_WIDTH_FACTOR = 0.5;

    /// <summary>
    /// Text placeholders covering less than this share of the slide are labels.
    /// </summary>
    /// <remarks>
    /// A heading above a text area, the source of a picture or a chapter number cover one or two
    /// percent of a slide; the smallest real text area, a quarter of a slide split into a grid,
    /// covers more than five.
    /// </remarks>
    private const double LABEL_AREA_SHARE = 0.05;

    /// <summary>
    /// Slots whose top edges lie within one row of this many rows per slide are read as one row.
    /// </summary>
    private const int READING_ROWS = 50;

    /// <summary>
    /// Reads the template file at the given path, as Read does with a stream.
    /// </summary>
    /// <remarks>
    /// Throws when the file is missing, cannot be opened, or is no presentation at all; the caller
    /// decides what the user hears about it. The template is read through a PackageSkeleton, which
    /// holds only its XML: the Open XML SDK copies a file it opens for reading into the temporary
    /// folder, and the pictures and videos of a template take hundreds of megabytes.
    /// </remarks>
    /// <param name="path">The path of the template file.</param>
    /// <param name="logger">Where to report a skeleton which cannot be removed.</param>
    /// <returns>The template.</returns>
    /// <exception cref="DocumentTooLargeException">The XML of the template would not fit into the memory of this computer.</exception>
    public static PresentationTemplate ReadFile(string path, ILogger logger) => ReadFile(path, MaxTemplateXmlSize, logger);

    /// <summary>
    /// Reads the template file at the given path, unless its XML is larger than the given size.
    /// </summary>
    /// <remarks>
    /// The XML comes into memory as the DOM of the SDK, many times its size, so a template whose XML is too large
    /// is refused before its skeleton is written.
    /// </remarks>
    /// <param name="path">The path of the template file.</param>
    /// <param name="maxXmlSize">The size of the largest XML of a template to read, in bytes, see MaxTemplateXmlSize.</param>
    /// <param name="logger">Where to report a skeleton which cannot be removed.</param>
    /// <returns>The template.</returns>
    /// <exception cref="DocumentTooLargeException">The XML of the template is larger than maxXmlSize.</exception>
    public static PresentationTemplate ReadFile(string path, long maxXmlSize, ILogger logger)
    {
        PackageSkeleton.RefuseTooLargeXml(path, maxXmlSize);
        using var skeleton = PackageSkeleton.Create(path, Path.GetExtension(path), logger, CancellationToken.None);
        using var stream = skeleton.OpenRead();
        return Read(stream);
    }

    /// <summary>
    /// The size of the largest XML of a template which AI Studio reads on this computer, in bytes, see
    /// PackageSkeleton.XmlSizeOf.
    /// </summary>
    public static long MaxTemplateXmlSize => DocumentMemoryBudget.MaxTextSize(DocumentMemoryBudget.OPEN_XML_MEMORY_FACTOR);

    /// <summary>
    /// Reads the layouts of a template, and the slides it carries.
    /// </summary>
    /// <remarks>
    /// Works for presentations (.pptx) and templates (.potx) alike. The slides the file contains are
    /// read with what they hold, yet a presentation written later starts without them: in a template
    /// they are mostly samples or hints for the user, and only those the user chooses are kept. The
    /// Open XML SDK throws when the file is no presentation at all.
    /// </remarks>
    /// <param name="stream">The file, opened for reading.</param>
    /// <returns>The template.</returns>
    public static PresentationTemplate Read(Stream stream)
    {
        using var document = PresentationDocument.Open(stream, false);
        var presentationPart = document.PresentationPart ?? throw new InvalidDataException("The file contains no presentation.");
        var presentation = presentationPart.Presentation ?? throw new InvalidDataException("The file contains no presentation.");
        var slideWidth = presentation.SlideSize?.Cx?.Value ?? DEFAULT_SLIDE_WIDTH;
        var slideHeight = presentation.SlideSize?.Cy?.Value ?? DEFAULT_SLIDE_HEIGHT;
        var defaultFontSize = FontSizeOf(presentation.DefaultTextStyle?.Level1ParagraphProperties) ?? DEFAULT_FONT_SIZE;

        var layouts = new List<TemplateLayout>();
        var placeholders = new PresentationPlaceholders();
        foreach (var masterId in presentation.SlideMasterIdList?.Elements<P.SlideMasterId>() ?? [])
        {
            if (masterId.RelationshipId?.Value is not { } masterRelationshipId || !presentationPart.TryGetPartById(masterRelationshipId, out var masterCandidate) || masterCandidate is not SlideMasterPart { SlideMaster: { } slideMaster } masterPart)
                continue;

            var master = MasterOf(slideMaster, defaultFontSize, placeholders);
            placeholders.VisitShapes(slideMaster.CommonSlideData, PlaceholderPlace.MASTER, masterPart.Uri);
            foreach (var layoutId in slideMaster.SlideLayoutIdList?.Elements<P.SlideLayoutId>() ?? [])
            {
                if (layoutId.RelationshipId?.Value is not { } layoutRelationshipId || !masterPart.TryGetPartById(layoutRelationshipId, out var layoutCandidate) || layoutCandidate is not SlideLayoutPart { SlideLayout: { } slideLayout } layoutPart)
                    continue;

                layouts.Add(ReadLayout(slideLayout, layoutPart.Uri, master, slideWidth, slideHeight, placeholders));
                placeholders.VisitShapes(slideLayout.CommonSlideData, PlaceholderPlace.LAYOUT, layoutPart.Uri);
            }
        }

        var (families, variantLabels) = GroupIntoFamilies(layouts, slideWidth, slideHeight);
        var slides = ReadSlides(presentationPart, presentation, layouts, families, slideWidth, slideHeight);
        var slideParts = presentationPart.SlideParts.ToDictionary(part => part.Uri);
        foreach (var slide in slides)
        {
            if (slideParts.TryGetValue(slide.PartUri, out var slidePart) && slidePart.Slide is { } slideElement)
                placeholders.VisitSlide(slideElement, slide.PartUri, slide.Number);
        }

        return new PresentationTemplate(slideWidth, slideHeight, families, variantLabels, slides)
        {
            Placeholders = placeholders.Placeholders,
            PlaceholderIssues = placeholders.Issues,
        };
    }

    private static MasterStyles MasterOf(P.SlideMaster master, int defaultFontSize, PresentationPlaceholders presentationPlaceholders)
    {
        var masterName = master.CommonSlideData?.Name?.Value ?? string.Empty;
        var placeholders = new Dictionary<string, PlaceholderInfo>(StringComparer.Ordinal);
        foreach (var placeholder in PlaceholdersOf(master.CommonSlideData))
        {
            // Slides never show the prompt texts of a slide master, so no placeholder of AI Studio works there:
            presentationPlaceholders.ReadPromptText(placeholder.PromptText, false, PlaceholderPlace.MASTER, masterName);
            placeholders.TryAdd(MasterTypeOf(placeholder.Type), placeholder);
        }

        var titleFontSize = FontSizeOf(master.TextStyles?.TitleStyle?.Level1ParagraphProperties) ?? defaultFontSize;
        var bodyFontSize = FontSizeOf(master.TextStyles?.BodyStyle?.Level1ParagraphProperties) ?? defaultFontSize;
        return new MasterStyles(placeholders, titleFontSize, bodyFontSize, defaultFontSize);
    }

    private static TemplateLayout ReadLayout(P.SlideLayout layout, Uri partUri, MasterStyles master, long slideWidth, long slideHeight, PresentationPlaceholders placeholders)
    {
        var name = layout.CommonSlideData?.Name?.Value ?? string.Empty;
        var slideArea = (double)slideWidth * slideHeight;
        var slots = new List<TemplateSlot>();
        foreach (var placeholder in PlaceholdersOf(layout.CommonSlideData))
        {
            //
            // A layout often leaves out where its title goes, because the slide master already
            // says so. PowerPoint then takes the place from the master, and so do we:
            //
            master.Placeholders.TryGetValue(MasterTypeOf(placeholder.Type), out var inherited);
            var bounds = placeholder.Bounds ?? inherited?.Bounds;
            var role = bounds is { } known ? RoleOf(placeholder.Type, known, slideArea) : PlaceholderRole.UNSUPPORTED;

            // A prompt text such as {{minutes.decisions}} tells what a slot for text or a table is meant for:
            var meaning = placeholders.ReadPromptText(placeholder.PromptText, role.IsSlot && role is not PlaceholderRole.PICTURE, PlaceholderPlace.LAYOUT, name);
            if (bounds is not { } slotBounds || !role.IsSlot)
                continue;

            //
            // A table takes its text from the table style, which starts out at the default
            // size of the presentation rather than at the size of the body text:
            //
            var fontSize = role switch
            {
                PlaceholderRole.TABLE => master.DefaultFontSize,
                PlaceholderRole.TITLE => placeholder.FontSize ?? inherited?.FontSize ?? master.TitleFontSize,
                _ => placeholder.FontSize ?? inherited?.FontSize ?? master.BodyFontSize,
            };

            slots.Add(new TemplateSlot(role, 0, slotBounds, placeholder.Type, placeholder.Index, CapacityOf(role, slotBounds, fontSize, placeholder.Insets)) { Meaning = meaning });
        }

        return new TemplateLayout(
            name,
            partUri,
            layout.Type?.InnerText ?? string.Empty,
            InReadingOrder(slots, slideHeight));
    }

    private static IEnumerable<PlaceholderInfo> PlaceholdersOf(P.CommonSlideData? commonSlideData)
    {
        foreach (var element in commonSlideData?.ShapeTree?.Elements() ?? [])
        {
            P.PlaceholderShape? placeholder;
            SlotBounds? bounds;
            P.TextBody? textBody = null;
            switch (element)
            {
                case P.Shape shape:
                    placeholder = shape.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.PlaceholderShape;
                    bounds = BoundsOf(shape.ShapeProperties?.Transform2D?.Offset, shape.ShapeProperties?.Transform2D?.Extents);
                    textBody = shape.TextBody;
                    break;

                case P.Picture picture:
                    placeholder = picture.NonVisualPictureProperties?.ApplicationNonVisualDrawingProperties?.PlaceholderShape;
                    bounds = BoundsOf(picture.ShapeProperties?.Transform2D?.Offset, picture.ShapeProperties?.Transform2D?.Extents);
                    break;

                case P.GraphicFrame frame:
                    placeholder = frame.NonVisualGraphicFrameProperties?.ApplicationNonVisualDrawingProperties?.PlaceholderShape;
                    bounds = BoundsOf(frame.Transform?.Offset, frame.Transform?.Extents);
                    break;

                default:
                    continue;
            }

            if (placeholder is null)
                continue;

            yield return new PlaceholderInfo(
                // A placeholder without a type is an object placeholder, according to the standard:
                placeholder.Type?.InnerText ?? "obj",
                placeholder.Index?.Value,
                bounds,
                FontSizeOf(textBody?.ListStyle?.Level1ParagraphProperties),
                InsetsOf(textBody?.BodyProperties),
                PresentationPlaceholders.PromptTextOf(textBody));
        }
    }

    /// <summary>
    /// The type of the master placeholder a layout placeholder of the given type takes its defaults from.
    /// </summary>
    private static string MasterTypeOf(string placeholderType) => placeholderType switch
    {
        "title" or "ctrTitle" => "title",
        "dt" => "dt",
        "ftr" => "ftr",
        "sldNum" => "sldNum",

        _ => "body",
    };

    private static PlaceholderRole RoleOf(string placeholderType, SlotBounds bounds, double slideArea) => placeholderType switch
    {
        "title" or "ctrTitle" => PlaceholderRole.TITLE,
        "subTitle" => PlaceholderRole.SUBTITLE,
        "pic" => PlaceholderRole.PICTURE,
        "tbl" => PlaceholderRole.TABLE,
        "ftr" => PlaceholderRole.FOOTER,
        "sldNum" => PlaceholderRole.SLIDE_NUMBER,
        "dt" => PlaceholderRole.DATE,
        "body" or "obj" => bounds.Area < slideArea * LABEL_AREA_SHARE ? PlaceholderRole.LABEL : PlaceholderRole.TEXT,

        _ => PlaceholderRole.UNSUPPORTED,
    };

    private static TextCapacity? CapacityOf(PlaceholderRole role, SlotBounds bounds, int fontSize, TextInsets insets)
    {
        if (role is PlaceholderRole.PICTURE)
            return null;

        var fontHeight = fontSize / 100.0 * EMU_PER_POINT;
        var lineHeight = fontHeight * LINE_HEIGHT_FACTOR;
        var width = (double)bounds.Width;
        var height = (double)bounds.Height;
        if (role is PlaceholderRole.TABLE)
        {
            // A table row keeps the default cell margins above and below its text:
            lineHeight += 2 * DEFAULT_VERTICAL_INSET;
        }
        else
        {
            width -= insets.Left + insets.Right;
            height -= insets.Top + insets.Bottom;
        }

        var lines = (int)(height / lineHeight);
        var charactersPerLine = (int)(width / (fontHeight * CHARACTER_WIDTH_FACTOR));
        return new TextCapacity(Math.Max(1, lines), Math.Max(1, charactersPerLine));
    }

    /// <summary>
    /// Brings the slots into the order a reader takes them in, and numbers the slots of each role.
    /// </summary>
    private static List<TemplateSlot> InReadingOrder(IEnumerable<TemplateSlot> slots, long slideHeight)
    {
        var ordered = slots
            .OrderBy(slot => ReadingKeyOf(slot.Bounds, slideHeight))
            .ToList();

        var counters = new Dictionary<PlaceholderRole, int>();
        for (var index = 0; index < ordered.Count; index++)
        {
            var ordinal = counters.GetValueOrDefault(ordered[index].Role) + 1;
            counters[ordered[index].Role] = ordinal;
            ordered[index] = ordered[index] with { Ordinal = ordinal };
        }

        return ordered;
    }

    /// <summary>
    /// Where a reader takes something in: by its row first, then from left to right.
    /// </summary>
    private static ReadingPosition ReadingKeyOf(SlotBounds bounds, long slideHeight) => new((int)Math.Round(bounds.Y * (double)READING_ROWS / slideHeight), bounds.X);

    private static SlotBounds? BoundsOf(A.Offset? offset, A.Extents? extents)
    {
        if (offset?.X?.Value is not { } x || offset.Y?.Value is not { } y || extents?.Cx?.Value is not { } width || extents.Cy?.Value is not { } height)
            return null;

        return new SlotBounds(x, y, width, height);
    }

    private static int? FontSizeOf(A.Level1ParagraphProperties? properties) => properties?.GetFirstChild<A.DefaultRunProperties>()?.FontSize?.Value;

    private static TextInsets InsetsOf(A.BodyProperties? bodyProperties) => new(
        bodyProperties?.LeftInset?.Value ?? DEFAULT_HORIZONTAL_INSET,
        bodyProperties?.TopInset?.Value ?? DEFAULT_VERTICAL_INSET,
        bodyProperties?.RightInset?.Value ?? DEFAULT_HORIZONTAL_INSET,
        bodyProperties?.BottomInset?.Value ?? DEFAULT_VERTICAL_INSET);

    /// <summary>
    /// A placeholder as the slide, the layout or the slide master states it, before anything is inherited.
    /// </summary>
    /// <param name="PromptText">The text the placeholder shows until something fills it, see PresentationPlaceholders.PromptTextOf; empty for none.</param>
    private sealed record PlaceholderInfo(string Type, uint? Index, SlotBounds? Bounds, int? FontSize, TextInsets Insets, string PromptText);

    /// <summary>
    /// What the layouts of one slide master inherit from it: its placeholders, keyed by the type
    /// layout placeholders look them up with, and its font sizes.
    /// </summary>
    private sealed record MasterStyles(IReadOnlyDictionary<string, PlaceholderInfo> Placeholders, int TitleFontSize, int BodyFontSize, int DefaultFontSize);

    private readonly record struct TextInsets(long Left, long Top, long Right, long Bottom);

    /// <summary>
    /// Where a reader comes across something on a slide, which orders the slots.
    /// </summary>
    /// <param name="Row">The row, of the rows a slide is divided into for reading.</param>
    /// <param name="X">The left edge, in EMU.</param>
    private readonly record struct ReadingPosition(int Row, long X) : IComparable<ReadingPosition>
    {
        public int CompareTo(ReadingPosition other) => this.Row != other.Row ? this.Row.CompareTo(other.Row) : this.X.CompareTo(other.X);
    }
}