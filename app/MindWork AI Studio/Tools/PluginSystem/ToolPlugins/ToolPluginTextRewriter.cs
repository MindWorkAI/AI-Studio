using AIStudio.Tools.Security;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Goes over every text of the tools and collections of a plugin, always in the same order, and puts in what it gets for each.
/// </summary>
/// <remarks>
/// The filter works on a list of texts, so a manifest is gone over twice: first to collect its texts,
/// then to put the filtered ones back. Doing both with the same code is what keeps the texts from
/// getting mixed up.<br/><br/>
/// The texts of connections and the justifications of permissions are left out: only the user reads
/// them, in the settings and in the consent, and no model does.
/// </remarks>
/// <param name="pluginName">The name of the plugin, which becomes part of the source of each text.</param>
/// <param name="rewrite">Returns the new text for a text and its source.</param>
internal sealed class ToolPluginTextRewriter(string pluginName, Func<string, PromptInjectionSource, string> rewrite)
{
    private readonly HashSet<string> changedToolKeys = new(StringComparer.Ordinal);
    private readonly HashSet<string> changedCollectionKeys = new(StringComparer.Ordinal);

    /// <summary>
    /// The keys of the tools with a text which changed.
    /// </summary>
    public IReadOnlySet<string> ChangedToolKeys => this.changedToolKeys;

    /// <summary>
    /// The keys of the collections with a text which changed.
    /// </summary>
    public IReadOnlySet<string> ChangedCollectionKeys => this.changedCollectionKeys;

    /// <summary>
    /// Goes over the texts of a manifest.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <returns>The manifest with the new texts.</returns>
    public ToolPluginManifest Rewrite(ToolPluginManifest manifest) => manifest with
    {
        Collections = manifest.Collections.Select(this.Rewrite).ToList(),
        Tools = manifest.Tools.Select(this.Rewrite).ToList(),
    };

    private ToolPluginCollection Rewrite(ToolPluginCollection collection)
    {
        var visit = this.CreateVisitor(collection.Name, collection.Key, this.changedCollectionKeys);
        return collection with
        {
            Name = visit(collection.Name),
            Description = visit(collection.Description),
            DescriptionForLLM = visit(collection.DescriptionForLLM),
            SystemPrompt = visit(collection.SystemPrompt),
        };
    }

    private ToolPluginTool Rewrite(ToolPluginTool tool)
    {
        var visit = this.CreateVisitor(tool.Title, tool.Key, this.changedToolKeys);
        return tool with
        {
            Title = visit(tool.Title),
            Description = visit(tool.Description),
            DescriptionForLLM = visit(tool.DescriptionForLLM),
            Parameters = ToolPluginParameterSchemaReader.RewriteTexts(tool.Parameters, visit),
            Confirmation = tool.Confirmation.Select((sentence, index) => RewriteSentence(sentence, tool.Parameters, index is 0, visit)).ToList(),
        };
    }

    private static ToolPluginConfirmationSentence RewriteSentence(ToolPluginConfirmationSentence sentence, ToolPluginParameterSchema parameters, bool isFirst, Func<string, string> visit)
    {
        var newText = visit(sentence.Text);
        return string.Equals(newText, sentence.Text, StringComparison.Ordinal)
            ? sentence
            : ToolPluginConfirmationReader.ReadFiltered(newText, parameters, isFirst);
    }

    /// <summary>
    /// Creates what goes over the texts of one tool or collection, and notes its key once a text changed.
    /// </summary>
    private Func<string, string> CreateVisitor(string title, string key, HashSet<string> changedKeys)
    {
        var source = PromptInjectionSource.ToolDefinition($"{pluginName}: {title}");
        return text =>
        {
            var newText = rewrite(text, source);
            if (!string.Equals(newText, text, StringComparison.Ordinal))
                changedKeys.Add(key);

            return newText;
        };
    }
}