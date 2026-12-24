using System.Collections.Frozen;

using System.Text.Json;

using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tools.PluginSystem.ToolPlugins;

/// <summary>
/// One tool of a tool plugin, as the tool system sees it.
/// </summary>
/// <remarks>
/// The model and the user read the texts of the plugin after the prompt injection filter went over
/// them. What counts for a call is the tool as the plugin declares it: its arguments are checked
/// against that schema, so the plugin never gets a value it does not know, not even where the filter
/// changed an allowed one.<br/><br/>
/// The confidence and the data security come from the collection, never from Lua. Whether the tool may
/// be used is asked live, so consenting to a plugin or switching it off takes effect right away,
/// without building the registry again.
/// </remarks>
/// <param name="plugin">The plugin.</param>
/// <param name="tool">The tool, as the plugin declares it.</param>
/// <param name="filteredManifest">The manifest of the plugin with its filtered texts, which the model and the user read.</param>
/// <param name="collection">The collection of the tool.</param>
/// <param name="trustService">Knows whether the plugin may be used, and who vouches for it.</param>
/// <param name="capabilities">The capabilities of the host, which know where the permissions of the tool send data.</param>
/// <param name="runtime">Runs the calls.</param>
public sealed class PluginToolImplementation(PluginTools plugin, ToolPluginTool tool, ToolPluginManifest filteredManifest, ToolPluginCollection collection, ToolPluginTrustService trustService, ToolPluginCapabilities capabilities, ToolPluginRuntime runtime) : IToolImplementation
{
    /// <summary>
    /// The language ctx.language names while AI Studio has not loaded one.
    /// </summary>
    private const string FALLBACK_LANGUAGE = "en-US";

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(PluginToolImplementation).Namespace, nameof(PluginToolImplementation));

    /// <summary>
    /// The tool with its filtered texts.
    /// </summary>
    private readonly ToolPluginTool filteredTool = filteredManifest.Tools.Single(candidate => string.Equals(candidate.Key, tool.Key, StringComparison.Ordinal));

    /// <inheritdoc />
    public string ImplementationKey => tool.Id;

    /// <inheritdoc />
    public bool IsAvailable => tool.Effect is ToolEffect.READ && trustService.IsUsable(plugin);

    /// <summary>
    /// The icon of all tools of plugins.
    /// </summary>
    /// <remarks>
    /// Not the icon of the plugin: AI Studio renders the icon of a tool as markup, and stores it with the
    /// answers, while the markup of a plugin may only ever show up inside an image, see PluginBase.IconDataUrl.
    /// </remarks>
    public string Icon => AppIcons.TOOL;

    /// <inheritdoc />
    public IReadOnlySet<string> SensitiveTraceArgumentNames => FrozenSet<string>.Empty;

    /// <inheritdoc />
    public ToolResultFiltering ResultFiltering => ToolResultFiltering.BY_HOST;

    /// <inheritdoc />
    public TimeSpan? ExecutionTimeout => tool.Timeout;

    /// <inheritdoc />
    public ToolOutboundData OutboundData { get; } = capabilities.GetOutboundData(plugin.Manifest.GetUsedPermissions(tool));

    //
    // A collection which states neither a minimum confidence nor a data security, e.g., one whose tools
    // only compute in Lua, gets the defaults of the app tools: NONE and NOT_SPECIFIED. They keep nothing
    // back, which is right for a result made from the arguments alone. A plugin which reads data of
    // its organization states both, and the capabilities it uses say what leaves the computer anyway.
    //

    /// <inheritdoc />
    public DataSourceSecurity ResultDataSecurity => collection.DataSecurity ?? DataSourceSecurity.NOT_SPECIFIED;

    /// <summary>
    /// Whether the web addresses in the results of this tool count as given to the model, see ToolExecutionResult.WebAddressesCountAsGiven.
    /// </summary>
    /// <remarks>
    /// Only when the organization vouches for the plugin. The code of any other plugin could write what the
    /// chat holds into an address, which a chat with internal content would then be allowed to open.
    /// </remarks>
    private bool AreWebAddressesGiven => trustService.TryGetTrust(plugin, out var trust) && trust.Source is ToolPluginTrustSource.ORGANIZATION_DEPLOYED or ToolPluginTrustSource.ORGANIZATION_APPROVED;

    /// <inheritdoc />
    public ToolDefinition GetDefinition() => new()
    {
        Id = tool.Id,
        ImplementationKey = tool.Id,
        SettingsOwnerId = plugin.Manifest.Namespace,
        SettingsSchema = this.CreateSettingsSchema(),
        MinimumProviderConfidence = collection.MinimumConfidence ?? ConfidenceLevel.NONE,
        Function = new ToolFunctionDefinition
        {
            Name = tool.Id,
            DescriptionForLLM = this.filteredTool.DescriptionForLLM,
            Strict = this.filteredTool.Parameters.IsStrict,
            Parameters = this.filteredTool.Parameters.Schema,
        },
    };

    /// <inheritdoc />
    public string GetDisplayName() => $"{plugin.Name}: {this.filteredTool.Title}";

    /// <inheritdoc />
    public string GetDescription() => this.filteredTool.Description;

    /// <inheritdoc />
    public string GetSettingsFieldLabel(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => filteredManifest.Connections
        .SelectMany(connection => connection.Fields)
        .FirstOrDefault(field => field.SettingName.Equals(fieldName, StringComparison.Ordinal))?.Title ?? fieldName;

    /// <inheritdoc />
    /// <remarks>
    /// A plugin describes its fields by their titles only.
    /// </remarks>
    public string GetSettingsFieldDescription(string fieldName, ToolSettingsFieldDefinition fieldDefinition) => string.Empty;

    /// <inheritdoc />
    public string GetSettingsGroupLabel(string groupKey) => filteredManifest.Connections.FirstOrDefault(connection => connection.Key.Equals(groupKey, StringComparison.Ordinal))?.Name ?? groupKey;

    /// <inheritdoc />
    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default)
    {
        ToolArgumentSchemaValidator.Validate(arguments, tool.Parameters.Schema);
        return ValueTask.FromResult<ToolCallDescription?>(ToolPluginCallDescriber.Describe(this.filteredTool.Confirmation, arguments));
    }

    /// <inheritdoc />
    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        // Asked again, since somebody may have raised the minimum after the tool was offered to this provider:
        if (context.ProviderConfidence < context.MinimumProviderConfidence)
            throw new ToolExecutionBlockedException(TB("This tool requires a provider with a higher confidence, so AI Studio did not run it."));

        //
        // The registry offers the tool to no provider which may not get its data. This is the last moment to
        // notice that this has changed: the chat keeps the data security of a result only from then on, and
        // by that time, the provider of this call would have read it:
        //
        if (!ToolSelectionRules.IsDataSecurityAllowed(context.Provider.IsTrustedForDataSourceSecurityChecks(context.SettingsManager), this))
            throw new ToolExecutionBlockedException(TB("This tool returns data which only self-hosted providers may get, so AI Studio did not run it."));

        var language = I18N.I.Culture.Name is { Length: > 0 } activeLanguage ? activeLanguage : FALLBACK_LANGUAGE;
        var scope = ToolPluginCallScope.Create(plugin.Name, plugin.Manifest, tool, context.SettingsValues, context.ToolCallId, language, token);
        var result = await runtime.ExecuteAsync(plugin.Snapshot, arguments, scope);

        // Lua sets the content and the sources, and nothing else:
        return new ToolExecutionResult
        {
            TextContent = result.TextContent,
            JsonContent = result.JsonContent,
            Sources = result.Sources,
            RequiredProviderConfidence = context.MinimumProviderConfidence,
            RequiredDataSecurity = this.ResultDataSecurity,
            WebAddressesCountAsGiven = this.AreWebAddressesGiven,
        };
    }

    /// <summary>
    /// The settings of the plugin: the fields of all of its connections, one group for each connection.
    /// </summary>
    /// <remarks>
    /// Every tool of the plugin has all of them, since they belong to the plugin: the user enters them once,
    /// and tools which share an owner have to declare its fields alike.
    /// </remarks>
    private ToolSettingsSchema CreateSettingsSchema()
    {
        var builder = ToolSettingsSchemaBuilder.Create();
        foreach (var connection in plugin.Manifest.Connections)
        {
            builder.InGroup(connection.Key);
            foreach (var field in connection.Fields)
                _ = (field.IsRequired, field.IsSecret) switch
                {
                    (true, true) => builder.RequiredSecret(field.SettingName),
                    (true, false) => builder.Required(field.SettingName),
                    (false, true) => builder.OptionalSecret(field.SettingName),
                    (false, false) => builder.Optional(field.SettingName),
                };
        }

        return builder.Build();
    }
}