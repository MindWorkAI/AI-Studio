using System.Globalization;
using System.Text;

using MimeKit;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Takes a mail apart into the sections an IMAP server delivers one by one, and describes how they belong together.
/// </summary>
/// <remarks>
/// The mail travels in ASCII, as nearly every mail does, so one character is one byte. A mail attached to
/// a mail is not supported.
/// </remarks>
internal sealed class ScriptedMimeParts
{
    private const string LINE_END = "\r\n";

    private static readonly FormatOptions FORMAT_OPTIONS = CreateFormatOptions();

    private readonly Dictionary<string, string> sections = new(StringComparer.Ordinal);

    public ScriptedMimeParts(MimeMessage message)
    {
        message.Prepare(EncodingConstraint.SevenBit);
        this.AddSection(Write(message.WriteTo), "HEADER", "TEXT");
        this.Structure = this.Describe(message.Body!, message.Body is Multipart ? string.Empty : "1");
    }

    /// <summary>
    /// How the parts belong together, as the answer to BODYSTRUCTURE words it.
    /// </summary>
    public string Structure { get; }

    /// <summary>
    /// Reads a section.
    /// </summary>
    /// <param name="section">The section, e.g., "HEADER", "1.2", or "1.2.MIME".</param>
    /// <returns>The section as it travels, or null when there is none of that name.</returns>
    public string? GetSection(string section) => this.sections.GetValueOrDefault(section);

    private string Describe(MimeEntity entity, string section)
    {
        if (entity is Multipart multipart)
        {
            var parts = multipart.Select((part, index) => this.Describe(part, section.Length is 0 ? Number(index + 1) : $"{section}.{Number(index + 1)}"));
            return $"({string.Concat(parts)} {Quote(entity.ContentType.MediaSubtype)} {DescribeParameters(entity.ContentType.Parameters)} NIL NIL NIL)";
        }

        var content = this.AddSection(Write(entity.WriteTo), $"{section}.MIME", section);
        var encoding = entity.Headers[HeaderId.ContentTransferEncoding] ?? "7BIT";
        var lineCount = entity is TextPart ? $" {content.Split(LINE_END).Length}" : string.Empty;
        var disposition = entity.ContentDisposition is { } contentDisposition ? $"({Quote(contentDisposition.Disposition)} {DescribeParameters(contentDisposition.Parameters)})" : "NIL";
        var contentId = entity.ContentId is { } id ? Quote($"<{id}>") : "NIL";
        return $"({Quote(entity.ContentType.MediaType)} {Quote(entity.ContentType.MediaSubtype)} {DescribeParameters(entity.ContentType.Parameters)} {contentId} NIL {Quote(encoding)} {Number(content.Length)}{lineCount} NIL {disposition} NIL NIL)";
    }

    /// <summary>
    /// Keeps the header block and the content of a mail, or of a part, as sections of their own.
    /// </summary>
    /// <returns>The content.</returns>
    private string AddSection(string text, string headerSection, string contentSection)
    {
        var headerLength = text.IndexOf(LINE_END + LINE_END, StringComparison.Ordinal) + 2 * LINE_END.Length;
        this.sections[headerSection] = text[..headerLength];
        this.sections[contentSection] = text[headerLength..];
        return text[headerLength..];
    }

    private static string DescribeParameters(ParameterList parameters) => parameters.Count is 0
        ? "NIL"
        : $"({string.Join(' ', parameters.Select(DescribeParameter))})";

    private static string DescribeParameter(Parameter parameter) => Ascii.IsValid(parameter.Value)
        ? $"{Quote(parameter.Name)} {Quote(parameter.Value)}"
        : $"{Quote(parameter.Name + "*")} {Quote($"utf-8''{Uri.EscapeDataString(parameter.Value)}")}";

    private static string Quote(string text) => $"\"{text.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static string Write(Action<FormatOptions, Stream, CancellationToken> writeTo)
    {
        using var stream = new MemoryStream();
        writeTo(FORMAT_OPTIONS, stream, CancellationToken.None);
        return Encoding.ASCII.GetString(stream.ToArray());
    }

    private static FormatOptions CreateFormatOptions()
    {
        var options = FormatOptions.Default.Clone();
        options.NewLineFormat = NewLineFormat.Dos;
        return options;
    }
}