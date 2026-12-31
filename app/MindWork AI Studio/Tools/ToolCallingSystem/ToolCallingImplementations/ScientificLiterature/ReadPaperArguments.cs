using System.Text.Json;

using AIStudio.Tools.FileReading;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// The arguments of reading a paper: what the model reads about them, and how the tool reads them.
/// </summary>
internal static class ReadPaperArguments
{
    public const string ID_ARGUMENT = "id";

    private const int MAX_ID_CHARACTERS = 200;

    /// <summary>
    /// Describes the arguments for the model.
    /// </summary>
    public static JsonElement BuildSchema() => ToolParameterSchemaBuilder.Create()
        .RequiredString(ID_ARGUMENT, "The paper to read: its ID as search_literature returns it, such as arxiv:2305.06983v2, or its web address at arXiv. Without a version, the latest one is read. The address of its PDF file, such as https://arxiv.org/pdf/2305.06983v2, reads that file by its pages.")
        .OptionalInteger(FilePartArguments.FROM_ARGUMENT, "Optional: the line or page to start at, counted from 1, as outline, a hit, or next gives it. With neither from nor to, the outline and the beginning of the paper are read.")
        .OptionalInteger(FilePartArguments.TO_ARGUMENT, "Optional: the last line or page to read, as outline gives it for a section. Leave it out to read on as far as one part reaches.")
        .OptionalInteger(FilePartArguments.SKIP_CHARACTERS_ARGUMENT, "Optional: the number of characters at the start of that line or page to leave out, as next or a hit gives it. Leave it out otherwise.")
        .OptionalStringArray(FilePartArguments.PHRASES_ARGUMENT, $"Optional: 1 to {SearchPhrases.MAX_PHRASES} words or phrases to find in the paper instead of reading it, each a single line of at most {SearchPhrases.MAX_PHRASE_CHARACTERS} characters. A hit holds any of them. Leave it out to read the text.")
        .Build();

    /// <summary>
    /// Reads and checks the arguments.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="databases">The databases, which know their papers by their IDs and addresses.</param>
    /// <returns>What to read.</returns>
    /// <exception cref="ArgumentException">An argument is missing or invalid, or no database knows such an ID.</exception>
    public static ReadPaperRequest Read(JsonElement arguments, ScholarlyDatabases databases)
    {
        var from = ToolArgumentReader.ReadOptionalPositiveInt(arguments, FilePartArguments.FROM_ARGUMENT, "to start at the beginning");
        var to = ToolArgumentReader.ReadOptionalPositiveInt(arguments, FilePartArguments.TO_ARGUMENT, "to read on as far as one part reaches");
        if (from is { } first && to is { } last && first > last)
            throw new ArgumentException($"Argument '{FilePartArguments.FROM_ARGUMENT}' must not lie behind argument '{FilePartArguments.TO_ARGUMENT}', but the part would run from {first} back to {last}.");

        var skipCharacters = ToolArgumentReader.ReadOptionalPositiveInt(arguments, FilePartArguments.SKIP_CHARACTERS_ARGUMENT, "unless next or a hit names it") ?? 0;
        return new(ReadPaper(arguments, databases), new FilePartRequest(from, to, null, skipCharacters), HasPhrases(arguments) ? SearchPhrases.Read(arguments) : []);
    }

    /// <summary>
    /// Reads which paper the model wants.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="databases">The databases, which know their papers by their IDs and addresses.</param>
    /// <exception cref="ArgumentException">The argument is missing, or no database knows such an ID.</exception>
    public static PaperReference ReadPaper(JsonElement arguments, ScholarlyDatabases databases)
    {
        var id = ToolArgumentReader.ReadRequiredLine(arguments, ID_ARGUMENT, MAX_ID_CHARACTERS);
        return databases.FindPaper(id) ?? throw new ArgumentException($"Argument '{ID_ARGUMENT}' must be the ID of a paper as search_literature returns it, such as arxiv:2305.06983v2, or the web address of a paper at arXiv, but was '{id}'.");
    }

    // Many models pass null for what they leave out:
    private static bool HasPhrases(JsonElement arguments) => arguments.TryGetProperty(FilePartArguments.PHRASES_ARGUMENT, out var phrases) && phrases.ValueKind is not JsonValueKind.Null;
}