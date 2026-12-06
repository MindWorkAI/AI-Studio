using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Build.Commands;

/// <summary>
/// Reads and writes the latest.json of a release, which tells the updater of AI Studio the newest version and
/// where its files are.
/// </summary>
/// <remarks>
/// Each update source serves a latest.json of its own, which points to its own downloads. The signatures stay the
/// same everywhere, since they cover the files, not their addresses; see "Updates come from several sources" in
/// runtime/AGENTS.md.
/// </remarks>
public static class UpdateManifest
{
    /// <summary>
    /// The name of the file, on GitHub as on the mirrors.
    /// </summary>
    public const string FILE_NAME = "latest.json";

    /// <summary>
    /// The platforms every release serves, the same which the step "Validate latest.json" of the pipeline checks.
    /// </summary>
    public static readonly IReadOnlyList<string> PLATFORMS = ["darwin-aarch64", "darwin-x86_64", "linux-aarch64", "linux-x86_64", "windows-aarch64", "windows-x86_64"];

    private const string TRUSTED_COMMENT_PREFIX = "trusted comment: ";
    private const string SIGNED_VERSION_PREFIX = "version:";

    //
    // The release notes are Markdown with quotes, apostrophes, and non-ASCII letters. The default encoder would
    // write all of them as \u escapes, which is valid JSON but unreadable. The file is served as JSON and never
    // embedded into HTML, which is the only case the relaxed escaping does not cover:
    //
    private static readonly JsonWriterOptions WRITER_OPTIONS = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Reads the version of a release, e.g., v26.11.1.
    /// </summary>
    /// <param name="manifest">The latest.json of the release.</param>
    /// <returns>The version as the manifest names it, or null when it names none.</returns>
    public static string? ReadVersion(JsonObject manifest) => manifest["version"] is JsonValue value && value.TryGetValue(out string? version) ? version : null;

    /// <summary>
    /// Reads the release notes, which are the changelog of the release.
    /// </summary>
    /// <param name="manifest">The latest.json of the release.</param>
    /// <returns>The notes, or an empty text when the manifest has none.</returns>
    public static string ReadNotes(JsonObject manifest) => manifest["notes"] is JsonValue value && value.TryGetValue(out string? notes) ? notes : string.Empty;

    /// <summary>
    /// Reads the entries of all platforms.
    /// </summary>
    /// <param name="manifest">The latest.json of the release.</param>
    /// <returns>The platforms in the order of the manifest, or null when the manifest has no object "platforms".</returns>
    public static IReadOnlyList<UpdatePlatform>? ReadPlatforms(JsonObject manifest)
    {
        if (manifest["platforms"] is not JsonObject platforms)
            return null;

        return [.. platforms.Select(platform => new UpdatePlatform(platform.Key, ReadString(platform.Value, "url"), ReadString(platform.Value, "signature")))];
    }

    /// <summary>
    /// Reads the name of the file a download address points to.
    /// </summary>
    /// <param name="url">The download address, e.g., https://github.com/MindWorkAI/AI-Studio/releases/download/v26.11.1/MindWork.AI.Studio_x64-setup.nsis.zip.</param>
    /// <returns>The name of the file, or an empty text when the address is not absolute or ends with a slash.</returns>
    public static string ReadFileName(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return string.Empty;

        var lastSegment = uri.Segments[^1];
        return lastSegment.EndsWith('/') ? string.Empty : Uri.UnescapeDataString(lastSegment);
    }

    /// <summary>
    /// Reads the version which a signature names in its trusted comment.
    /// </summary>
    /// <remarks>
    /// The signature covers its trusted comment, so this version cannot be changed without the private key. The
    /// updater compares it with the version of the manifest, and requireSignedVersion rejects a signature which
    /// names none. The Tauri CLI writes the fields "timestamp:1794056108", "file:MindWork AI Studio.app.tar.gz",
    /// and "version:26.11.1", separated by tabs.
    /// </remarks>
    /// <param name="signature">The signature as latest.json holds it, base64-encoded.</param>
    /// <returns>The version without a leading v, e.g., 26.11.1, or null when the signature names none or cannot be read.</returns>
    public static string? ReadSignedVersion(string signature)
    {
        var bytes = new byte[signature.Length];
        if (!Convert.TryFromBase64String(signature.Trim(), bytes, out var length))
            return null;

        var text = Encoding.UTF8.GetString(bytes, 0, length);
        foreach (var line in text.Split('\n'))
        {
            if (!line.StartsWith(TRUSTED_COMMENT_PREFIX, StringComparison.Ordinal))
                continue;

            foreach (var field in line[TRUSTED_COMMENT_PREFIX.Length..].TrimEnd('\r').Split('\t'))
                if (field.StartsWith(SIGNED_VERSION_PREFIX, StringComparison.Ordinal))
                    return field[SIGNED_VERSION_PREFIX.Length..].Trim().TrimStart('v');
        }

        return null;
    }

    /// <summary>
    /// Makes the latest.json of one update source, whose download addresses point to that source.
    /// </summary>
    /// <param name="manifest">The latest.json of the release, which stays unchanged.</param>
    /// <param name="addressOfFile">Turns the name of a file of the release into its download address at the source.</param>
    /// <returns>A copy of the manifest with new download addresses and everything else, the signatures included, unchanged.</returns>
    public static JsonObject WithDownloadAddresses(JsonObject manifest, Func<string, string> addressOfFile)
    {
        var copy = (JsonObject)manifest.DeepClone();
        if (copy["platforms"] is not JsonObject platforms)
            return copy;

        foreach (var platform in platforms)
        {
            if (platform.Value is JsonObject entry && ReadString(entry, "url") is { } url)
                entry["url"] = addressOfFile(ReadFileName(url));
        }

        return copy;
    }

    /// <summary>
    /// Writes a latest.json, indented, in UTF-8 without a BOM.
    /// </summary>
    /// <param name="manifest">The manifest to write.</param>
    /// <param name="path">Where to write it; an existing file is replaced.</param>
    public static async Task WriteAsync(JsonObject manifest, string path)
    {
        await using var stream = File.Create(path);
        await using var writer = new Utf8JsonWriter(stream, WRITER_OPTIONS);
        manifest.WriteTo(writer);
    }

    private static string? ReadString(JsonNode? node, string propertyName) => node is JsonObject entry && entry[propertyName] is JsonValue value && value.TryGetValue(out string? text) ? text : null;
}