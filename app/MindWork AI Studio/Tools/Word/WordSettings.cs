using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Changes the settings of a Word document.
/// </summary>
internal static class WordSettings
{
    /// <summary>
    /// The fields whose results no longer fit once the text of a document changed, besides the lists which Word
    /// generates, see WordGeneratedLists: page references, sequence numbers, references to notes, and the headings
    /// which a running head in the text shows.
    /// </summary>
    private static readonly HashSet<string> OUTDATED_FIELDS = new(StringComparer.OrdinalIgnoreCase) { "PAGEREF", "SEQ", "NOTEREF", "STYLEREF" };

    /// <summary>
    /// The settings the schema wants after the switch which updates the fields.
    /// </summary>
    private static readonly HashSet<string> FOLLOWERS_OF_UPDATE_FIELDS = ["hdrShapeDefaults", "footnotePr", "endnotePr", "compat", "docVars", "rsids", "attachedSchema", "themeFontLang", "clrSchemeMapping", "doNotIncludeSubdocsInStats", "doNotAutoCompressPictures", "forceUpgrade", "captions", "readModeInkLockDown", "smartTagType", "shapeDefaults", "doNotEmbedSmartTags", "decimalSymbol", "listSeparator"];

    /// <summary>
    /// Makes Word update the fields of the document when it opens it, after asking, e.g., a table of contents, which
    /// lists the headings of the answer only then.
    /// </summary>
    /// <remarks>
    /// The schema wants the switch after the settings of the document as a whole and before those of its shapes,
    /// notes, and compatibility; the extensions of later versions of Word come last.
    /// </remarks>
    /// <param name="mainPart">The main part of the document.</param>
    public static void UpdateFieldsOnOpen(MainDocumentPart mainPart)
    {
        var settingsPart = mainPart.DocumentSettingsPart ?? mainPart.AddNewPart<DocumentSettingsPart>();
        var settings = settingsPart.Settings ??= new W.Settings();
        settings.RemoveAllChildren<W.UpdateFieldsOnOpen>();
        settings.InsertBeforeFirst(new W.UpdateFieldsOnOpen { Val = true }, element => FOLLOWERS_OF_UPDATE_FIELDS.Contains(element.LocalName) || element.NamespaceUri != settings.NamespaceUri);
    }

    /// <summary>
    /// Whether a part of a document holds fields whose results no longer fit once its text changed, e.g., a table of
    /// contents or an index.
    /// </summary>
    /// <remarks>
    /// Only these make it worth asking the user to update the fields when Word opens a filled template: updating
    /// them all would also reset form fields to their default and turn a REF field whose bookmark is missing into
    /// an error.
    /// </remarks>
    /// <param name="root">The root of the part, e.g., the document.</param>
    /// <returns>Whether such a field is there.</returns>
    public static bool HoldsOutdatedFields(OpenXmlElement root) => root.Descendants<W.FieldCode>().Select(code => code.Text).Concat(root.Descendants<W.SimpleField>().Select(field => field.Instruction?.Value ?? string.Empty))
        .Any(instruction => WordFieldInstruction.TokensOf(instruction) is [var keyword, ..] && (OUTDATED_FIELDS.Contains(keyword) || WordGeneratedLists.FIELD_KINDS.Contains(keyword)));
}