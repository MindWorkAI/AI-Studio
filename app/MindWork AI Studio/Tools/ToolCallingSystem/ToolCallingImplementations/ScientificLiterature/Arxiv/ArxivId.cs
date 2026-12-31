using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;

/// <summary>
/// The ID of a paper at arXiv, such as <c>2305.06983v2</c> or, until March 2007, <c>hep-th/9711200v3</c>.
/// </summary>
/// <remarks>
/// Every address AI Studio asks at arXiv is built from such an ID, which holds nothing but the letters, digits, and signs
/// checked here. So neither a model nor an answer of arXiv can lead a request elsewhere.
/// </remarks>
/// <param name="Number">The ID without its version, in the form in which arXiv writes it.</param>
/// <param name="Version">The version of the paper, counted from 1, or null when none was named, which means the latest one.</param>
internal sealed partial record ArxivId(string Number, int? Version)
{
    /// <summary>
    /// What stands in front of the ID wherever a tool names a paper at arXiv.
    /// </summary>
    internal const string PREFIX = "arxiv:";

    /// <summary>
    /// Whether the ID has the form used until March 2007, which names the archive of the paper.
    /// </summary>
    public bool HasArchive => this.Number.Contains('/', StringComparison.Ordinal);

    /// <summary>
    /// The page with the abstract, to which arXiv wants people to be sent.
    /// </summary>
    public string AbstractAddress => $"https://arxiv.org/abs/{this.NumberAndVersion}";

    /// <summary>
    /// The version of the paper as a web page, which not every paper has.
    /// </summary>
    public string HtmlAddress => $"https://arxiv.org/html/{this.NumberAndVersion}";

    /// <summary>
    /// The PDF file.
    /// </summary>
    public string PdfAddress => $"https://arxiv.org/pdf/{this.NumberAndVersion}";

    /// <summary>
    /// The addresses under which people pass the paper on: of its abstract, its PDF file, and its HTML version, each with the
    /// version this ID names and without one.
    /// </summary>
    public IReadOnlyList<Uri> SharedAddresses
    {
        get
        {
            List<ArxivId> ids = this.Version is null ? [this] : [this, this with { Version = null }];
            return [..ids.SelectMany(id => new[] { id.AbstractAddress, id.PdfAddress, $"{id.PdfAddress}.pdf", id.HtmlAddress }).Select(address => new Uri(address))];
        }
    }

    /// <summary>
    /// The ID without the prefix, as arXiv writes it into its addresses.
    /// </summary>
    public string NumberAndVersion => this.Version is { } version ? string.Create(CultureInfo.InvariantCulture, $"{this.Number}v{version}") : this.Number;

    /// <summary>
    /// The ID as the tools name it.
    /// </summary>
    public override string ToString() => $"{PREFIX}{this.NumberAndVersion}";

    /// <summary>
    /// Reads an ID with or without its prefix, or the address of a paper at arXiv.
    /// </summary>
    /// <remarks>
    /// People and models often leave out the prefix. The IDs of arXiv have a form which no other database uses, so they
    /// name a paper all the same. Whatever the tools write themselves has the prefix.
    /// </remarks>
    /// <param name="text">The ID, such as <c>arxiv:2305.06983v2</c> or <c>2305.06983v2</c>, or the address of the abstract, the PDF file, or the HTML version.</param>
    /// <param name="id">The ID, or null when the text is neither.</param>
    /// <returns>True when the text names a paper at arXiv.</returns>
    public static bool TryParse(string text, [NotNullWhen(true)] out ArxivId? id) => TryParse(text, out id, out _);

    /// <summary>
    /// Reads an ID or an address like the other TryParse, and tells whether it was the address of the PDF file.
    /// </summary>
    /// <param name="text">The ID or the address.</param>
    /// <param name="id">The ID, or null when the text is neither.</param>
    /// <param name="namesPdfFile">Whether the text is the address of the PDF file, rather than one of the paper as a whole.</param>
    /// <returns>True when the text names a paper at arXiv.</returns>
    public static bool TryParse(string text, [NotNullWhen(true)] out ArxivId? id, out bool namesPdfFile)
    {
        id = null;
        namesPdfFile = false;
        var trimmedText = text.Trim();
        if (trimmedText.StartsWith(PREFIX, StringComparison.OrdinalIgnoreCase))
            return TryParseNumber(trimmedText[PREFIX.Length..].Trim(), out id);

        if (TryParseNumber(trimmedText, out id))
            return true;

        if (!Uri.TryCreate(trimmedText, UriKind.Absolute, out var address) || !address.IsDefaultPort || address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp)
            return false;

        if (address.Host is not ("arxiv.org" or "www.arxiv.org" or "export.arxiv.org"))
            return false;

        var path = PaperPathRegex().Match(address.AbsolutePath);
        if (!path.Success || !TryParseNumber(path.Groups["id"].Value, out id))
            return false;

        namesPdfFile = path.Groups["form"].ValueSpan is "pdf";
        return true;
    }

    private static bool TryParseNumber(string text, [NotNullWhen(true)] out ArxivId? id)
    {
        id = null;
        var match = NumberRegex().Match(text);
        if (!match.Success)
            return false;

        // People also write the subject behind the archive, as in "math.GT/0309136", but the API finds such a paper only without it:
        var archive = match.Groups["archive"];
        var number = archive.Success ? $"{archive.Value.ToLowerInvariant()}/{match.Groups["oldNumber"].Value}" : match.Groups["newNumber"].Value;
        int? version = match.Groups["version"] is { Success: true } versionGroup ? int.Parse(versionGroup.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) : null;

        id = new ArxivId(number, version);
        return true;
    }

    // Year and month, and a running number of the month. The version is cut to what an integer holds, and more than any paper has:
    [GeneratedRegex(@"\A(?:(?<newNumber>[0-9]{2}(?:0[1-9]|1[0-2])\.[0-9]{4,5})|(?<archive>[A-Za-z]{2,}(?:-[A-Za-z]{2,})?)(?:\.[A-Za-z-]{2,})?/(?<oldNumber>[0-9]{2}(?:0[1-9]|1[0-2])[0-9]{3}))(?:[vV](?<version>[1-9][0-9]{0,3}))?\z")]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"\A/(?<form>abs|pdf|html)/(?<id>.+?)(?:\.pdf)?/?\z")]
    private static partial Regex PaperPathRegex();
}