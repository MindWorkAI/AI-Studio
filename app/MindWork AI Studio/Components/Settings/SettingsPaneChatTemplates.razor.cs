using AIStudio.Dialogs;
using AIStudio.Settings;
using AIStudio.Tools.PluginSystem;

using DialogOptions = AIStudio.Dialogs.DialogOptions;

namespace AIStudio.Components.Settings;

/// <summary>
/// The pane of the settings window with the chat templates, see <see cref="SettingsPath.CHAT_TEMPLATES"/>:
/// the list of the templates, and adding, importing, editing, exporting, and deleting them.
/// </summary>
/// <remarks>
/// A template is shown, added, and changed in <see cref="ChatTemplateDialog"/>, which opens over the window
/// and stores what the user saves, the same way for the shelf of templates in the pane of the chat and for
/// a template created from a chat.
/// </remarks>
public partial class SettingsPaneChatTemplates : SettingsPanelBase
{
    private bool isPluginDirectoryDialogOpen;

    private async Task AddChatTemplate()
    {
        var dialogParameters = new DialogParameters<ChatTemplateDialog>
        {
            { x => x.IsEditing, false },
        };

        await ChatTemplateDialog.AddAsync(this.DialogService, this.SettingsManager, dialogParameters, isImport: false);
    }

    private async Task ImportChatTemplate()
    {
        var import = await ConfigurationSnippetImportDialog.ShowAsync(this.DialogService, PluginConfigurationObjectType.CHAT_TEMPLATE, T("Import Chat Template"));
        if (import?.ConfigurationObject is not ChatTemplate chatTemplate)
            return;

        var dialogParameters = ChatTemplateDialog.CreateParameters(chatTemplate, isEditing: false);
        dialogParameters.Add(x => x.AttachmentsToRelink, import.AttachmentsToRelink);
        await ChatTemplateDialog.AddAsync(this.DialogService, this.SettingsManager, dialogParameters, isImport: true);
    }

    private Task EditChatTemplate(ChatTemplate chatTemplate) => ChatTemplateDialog.EditAsync(this.DialogService, this.SettingsManager, chatTemplate);

    private Task ViewChatTemplate(ChatTemplate chatTemplate) => ChatTemplateDialog.ViewAsync(this.DialogService, chatTemplate);

    private async Task DeleteChatTemplate(ChatTemplate chatTemplate)
    {
        var dialogParameters = new DialogParameters<ConfirmDialog>
        {
            { x => x.Message, string.Format(TA("Are you sure you want to delete the chat template '{0}'?"), chatTemplate.Name) },
        };

        var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(T("Delete Chat Template"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return;

        this.SettingsManager.ConfigurationData.ChatTemplates.Remove(chatTemplate);
        await this.SettingsManager.StoreSettings();

        await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);
    }

    private async Task ExportChatTemplateWithSharedAttachmentPaths(ChatTemplate chatTemplate)
    {
        if (!this.SettingsManager.ConfigurationData.App.ShowAdminSettings)
            return;

        if (chatTemplate == ChatTemplate.NO_CHAT_TEMPLATE || chatTemplate.IsEnterpriseConfiguration)
            return;

        if (!await this.ConfirmExportOfLocalDataSources(chatTemplate))
            return;

        await this.CopyChatTemplateLuaToClipboard(chatTemplate);
    }

    private async Task ExportChatTemplateWithPackagedAttachments(ChatTemplate chatTemplate)
    {
        if (!this.SettingsManager.ConfigurationData.App.ShowAdminSettings || this.isPluginDirectoryDialogOpen)
            return;

        if (chatTemplate == ChatTemplate.NO_CHAT_TEMPLATE || chatTemplate.IsEnterpriseConfiguration)
            return;

        if (chatTemplate.FileAttachments.Count == 0)
        {
            // That way asks about the local data sources itself, so we must not ask twice:
            await this.ExportChatTemplateWithSharedAttachmentPaths(chatTemplate);
            return;
        }

        if (!await this.ConfirmExportOfLocalDataSources(chatTemplate))
            return;

        this.isPluginDirectoryDialogOpen = true;
        try
        {
            var pluginDirectoryResponse = await this.RustService.SelectDirectory(T("Select configuration plugin folder"));
            if (pluginDirectoryResponse.UserCancelled)
                return;

            await this.CopyPackagedChatTemplateLuaToClipboard(chatTemplate, pluginDirectoryResponse.SelectedDirectory);
        }
        finally
        {
            this.isPluginDirectoryDialogOpen = false;
        }
    }

    /// <summary>
    /// Asks whether to export a template although it preselects data sources of this machine.
    /// </summary>
    /// <remarks>
    /// The export writes the preselected data source IDs unchanged, which is what makes a template
    /// usable across an organization — but a local file or folder exists here and nowhere else, so
    /// its ID points at nothing on the machine reading the plugin. Nothing breaks, the chat simply
    /// starts without that source, and that is precisely why it has to be said beforehand: nobody
    /// would notice it afterwards. Exporting anyway is a fair choice, because the rest of the
    /// template is worth rolling out.
    /// </remarks>
    /// <param name="chatTemplate">The chat template about to be exported.</param>
    /// <returns>True when the export may go ahead.</returns>
    private async Task<bool> ConfirmExportOfLocalDataSources(ChatTemplate chatTemplate)
    {
        var localDataSourceNames = ChatTemplate.GetPreselectedLocalDataSourceNames(chatTemplate, this.SettingsManager.ConfigurationData.DataSources);
        if (localDataSourceNames.Count == 0)
            return true;

        var dialogParameters = new DialogParameters<ConfirmDialog>
        {
            { x => x.Message, string.Format(TA("This chat template preselects data sources which exist on this machine only: {0}. They cannot be rolled out, so a chat started with this template elsewhere begins without them. Do you want to export the template anyway?"), string.Join(", ", localDataSourceNames)) },
            { x => x.IsDestructive, false },
        };

        var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(T("Export Chat Template"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        return dialogResult is { Canceled: false };
    }

    private async Task CopyChatTemplateLuaToClipboard(ChatTemplate chatTemplate)
    {
        if (!chatTemplate.TryExportAsConfigurationSection(out var luaCode, out var issue))
        {
            await this.DialogService.ShowMessageBoxAsync(
                T("Export Chat Template"),
                issue,
                T("Close"));
            return;
        }

        if (!string.IsNullOrWhiteSpace(luaCode))
            await this.RustService.CopyText2Clipboard(luaCode);
    }

    private async Task CopyPackagedChatTemplateLuaToClipboard(ChatTemplate chatTemplate, string pluginDirectory)
    {
        if (!chatTemplate.TryExportAsConfigurationSectionWithPackagedAttachments(pluginDirectory, out var luaCode, out var issue))
        {
            await this.DialogService.ShowMessageBoxAsync(
                T("Export Chat Template"),
                issue,
                T("Close"));
            return;
        }

        if (!string.IsNullOrWhiteSpace(luaCode))
            await this.RustService.CopyText2Clipboard(luaCode);
    }
}