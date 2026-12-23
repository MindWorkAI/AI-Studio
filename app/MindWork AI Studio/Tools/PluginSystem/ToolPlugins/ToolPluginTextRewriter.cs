using AIStudio.Tools.Security;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// Goes over every text of a plugin which the model or the user reads, always in the same order, and puts in what it gets for each.
/// </summary>
/// <remarks>
/// The filter works on a list of texts, so a manifest is gone over twice: first to collect its texts,
/// then to put the filtered ones back. Doing both with the same code is what keeps the texts from
/// getting mixed up.<br/><br/>
/// The names of the connections, the titles of their fields, and the justifications of the permissions
/// reach no model, but the user reads them in the settings and in the consent, next to texts AI Studio
/// vouches for. They go through the filter as well, so that the user reads nothing the model would not
/// get either.
/// </remarks>
/// <param name="pluginName">The name of the plugin, which becomes part of the source of each text.</param>
/// <param name="rewrite">Returns the new text for a text and its source.</param>
internal sealed class ToolPluginTextRewriter(string pluginName, Func<string, PromptInjectionSource, string> rewrite)
{
    private readonly HashSet<string> changedToolKeys = new(StringComparer.Ordinal);
    private readonly HashSet<string> changedCollectionKeys = new(StringComparer.Ordinal);
    private readonly HashSet<string> changedConnectionKeys = new(StringComparer.Ordinal);
    private readonly HashSet<string> changedPermissionKeys = new(StringComparer.Ordinal);

    /// <summary>
    /// The keys of the tools with a text which changed.
    /// </summary>
    public IReadOnlySet<string> ChangedToolKeys => this.changedToolKeys;

    /// <summary>
    /// The keys of the collections with a text which changed.
    /// </summary>
    public IReadOnlySet<string> ChangedCollectionKeys => this.changedCollectionKeys;

    /// <summary>
    /// The keys of the connections with a text which changed.
    /// </summary>
    public IReadOnlySet<string> ChangedConnectionKeys => this.changedConnectionKeys;

    /// <summary>
    /// The keys of the permissions whose justification changed.
    /// </summary>
    public IReadOnlySet<string> ChangedPermissionKeys => this.changedPermissionKeys;

    /// <summary>
    /// Goes over the texts of a manifest.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <returns>The manifest with the new texts.</returns>
    public ToolPluginManifest Rewrite(ToolPluginManifest manifest) => manifest with
    {
        Connections = manifest.Connections.Select(this.Rewrite).ToList(),
        Permissions = manifest.Permissions.Select(this.Rewrite).ToList(),
        Collections = manifest.Collections.Select(this.Rewrite).ToList(),
        Tools = manifest.Tools.Select(this.Rewrite).ToList(),
    };

    private ToolPluginConnection Rewrite(ToolPluginConnection connection)
    {
        var visit = this.CreateVisitor(connection.Name, connection.Key, this.changedConnectionKeys);
        return connection with
        {
            Name = visit(connection.Name),
            Fields = connection.Fields.Select(field => field with { Title = visit(field.Title) }).ToList(),
        };
    }

    private ToolPluginPermission Rewrite(ToolPluginPermission permission)
    {
        var visit = this.CreateVisitor(permission.Key, permission.Key, this.changedPermissionKeys);
        return permission with { Justification = visit(permission.Justification) };
    }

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