using System.Text;

using AIStudio.Chat;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;

using SharedTools;

using LuaTable = Lua.LuaTable;

namespace AIStudio.Settings;

public record ChatTemplate(
    uint Num,
    string Id,
    string Name,
    string SystemPrompt,
    string PredefinedUserPrompt,
    List<ContentBlock> ExampleConversation,
    List<FileAttachment> FileAttachments,
    bool AllowProfileUsage,
    bool IsEnterpriseConfiguration = false,
    Guid EnterpriseConfigurationPluginId = default) : ConfigurationBaseObject
{
    //
    // The properties of the parameters, declared again to be settable. The source generation of System.Text.Json
    // sets every init-only property while it creates the object, also one missing in the JSON, so its value from
    // the parameterless constructor would get lost. Keep them first and in the order of the parameters, which is
    // the order they get stored in:
    //
    public override uint Num { get; set; } = Num;
    public override string Id { get; set; } = Id;
    public override string Name { get; set; } = Name;
    public string SystemPrompt { get; set; } = SystemPrompt;
    public string PredefinedUserPrompt { get; set; } = PredefinedUserPrompt;
    public List<ContentBlock> ExampleConversation { get; set; } = ExampleConversation;
    public List<FileAttachment> FileAttachments { get; set; } = FileAttachments;
    public bool AllowProfileUsage { get; set; } = AllowProfileUsage;
    public override bool IsEnterpriseConfiguration { get; set; } = IsEnterpriseConfiguration;
    public override Guid EnterpriseConfigurationPluginId { get; set; } = EnterpriseConfigurationPluginId;

    private const string ATTACHMENTS_DIRECTORY = "attachments";

    public ChatTemplate() : this(0, Guid.Empty.ToString(), string.Empty, string.Empty, string.Empty, [], [], false)
    {
    }

    /// <summary>
    /// The tools this template preselects for a chat started with it.
    /// </summary>
    /// <remarks>
    /// Null means the template says nothing about tools, so the chat starts with the tools chosen
    /// as its default in the app settings. An empty set is the opposite statement: this template
    /// wants no tools at all, whatever that default says.<br/><br/>
    /// A preselection, not a limit: the user changes the selection in the chat as usual, and a
    /// tool still has to meet the confidence requirements of the provider in use.
    /// </remarks>
    public HashSet<string>? ToolIds { get; set; }

    /// <summary>
    /// The data source options a chat started with this template begins with.
    /// </summary>
    /// <remarks>
    /// Null means the template says nothing, so the chat starts with the data source defaults from
    /// the app settings. Anything else is the template's own answer, and it carries more than a
    /// list of sources: whether data sources are used at all, whether an AI operation picks them, and
    /// whether the retrieved data is validated.
    /// </remarks>
    public DataSourceOptions? DataSourceOptions { get; set; }

    /// <summary>
    /// The profile this template preselects for a chat started with it.
    /// </summary>
    /// <remarks>
    /// Null means the template says nothing about profiles, so the chat keeps the profile it would
    /// start with anyway: the default of the chat settings, or the one the user picked. The ID of
    /// Profile.NO_PROFILE is a statement of its own: such chats start without a profile, whatever
    /// that default says.<br/><br/>
    /// A preselection, not a limit: the user picks another profile in the chat as usual. It means
    /// nothing for a template which does not allow profiles, and a profile which is gone leaves the
    /// chat default in place.
    /// </remarks>
    public string? ProfileId { get; set; }

    /// <summary>
    /// The provider, and with it the model, this template preselects for a chat started with it.
    /// </summary>
    /// <remarks>
    /// Null means the template says nothing, so the chat starts with the provider it would start
    /// with anyway. A preselection, not a limit, and no way around the confidence levels either: a
    /// provider which is gone, or which may not be used for chats, leaves the chat to start as if
    /// the template said nothing.
    /// </remarks>
    public string? ProviderId { get; set; }

    /// <summary>
    /// The name of the workspace a chat started with this template is kept in.
    /// </summary>
    /// <remarks>
    /// Null means the template says nothing, so the chat goes where it would go anyway. A name
    /// rather than an ID: a workspace has an ID of its own on every computer, so a configuration
    /// plugin has no other way to name one. Like for an assistant chat launcher, the workspace is
    /// created when it does not exist yet; on the chat page only with the first message of the chat,
    /// so that trying out a template creates no workspace.<br/><br/>
    /// It only fills in where a chat would belong to no workspace otherwise. A chat started in a
    /// workspace on purpose, for example from the workspace list, stays there, and so does every
    /// chat while workspaces are switched off.
    /// </remarks>
    public string? WorkspaceName { get; set; }

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ChatTemplate).Namespace, nameof(ChatTemplate));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ChatTemplate).Namespace, nameof(ChatTemplate));
    
    private static readonly ILogger<ChatTemplate> LOGGER = Program.LOGGER_FACTORY.CreateLogger<ChatTemplate>();
    
    public static readonly ChatTemplate NO_CHAT_TEMPLATE = new()
    {
        Name = TB("Use no chat template"), // Cannot be localized due to being a static readonly field
        SystemPrompt = string.Empty,
        PredefinedUserPrompt = string.Empty,
        Id = Guid.Empty.ToString(),
        Num = uint.MaxValue,
        ExampleConversation = [],
        FileAttachments = [],
        AllowProfileUsage = true,
        ToolIds = null,
        DataSourceOptions = null,
        ProfileId = null,
        ProviderId = null,
        WorkspaceName = null,
        EnterpriseConfigurationPluginId = Guid.Empty,
        IsEnterpriseConfiguration = false,
    };
    
    #region Overrides of ValueType

    /// <summary>
    /// Returns a string that represents the profile in a human-readable format.
    /// </summary>
    /// <returns>A string that represents the profile in a human-readable format.</returns>
    public override string ToString() => this.GetSafeName();

    #endregion

    /// <summary>
    /// Whether this template starts its chats without a profile, whatever the default says.
    /// </summary>
    /// <remarks>
    /// That is a statement of its own, made with the ID of the no-profile entry, see ProfileId. It
    /// names no profile which could be missing on another computer. A method rather than a property,
    /// so that it does not end up in the stored settings.
    /// </remarks>
    public bool StartsWithoutProfile() => string.Equals(this.ProfileId, Profile.NO_PROFILE.Id, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the name of this chat template. If it is the NO_CHAT_TEMPLATE, it returns a localized string.
    /// </summary>
    /// <remarks>
    /// Why not using the Name property directly? Because the Name property of NO_CHAT_TEMPLATE cannot be
    /// localized because it is a static readonly field. So we need this method to return a localized
    /// string instead.
    /// </remarks>
    /// <returns>The name of this chat template.</returns>
    public string GetSafeName()
    {
        if(this == NO_CHAT_TEMPLATE)
            return TB("Use no chat template");
        
        return this.Name;
    }
    
    public string ToSystemPrompt()
    {
        if(this.Num == uint.MaxValue)
            return string.Empty;

        return this.SystemPrompt;
    }

    /// <summary>
    /// What every chat started with this template demands, because of the chats its messages were taken from.
    /// </summary>
    /// <remarks>
    /// A template made from a chat takes the messages of that chat along, and each of them carries what
    /// the chat demanded, see ContentBlock.OriginRestrictions. The template demands what its messages
    /// demand: once the last message of such a chat is removed, nothing of the chat is left. A message
    /// which is edited keeps what it carries, since nobody can tell what of its content is left, and a
    /// message written by hand carries nothing. A method rather than a property, so that it does not
    /// end up in the stored settings.
    /// </remarks>
    /// <returns>The stricter one of each part of what the messages carry, or NONE.</returns>
    public ChatRestrictions CollectRestrictions() => ChatRestrictions.CollectFrom(this.ExampleConversation);

    /// <summary>
    /// Puts the example conversation of this template into the given chat, together with what it demands.
    /// </summary>
    /// <remarks>
    /// Every place which starts a chat with a template goes through here, so no chat gets messages taken
    /// from another chat without the restrictions of that chat, see CollectRestrictions. The chat gets
    /// copies of the messages, since the template must not change along with the chat. A chat which
    /// demands more already keeps that: restrictions only tighten.
    /// </remarks>
    /// <param name="chat">The chat which starts with this template.</param>
    public void AddExampleConversationTo(ChatThread chat)
    {
        chat.Blocks.AddRange(this.ExampleConversation.Select(block => block.DeepClone()));
        chat.RequireRestrictions(this.CollectRestrictions());
    }

    /// <summary>
    /// Decides whose tools a chat started by a launcher begins with.
    /// </summary>
    /// <remarks>
    /// A launcher may name tools itself and may choose a chat template which names tools as well.
    /// When both do, the template wins as a whole — the same rule as for the data sources, so that
    /// nobody has to remember two of them.
    /// </remarks>
    /// <param name="chatTemplate">The chat template the launcher opens its chat with.</param>
    /// <param name="launcherToolIds">The tools the launcher names itself, or null when it names none.</param>
    /// <returns>The tools to start with — null when neither says anything, which leaves the chat default in place — and whether the launcher's own choice was dropped for it.</returns>
    public static ChatTemplateToolChoice ChooseToolIds(ChatTemplate chatTemplate, IReadOnlyCollection<string>? launcherToolIds)
    {
        if (chatTemplate.ToolIds is not { } templateToolIds)
            return new(launcherToolIds, false);

        return new(templateToolIds, launcherToolIds is not null);
    }

    /// <summary>
    /// Decides whose data source options a chat started by a launcher begins with.
    /// </summary>
    /// <remarks>
    /// The two sides are not equally expressive: a launcher can only ever say "these sources, picked
    /// by hand", while a chat template carries the whole options and can also say "let an AI operation pick
    /// them for each message". Mixing them field by field would produce something neither of them
    /// asked for, so the template wins as a whole.
    /// </remarks>
    /// <param name="chatTemplate">The chat template the launcher opens its chat with.</param>
    /// <param name="launcherOptions">The options built from the data sources the launcher names, or null when it names none.</param>
    /// <returns>The options to start with — null when neither says anything, which leaves the chat default in place — and whether the launcher's own choice was dropped for them.</returns>
    public static ChatTemplateDataSourceChoice ChooseDataSourceOptions(ChatTemplate chatTemplate, DataSourceOptions? launcherOptions)
    {
        if (chatTemplate.DataSourceOptions is not { } templateOptions)
            return new(launcherOptions, false);

        return new(templateOptions.CreateCopy(), launcherOptions is not null);
    }

    /// <summary>
    /// Names the preselected data sources which exist on this machine only.
    /// </summary>
    /// <remarks>
    /// Such a source is a sensible choice inside a chat and a dead end in an export: its ID travels
    /// into the plugin unchanged, and on the machine which reads that plugin it points at nothing.
    /// Only ERI sources describe something the whole organization can reach, which is why they are
    /// also the only ones the app offers an export for.<br/><br/>
    /// IDs which match no configured source at all are left out. Those are covered by the note the
    /// export writes above the data source IDs anyway, and the name to warn about is missing.
    /// </remarks>
    /// <param name="chatTemplate">The chat template about to be exported.</param>
    /// <param name="configuredDataSources">The data sources configured on this machine.</param>
    /// <returns>The names of the preselected local data sources, in the order they are configured in.</returns>
    public static IReadOnlyList<string> GetPreselectedLocalDataSourceNames(ChatTemplate chatTemplate, IEnumerable<IDataSource> configuredDataSources)
    {
        if (chatTemplate.DataSourceOptions is not { PreselectedDataSourceIds.Count: > 0 } options)
            return [];

        var preselectedIds = options.PreselectedDataSourceIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return configuredDataSources
            .Where(source => source is IInternalDataSource && preselectedIds.Contains(source.Id))
            .Select(source => source.Name)
            .ToList();
    }

    public static bool TryParseChatTemplateTable(int idx, LuaTable table, Guid configPluginId, string pluginPath, out ConfigurationBaseObject template)
    {
        template = NO_CHAT_TEMPLATE;
        if (!table.TryGetValue("Id", out var idValue) || !idValue.TryRead<string>(out var idText) || !Guid.TryParse(idText, out var id))
        {
            LOGGER.LogWarning($"The configured chat template {idx} does not contain a valid ID. The ID must be a valid GUID.");
            return false;
        }
        
        if (!table.TryGetValue("Name", out var nameValue) || !nameValue.TryRead<string>(out var name))
        {
            LOGGER.LogWarning($"The configured chat template {idx} does not contain a valid name.");
            return false;
        }
        
        if (!table.TryGetValue("SystemPrompt", out var sysPromptValue) || !sysPromptValue.TryRead<string>(out var systemPrompt))
        {
            LOGGER.LogWarning($"The configured chat template {idx} does not contain a valid system prompt.");
            return false;
        }
        
        var predefinedUserPrompt = string.Empty;
        if (table.TryGetValue("PredefinedUserPrompt", out var preUserValue) && preUserValue.TryRead<string>(out var preUser))
            predefinedUserPrompt = preUser;
        
        var allowProfileUsage = false;
        if (table.TryGetValue("AllowProfileUsage", out var allowProfileValue) && allowProfileValue.TryRead<bool>(out var allow))
            allowProfileUsage = allow;

        var fileAttachments = ParseFileAttachments(idx, table, pluginPath);

        var profileId = ParseOptionalId(idx, table, "ProfileId", allowEmpty: true);
        if (profileId is not null && !allowProfileUsage)
            LOGGER.LogWarning("The chat template {IdxChatTemplate} preselects a profile but does not allow profiles. Chats started with it ignore that profile.", idx);

        template = new ChatTemplate
        {
            Num = 0, // will be set later by the PluginConfigurationObject
            Id = id.ToString(),
            Name = name,
            SystemPrompt = systemPrompt,
            PredefinedUserPrompt = predefinedUserPrompt,
            ExampleConversation = ParseExampleConversation(idx, table),
            FileAttachments = fileAttachments,
            AllowProfileUsage = allowProfileUsage,
            ToolIds = ParseToolIds(idx, table),
            DataSourceOptions = ParseDataSourceOptions(idx, table),
            ProfileId = profileId,
            ProviderId = ParseOptionalId(idx, table, "ProviderId", allowEmpty: false),
            WorkspaceName = ParseWorkspaceName(idx, table),
            IsEnterpriseConfiguration = true,
            EnterpriseConfigurationPluginId = configPluginId,
        };
        
        return true;
    }
    
    private static List<ContentBlock> ParseExampleConversation(int idx, LuaTable table)
    {
        var exampleConversation = new List<ContentBlock>();
        if (!table.TryGetValue("ExampleConversation", out var exConvValue) || !exConvValue.TryRead<LuaTable>(out var exConvTable))
            return exampleConversation;
        
        var numBlocks = exConvTable.ArrayLength;
        for (var j = 1; j <= numBlocks; j++)
        {
            var blockValue = exConvTable[j];
            if (!blockValue.TryRead<LuaTable>(out var blockTable))
            {
                LOGGER.LogWarning($"The ExampleConversation entry {j} in chat template {idx} is not a valid table.");
                continue;
            }
            
            if (!blockTable.TryGetValue("Role", out var roleValue) || !roleValue.TryRead<string>(out var roleText) || !Enum.TryParse<ChatRole>(roleText, true, out var parsedRole))
            {
                LOGGER.LogWarning($"The ExampleConversation entry {j} in chat template {idx} does not contain a valid role.");
                continue;
            }

            if (!blockTable.TryGetValue("Content", out var contentValue) || !contentValue.TryRead<string>(out var content))
            {
                LOGGER.LogWarning($"The ExampleConversation entry {j} in chat template {idx} does not contain a valid content message.");
                continue;
            }
                
            if (string.IsNullOrWhiteSpace(content))
            {
                LOGGER.LogWarning($"The ExampleConversation entry {j} in chat template {idx} contains an empty content message.");
                continue;
            }
                
            exampleConversation.Add(new ContentBlock
            {
                Time = DateTimeOffset.UtcNow,
                Role = parsedRole,
                Content = new ContentText { Text = content },
                ContentType = ContentType.TEXT,
                HideFromUser = true,
            });
        }

        return exampleConversation;
    }

    /// <remarks>
    /// A missing list and an empty one mean different things here, so an empty one must not fall
    /// back to null: the template then states that it wants no tools. The assistant plugins reject
    /// an empty list instead, because there it carries no meaning at all.
    /// </remarks>
    private static HashSet<string>? ParseToolIds(int idx, LuaTable table)
    {
        if (!table.TryGetValue("ToolIds", out var toolIdsValue) || !toolIdsValue.TryRead<LuaTable>(out var toolIdsTable))
            return null;

        var toolIds = new HashSet<string>(StringComparer.Ordinal);
        var numToolIds = toolIdsTable.ArrayLength;
        for (var toolNum = 1; toolNum <= numToolIds; toolNum++)
        {
            if (!toolIdsTable[toolNum].TryRead<string>(out var toolId) || string.IsNullOrWhiteSpace(toolId))
            {
                LOGGER.LogWarning("The ToolIds entry {ToolNum} in chat template {IdxChatTemplate} is not a valid tool ID and will be ignored.", toolNum, idx);
                continue;
            }

            toolIds.Add(toolId.Trim());
        }

        return toolIds;
    }

    /// <remarks>
    /// The empty GUID is a statement for a profile — start without one — but names no provider at
    /// all, hence the switch. Anything which is no GUID cannot point at a provider or profile and is
    /// dropped, so that the template still works, with the chat defaults in its place.
    /// </remarks>
    private static string? ParseOptionalId(int idx, LuaTable table, string fieldName, bool allowEmpty)
    {
        if (!table.TryGetValue(fieldName, out var idValue))
            return null;

        if (!idValue.TryRead<string>(out var idText) || !Guid.TryParse(idText, out var id) || (!allowEmpty && id == Guid.Empty))
        {
            LOGGER.LogWarning("The {FieldName} of chat template {IdxChatTemplate} is not a valid ID and will be ignored.", fieldName, idx);
            return null;
        }

        return id.ToString();
    }

    /// <remarks>
    /// An empty name would mean "no workspace", which is what a template says by leaving the field
    /// out. So it is dropped, with a warning, as is anything which is no text.
    /// </remarks>
    private static string? ParseWorkspaceName(int idx, LuaTable table)
    {
        if (!table.TryGetValue("WorkspaceName", out var workspaceNameValue))
            return null;

        if (!workspaceNameValue.TryRead<string>(out var workspaceName) || string.IsNullOrWhiteSpace(workspaceName))
        {
            LOGGER.LogWarning("The WorkspaceName of chat template {IdxChatTemplate} is not a valid name and will be ignored.", idx);
            return null;
        }

        return workspaceName.Trim();
    }

    private static DataSourceOptions? ParseDataSourceOptions(int idx, LuaTable table)
    {
        if (!table.TryGetValue("DataSourceOptions", out var optionsValue) || !optionsValue.TryRead<LuaTable>(out var optionsTable))
            return null;

        //
        // Writing this table at all is already the statement that the template wants data sources,
        // hence the switch starts enabled here. Everywhere else in the app, data sources start
        // switched off.
        //
        var disableDataSources = false;
        if (optionsTable.TryGetValue("DisableDataSources", out var disableValue) && disableValue.TryRead<bool>(out var disable))
            disableDataSources = disable;

        var automaticSelection = false;
        if (optionsTable.TryGetValue("AutomaticDataSourceSelection", out var automaticSelectionValue) && automaticSelectionValue.TryRead<bool>(out var automaticSelectionFlag))
            automaticSelection = automaticSelectionFlag;

        var automaticValidation = false;
        if (optionsTable.TryGetValue("AutomaticValidation", out var automaticValidationValue) && automaticValidationValue.TryRead<bool>(out var automaticValidationFlag))
            automaticValidation = automaticValidationFlag;

        return new DataSourceOptions
        {
            DisableDataSources = disableDataSources,
            AutomaticDataSourceSelection = automaticSelection,
            AutomaticValidation = automaticValidation,
            RetrievalMode = ParseRetrievalMode(idx, optionsTable),
            PreselectedDataSourceIds = ParsePreselectedDataSourceIds(idx, optionsTable),
        };
    }

    /// <remarks>
    /// Like the other options, a template which leaves this out does not take it from the chat
    /// defaults: it gets semantic search, the default everywhere. Only a name counts, see EnumNames.
    /// </remarks>
    private static DataSourceRetrievalMode ParseRetrievalMode(int idx, LuaTable optionsTable)
    {
        if (!optionsTable.TryGetValue("RetrievalMode", out var retrievalModeValue))
            return DataSourceRetrievalMode.SEMANTIC_SEARCH;

        if (retrievalModeValue.TryRead<string>(out var retrievalModeText) && DataSourceRetrievalMode.TryParseName(retrievalModeText, out var retrievalMode))
            return retrievalMode;

        LOGGER.LogWarning("The RetrievalMode of chat template {IdxChatTemplate} is not one of {RetrievalModes}. The template uses semantic search instead.", idx, string.Join(", ", Enum.GetNames<DataSourceRetrievalMode>()));
        return DataSourceRetrievalMode.SEMANTIC_SEARCH;
    }

    /// <remarks>
    /// The IDs stay strings instead of being parsed as GUIDs: a data source of another
    /// configuration may carry an ID which is none, and rejecting it here would make it
    /// unreferenceable for no gain.
    /// </remarks>
    private static List<string> ParsePreselectedDataSourceIds(int idx, LuaTable optionsTable)
    {
        var dataSourceIds = new List<string>();
        if (!optionsTable.TryGetValue("PreselectedDataSourceIds", out var idsValue) || !idsValue.TryRead<LuaTable>(out var idsTable))
            return dataSourceIds;

        var numIds = idsTable.ArrayLength;
        for (var idNum = 1; idNum <= numIds; idNum++)
        {
            if (!idsTable[idNum].TryRead<string>(out var dataSourceId) || string.IsNullOrWhiteSpace(dataSourceId))
            {
                LOGGER.LogWarning("The PreselectedDataSourceIds entry {IdNum} in chat template {IdxChatTemplate} is not a valid data source ID and will be ignored.", idNum, idx);
                continue;
            }

            dataSourceIds.Add(dataSourceId.Trim());
        }

        return dataSourceIds;
    }

    private static List<FileAttachment> ParseFileAttachments(int idx, LuaTable table, string pluginPath)
    {
        var fileAttachments = new List<FileAttachment>();
        if (!table.TryGetValue("FileAttachments", out var fileAttValue) || !fileAttValue.TryRead<LuaTable>(out var fileAttTable))
            return fileAttachments;

        var numAttachments = fileAttTable.ArrayLength;
        for (var attachmentNum = 1; attachmentNum <= numAttachments; attachmentNum++)
        {
            var attachmentValue = fileAttTable[attachmentNum];
            if (!attachmentValue.TryRead<string>(out var filePath))
            {
                LOGGER.LogWarning("The FileAttachments entry {AttachmentNum} in chat template {IdxChatTemplate} is not a valid string.", attachmentNum, idx);
                continue;
            }

            if (TryResolveFileAttachmentPath(idx, attachmentNum, filePath, pluginPath, out var resolvedFilePath))
                fileAttachments.Add(FileAttachment.FromPath(resolvedFilePath));
        }

        return fileAttachments;
    }

    private static bool TryResolveFileAttachmentPath(int idx, int attachmentNum, string filePath, string pluginPath, out string resolvedFilePath)
    {
        resolvedFilePath = filePath;
        if (string.IsNullOrWhiteSpace(filePath))
        {
            LOGGER.LogWarning("The FileAttachments entry {AttachmentNum} in chat template {IdxChatTemplate} is empty.", attachmentNum, idx);
            return false;
        }

        if (Path.IsPathFullyQualified(filePath))
            return true;

        if (string.IsNullOrWhiteSpace(pluginPath))
        {
            LOGGER.LogWarning("The relative FileAttachments entry {AttachmentNum} in chat template {IdxChatTemplate} cannot be resolved because the plugin path is unknown.", attachmentNum, idx);
            return false;
        }

        var pluginRoot = Path.GetFullPath(pluginPath);
        var relativePath = filePath
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar);
        
        if (relativePath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Any(segment => segment == ".."))
        {
            LOGGER.LogWarning("The relative FileAttachments entry {AttachmentNum} in chat template {IdxChatTemplate} contains '..' path segments and will be ignored.", attachmentNum, idx);
            return false;
        }

        var combinedPath = Path.GetFullPath(Path.Combine(pluginRoot, relativePath));
        if (!PathTools.IsInsideDirectory(pluginRoot, combinedPath))
        {
            LOGGER.LogWarning("The relative FileAttachments entry {AttachmentNum} in chat template {IdxChatTemplate} points outside of the plugin folder and will be ignored.", attachmentNum, idx);
            return false;
        }

        resolvedFilePath = combinedPath;
        return true;
    }

    /// <summary>
    /// Whether this template can be exported at all, as a configuration plugin or a snippet.
    /// </summary>
    /// <remarks>
    /// Asked before the export asks the user anything, such as about internal content, local data
    /// sources, or a folder, so that nobody answers questions for an export which is refused afterward,
    /// e.g., for a message which is no text.
    /// </remarks>
    /// <param name="issue">Why the template cannot be exported, or empty.</param>
    /// <returns>True when the template can be exported.</returns>
    public bool CanBeExported(out string issue) => this.TryBuildExampleConversationLua(out _, out issue);

    public bool TryExportAsConfigurationSection(out string luaCode, out string issue) => this.TryExportAsConfigurationSection(null, Guid.NewGuid().ToString(), out luaCode, out issue);
    
    private bool TryExportAsConfigurationSection(IReadOnlyList<string>? fileAttachmentPaths, string exportId, out string luaCode, out string issue)
    {
        luaCode = string.Empty;
        issue = string.Empty;
        if (!this.TryBuildExampleConversationLua(out var exampleConversationLua, out issue))
            return false;

        return this.TryExportAsConfigurationSection(fileAttachmentPaths, exportId, exampleConversationLua, out luaCode, out issue);
    }

    private bool TryExportAsConfigurationSection(IReadOnlyList<string>? fileAttachmentPaths, string exportId, string exampleConversationLua, out string luaCode, out string issue)
    {
        issue = string.Empty;
        var fileAttachmentsLua = this.BuildFileAttachmentsLua(fileAttachmentPaths);

        //
        // These may be absent entirely, because saying nothing about the profile, the provider, the
        // workspace, the tools, or the data sources is a statement of its own. They therefore bring
        // their own line break and indentation instead of sitting on a line of the template:
        //
        var profileIdLua = BuildOptionalStringLua("ProfileId", this.ProfileId);
        var providerIdLua = BuildOptionalStringLua("ProviderId", this.ProviderId);
        var workspaceNameLua = BuildOptionalStringLua("WorkspaceName", this.WorkspaceName);
        var toolIdsLua = this.BuildToolIdsLua();
        var dataSourceOptionsLua = this.BuildDataSourceOptionsLua();

        luaCode = $$"""
                    {{this.BuildProviderAndProfileIdNote()}}{{this.BuildDataSourceIdNote()}}CONFIG["CHAT_TEMPLATES"][#CONFIG["CHAT_TEMPLATES"]+1] = {
                        ["Id"] = "{{LuaTools.EscapeLuaString(exportId)}}",
                        ["Name"] = {{LuaTools.ToLuaStringLiteral(this.Name)}},
                        ["SystemPrompt"] = {{LuaTools.ToLuaStringLiteral(this.SystemPrompt)}},
                        ["PredefinedUserPrompt"] = {{LuaTools.ToLuaStringLiteral(this.PredefinedUserPrompt)}},
                        ["AllowProfileUsage"] = {{this.AllowProfileUsage.ToString().ToLowerInvariant()}},
                        ["FileAttachments"] = {{fileAttachmentsLua}},
                        ["ExampleConversation"] = {{exampleConversationLua}},{{profileIdLua}}{{providerIdLua}}{{workspaceNameLua}}{{toolIdsLua}}{{dataSourceOptionsLua}}
                    }
                    """;
        return true;
    }

    public bool TryExportAsConfigurationSectionWithPackagedAttachments(string pluginDirectory, out string luaCode, out string issue)
    {
        luaCode = string.Empty;
        issue = string.Empty;
        var exportId = Guid.NewGuid().ToString();

        if (!this.TryBuildExampleConversationLua(out var exampleConversationLua, out issue))
            return false;

        if (this.FileAttachments.Count == 0)
            return this.TryExportAsConfigurationSection(null, exportId, exampleConversationLua, out luaCode, out issue);

        if (string.IsNullOrWhiteSpace(pluginDirectory) || !File.Exists(Path.Combine(pluginDirectory, "plugin.lua")))
        {
            issue = TA("Please select a valid configuration plugin folder. The folder must contain a plugin.lua file.");
            return false;
        }

        var sourcePaths = new List<string>();
        foreach (var attachment in this.FileAttachments)
        {
            if (string.IsNullOrWhiteSpace(attachment.FilePath) || !File.Exists(attachment.FilePath))
            {
                issue = string.Format(TB("Cannot package the attachment '{0}' because the file does not exist."), attachment.FileName);
                return false;
            }

            sourcePaths.Add(attachment.FilePath);
        }

        var targetDirectory = Path.Combine(pluginDirectory, ATTACHMENTS_DIRECTORY, exportId);
        var relativeAttachmentPaths = new List<string>();
        var usedFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            Directory.CreateDirectory(targetDirectory);
            foreach (var sourcePath in sourcePaths)
            {
                var targetFileName = CreateUniqueAttachmentFileName(sourcePath, usedFileNames);
                var targetPath = Path.Combine(targetDirectory, targetFileName);
                File.Copy(sourcePath, targetPath, overwrite: false);
                relativeAttachmentPaths.Add($"{ATTACHMENTS_DIRECTORY}/{exportId}/{targetFileName}");
            }
        }
        catch (Exception e)
        {
            try
            {
                if (Directory.Exists(targetDirectory))
                    Directory.Delete(targetDirectory, true);
            }
            catch
            {
                // Keep the original packaging error as the user-facing issue.
            }

            issue = string.Format(TB("Cannot package the chat template attachments. The issue was: {0}"), e.Message);
            return false;
        }

        return this.TryExportAsConfigurationSection(relativeAttachmentPaths, exportId, exampleConversationLua, out luaCode, out issue);
    }

    private bool TryBuildExampleConversationLua(out string luaTable, out string issue)
    {
        luaTable = "{}";
        issue = string.Empty;
        if (this.ExampleConversation.Count == 0)
            return true;

        var builder = new StringBuilder();
        builder.AppendLineLF("{");
        for (var i = 0; i < this.ExampleConversation.Count; i++)
        {
            var block = this.ExampleConversation[i];
            if (block.Role is not ChatRole.USER and not ChatRole.AI)
            {
                issue = string.Format(TB("Cannot export this chat template because example message {0} uses a role that is not supported by configuration plugins."), i + 1);
                return false;
            }

            if (block.Content is not ContentText textContent)
            {
                issue = string.Format(TB("Cannot export this chat template because example message {0} is not a text message."), i + 1);
                return false;
            }

            if (string.IsNullOrWhiteSpace(textContent.Text))
            {
                issue = string.Format(TB("Cannot export this chat template because example message {0} is empty."), i + 1);
                return false;
            }

            builder.AppendLineLF("        {");
            builder.AppendLineLF($"            [\"Role\"] = \"{block.Role}\",");
            builder.AppendLineLF($"            [\"Content\"] = {LuaTools.ToLuaStringLiteral(textContent.Text)},");
            builder.AppendLineLF("        },");
        }

        builder.Append("    }");
        luaTable = builder.ToString();
        return true;
    }

    private static string BuildOptionalStringLua(string fieldName, string? value) => value is null
        ? string.Empty
        : $"\n    [\"{fieldName}\"] = {LuaTools.ToLuaStringLiteral(value)},";

    /// <remarks>
    /// An empty set is written out as an empty table rather than being left out: the two say
    /// different things, and dropping the line would turn "no tools at all" into "whatever the
    /// chat default is" on the machine which reads this back.
    /// </remarks>
    private string BuildToolIdsLua()
    {
        if (this.ToolIds is null)
            return string.Empty;

        var builder = new StringBuilder();
        builder.AppendLineLF();
        if (this.ToolIds.Count == 0)
        {
            builder.Append("""    ["ToolIds"] = {},""");
            return builder.ToString();
        }

        builder.AppendLineLF("""    ["ToolIds"] = {""");

        //
        // A set has no order of its own, so exporting the same template twice would otherwise
        // produce two different files. Sorting keeps the plugin diffs readable:
        //
        foreach (var toolId in this.ToolIds.Order(StringComparer.Ordinal))
            builder.AppendLineLF($"        {LuaTools.ToLuaStringLiteral(toolId)},");

        builder.Append("    },");
        return builder.ToString();
    }

    private string BuildDataSourceOptionsLua()
    {
        if (this.DataSourceOptions is not { } options)
            return string.Empty;

        var builder = new StringBuilder();
        builder.AppendLineLF();
        builder.AppendLineLF("""    ["DataSourceOptions"] = {""");
        builder.AppendLineLF($"""        ["DisableDataSources"] = {options.DisableDataSources.ToString().ToLowerInvariant()},""");
        builder.AppendLineLF($"""        ["AutomaticDataSourceSelection"] = {options.AutomaticDataSourceSelection.ToString().ToLowerInvariant()},""");
        builder.AppendLineLF($"""        ["AutomaticValidation"] = {options.AutomaticValidation.ToString().ToLowerInvariant()},""");
        builder.AppendLineLF($"""        ["RetrievalMode"] = "{options.RetrievalMode}",""");

        if (options.PreselectedDataSourceIds.Count == 0)
            builder.AppendLineLF("""        ["PreselectedDataSourceIds"] = {},""");
        else
        {
            builder.AppendLineLF("""        ["PreselectedDataSourceIds"] = {""");
            foreach (var dataSourceId in options.PreselectedDataSourceIds)
                builder.AppendLineLF($"            {LuaTools.ToLuaStringLiteral(dataSourceId)},");

            builder.AppendLineLF("        },");
        }

        builder.Append("    },");
        return builder.ToString();
    }

    /// <remarks>
    /// The template itself gets a fresh ID on export, but the data source IDs must not: they point
    /// at the sources of the organization and only work when both sides agree on them. Nobody can
    /// see that from the exported code alone, hence this note.
    /// </remarks>
    private string BuildDataSourceIdNote()
    {
        if (this.DataSourceOptions is not { PreselectedDataSourceIds.Count: > 0 })
            return string.Empty;

        // The empty line before the closing delimiter is what ends the last comment line. Without
        // it, the assignment would continue that comment and the whole export would be one comment:
        return """
               -- The data source IDs below are the ones of the machine this was exported from.
               -- Please check them against your CONFIG["DATA_SOURCES"]: an ID which resolves to
               -- nothing is ignored, and a chat with this template then starts without that source.

               """;
    }

    /// <remarks>
    /// The same holds for the provider and the profile: a configuration plugin reaches only those
    /// which it or another plugin defines, and the ones of this machine are mostly the user's own.
    /// Starting without a profile names nothing, so it needs no note.
    /// </remarks>
    private string BuildProviderAndProfileIdNote()
    {
        var namesProfile = this.ProfileId is not null && !this.StartsWithoutProfile();
        if (this.ProviderId is null && !namesProfile)
            return string.Empty;

        return """
               -- The provider and profile IDs below are the ones of the machine this was exported from.
               -- Please check them against your CONFIG["LLM_PROVIDERS"] and CONFIG["PROFILES"]: an ID
               -- which resolves to nothing is ignored, and a chat with this template then starts with
               -- the provider or profile it would start with anyway.

               """;
    }

    private string BuildFileAttachmentsLua(IReadOnlyList<string>? fileAttachmentPaths)
    {
        var paths = fileAttachmentPaths ?? this.FileAttachments.Select(attachment => attachment.FilePath).ToList();
        if (paths.Count == 0)
            return "{}";

        var builder = new StringBuilder();
        builder.AppendLineLF("{");
        foreach (var path in paths)
            builder.AppendLineLF($"        \"{LuaTools.EscapeLuaString(path)}\",");

        builder.Append("    }");
        return builder.ToString();
    }

    private static string CreateUniqueAttachmentFileName(string sourcePath, HashSet<string> usedFileNames)
    {
        var fileName = SanitizeFileName(Path.GetFileName(sourcePath));
        if (string.IsNullOrWhiteSpace(fileName))
            fileName = "attachment";

        var extension = Path.GetExtension(fileName);
        var nameWithoutExtension = Path.GetFileNameWithoutExtension(fileName);
        var candidate = fileName;
        var counter = 2;
        while (!usedFileNames.Add(candidate))
            candidate = $"{nameWithoutExtension}-{counter++}{extension}";

        return candidate;
    }

    private static string SanitizeFileName(string fileName)
    {
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
            fileName = fileName.Replace(invalidChar, '_');

        return fileName;
    }
}