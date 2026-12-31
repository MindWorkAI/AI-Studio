using AIStudio.Components;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.Validation;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Dialogs.Settings;

/// <summary>
/// Shows and saves the settings of one entry of the tool catalog.
/// </summary>
/// <remarks>
/// An entry is a tool collection, see ToolCollectionDefinition. Its tools keep their settings with
/// their settings owner, see ToolSettingsService.GetSettingsOwnerId, so the dialog shows one section
/// per owner, and an organization still addresses each field as "ownerId.fieldName". A tool without
/// an owner of its own keeps its settings under its own ID, so its section is the one it always had.
/// A tool which belongs to no declared collection forms an entry of its own, and the dialog looks as
/// it always did for it: one section without a heading.
/// </remarks>
public partial class ToolSettingsDialog : SettingsDialogBase
{
    /// <summary>
    /// The ID of the collection whose settings to show. The ID of one of its tools stands for the whole collection.
    /// </summary>
    [Parameter]
    public string CollectionId { get; set; } = string.Empty;

    [Inject]
    private ToolRegistry ToolRegistry { get; init; } = null!;

    [Inject]
    private ToolSettingsService ToolSettingsService { get; init; } = null!;

    /// <summary>
    /// The exclusion editors rendered right now, by their field, to tell whether one holds a draft it cannot pass on.
    /// </summary>
    private readonly Dictionary<SectionField, FileExclusionEditor> exclusionEditors = [];

    /// <summary>
    /// What the tests since the dialog opened showed, by the field which holds the switch of the service. Only saving keeps them.
    /// </summary>
    private readonly Dictionary<SectionField, DataToolBackendTest> unsavedTests = [];

    private ToolCatalogItem? item;
    private IReadOnlyList<OwnerSection> sections = [];
    private string validationMessage = string.Empty;
    private ToolApprovalNeed approvalNeed;

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();
        this.item = await this.ToolRegistry.GetCatalogItemAsync(this.CollectionId);
        if (this.item is null)
            return;

        this.approvalNeed = this.item.ApprovalNeed.Need;

        var loadedSections = new List<OwnerSection>(this.item.Tools.Count);
        foreach (var toolsOfOwner in this.item.Tools.GroupBy(tool => ToolSettingsService.GetSettingsOwnerId(tool.Definition), StringComparer.Ordinal))
        {
            var tools = toolsOfOwner.Select(tool => new SectionTool(tool.Definition, tool.Implementation)).ToList();

            // Once for all tools of the owner, so a password manager asks once for a secret they share:
            var values = await this.ToolSettingsService.GetSettingsAsync(tools.Select(tool => tool.Definition).ToList());
            ToolSettingsService.AddDefaultLists(toolsOfOwner, values);
            loadedSections.Add(new(tools, values, new Dictionary<string, string>(values, StringComparer.Ordinal), BuildFieldGroups(tools)));
        }

        this.sections = loadedSections;
    }

    /// <summary>
    /// Whether the user switched this tool off, and nothing but the user.
    /// </summary>
    /// <remarks>
    /// When the organization switched it off as well, that is what the dialog says: switching it on
    /// again would not help the user.
    /// </remarks>
    private bool IsSwitchedOffByUser => this.item?.SwitchOffReason is ToolOfferBlockReason.TOOL_SWITCHED_OFF_BY_USER;

    /// <summary>
    /// Whether the organization switched this tool off, whatever the user chose.
    /// </summary>
    private bool IsSwitchedOffByOrganization => this.item is not null && !this.IsSwitchedOffByUser && !this.ToolRegistry.IsToolActive(this.item.Id);

    /// <summary>
    /// Whether each section is headed by the names of its tools.
    /// </summary>
    /// <remarks>
    /// Only when the entry holds more than one section. Otherwise the title of the dialog names the
    /// tool already.
    /// </remarks>
    private bool ShowsSectionHeaders => this.sections.Count > 1;

    /// <summary>
    /// Whether the switch shows that the calls of this tool require confirmation, as edited so far.
    /// </summary>
    /// <remarks>
    /// A tool which asks whatever the settings say shows the switch on, since that is what the user gets.
    /// </remarks>
    private bool RequiresApproval => this.item?.AsksInEveryMode is true || this.approvalNeed is ToolApprovalNeed.REQUIRED;

    /// <summary>
    /// Whether the user cannot change whether this tool requires confirmation: because the organization decided it,
    /// or because the tool asks whatever the settings say.
    /// </summary>
    private bool IsApprovalNeedLocked => this.item is null || this.item.ApprovalNeed.IsLocked || this.item.AsksInEveryMode;

    /// <summary>
    /// Whether the organization decided whether this tool requires confirmation. The dialog then marks the switch with
    /// a lock, like every other setting the organization manages; a tool which asks in any case gets none.
    /// </summary>
    private bool IsApprovalNeedLockedByOrganization => this.item?.ApprovalNeed.IsLocked is true;

    private void ChangeApprovalNeed(bool requiresApproval) => this.approvalNeed = requiresApproval ? ToolApprovalNeed.REQUIRED : ToolApprovalNeed.NOT_REQUIRED;

    /// <summary>
    /// What applies to this tool when nobody decides, and why.
    /// </summary>
    private string GetDefaultApprovalNeedText() => this.item is not null && this.ToolRegistry.GetDefaultApprovalNeed(this.item.Id) is ToolApprovalNeed.REQUIRED
        ? T("By default, this tool requires confirmation, since it sends what the AI wrote to third parties, such as a search engine.")
        : T("By default, this tool requires no confirmation, since it sends nothing beyond AI Studio and the services set up in it.");

    /// <summary>
    /// What limits the choice right now, or empty when nothing does.
    /// </summary>
    /// <remarks>
    /// Only the most important limit is shown: a tool which always asks makes every other one meaningless, and a
    /// choice which the organization fixed cannot be changed whatever the mode says. That one needs no notice, since
    /// the lock at the switch tells it, as at every other setting the organization manages.
    /// </remarks>
    private string GetApprovalNeedNotice()
    {
        if (this.item is null)
            return string.Empty;

        if (this.item.AsksInEveryMode)
            return TA("This tool asks for your confirmation in any case, since it acts in a way which no setting should allow on its own.");

        if (this.item.ApprovalNeed.IsLocked)
            return string.Empty;

        var mode = this.SettingsManager.ConfigurationData.Tools.ToolApprovalMode;
        if (mode is not ToolApprovalMode.ASK_FOR_TOOLS_REQUIRING_APPROVAL)
        {
            var modeName = ConfigurationSelectDataFactory.GetToolApprovalModeData().FirstOrDefault(data => data.Value == mode).Name;
            return string.Format(TA("This choice counts only while the setting \"Confirm tool calls\" asks only for tools which require confirmation. Right now, it says \"{0}\"."), modeName);
        }

        return this.item.ApprovalNeed.Source is ToolApprovalNeedSource.ORGANIZATION_DEFAULT
            ? TA("Your organization suggests this choice. You can change it.")
            : string.Empty;
    }

    /// <summary>
    /// The heading of a section: the name of its tool, or the names of all tools which share the owner.
    /// </summary>
    private static string GetSectionName(OwnerSection section) => string.Join(", ", section.Tools.Select(tool => tool.Implementation.GetDisplayName()));

    private static string GetValue(OwnerSection section, string fieldName) => section.Values.GetValueOrDefault(fieldName, string.Empty);

    /// <summary>
    /// Splits the settings fields of the tools of one owner into the groups the tools declared for them.
    /// </summary>
    /// <remarks>
    /// Groups appear in the order in which their first field appears in the schemas, and the
    /// fields keep the order the tools wrote them in. That is the order the fields have always
    /// been rendered in, so a tool without groups looks exactly as it did before: one group
    /// with an empty name, holding everything.<br/><br/>
    /// A field which two tools of the owner declare is one setting, so it appears once, as the
    /// first of these tools presents it.<br/><br/>
    /// A schema does not change while the dialog is open, so this runs once rather than on
    /// every render.
    /// </remarks>
    private static IReadOnlyList<FieldGroup> BuildFieldGroups(IReadOnlyList<SectionTool> tools)
    {
        var groups = new List<FieldGroup>();
        var groupIndexByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        var fieldNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tool in tools)
        {
            foreach (var (fieldName, fieldDefinition) in tool.Definition.SettingsSchema.Properties)
            {
                if (!fieldNames.Add(fieldName))
                    continue;

                if (!groupIndexByKey.TryGetValue(fieldDefinition.Group, out var groupIndex))
                {
                    groupIndex = groups.Count;
                    groupIndexByKey[fieldDefinition.Group] = groupIndex;
                    groups.Add(new FieldGroup(fieldDefinition.Group, []));
                }

                groups[groupIndex].Fields.Add(new(fieldName, fieldDefinition, tool));
            }
        }

        return groups;
    }

    /// <summary>
    /// The groups of one section as they are rendered right now, without the fields the tools are hiding.
    /// </summary>
    /// <remarks>
    /// Which fields make sense can depend on what is filled in, so this is built on every
    /// render rather than once: a field the tool starts to offer has to appear as soon as the
    /// value it depends on changes. A group whose every field is hidden is left out entirely,
    /// so no empty box is rendered.<br/><br/>
    /// Cheap enough to be called more than once per render: a tool has a handful of settings,
    /// and asking the tool about one of them costs a dictionary lookup or two.
    /// </remarks>
    private static IReadOnlyList<FieldGroup> BuildVisibleFieldGroups(OwnerSection section)
    {
        var visibleGroups = new List<FieldGroup>();
        foreach (var group in section.FieldGroups)
        {
            var visibleFields = group.Fields.Where(field => field.Tool.Implementation.IsSettingsFieldVisible(field.Name, section.Values)).ToList();
            if (visibleFields.Count > 0)
                visibleGroups.Add(new FieldGroup(group.Key, visibleFields));
        }

        return visibleGroups;
    }

    /// <summary>
    /// Whether one group shows a heading above its fields.
    /// </summary>
    /// <remarks>
    /// A tool that declares no groups has a single nameless group holding everything, and a
    /// heading above the only box would say nothing the dialog's title does not say already.
    /// As soon as there is a second box, each of them has to state which one it is — the box
    /// holding the fields that belong to no group in particular included.<br/><br/>
    /// It counts the boxes of the section that are actually rendered, so a group the tool hides
    /// entirely does not leave the remaining box with a heading it does not need.
    /// </remarks>
    private static bool ShowsGroupHeader(OwnerSection section, FieldGroup group) => BuildVisibleFieldGroups(section).Count > 1 || !string.IsNullOrEmpty(group.Key);

    /// <remarks>
    /// The ungrouped fields have no name of their own, so the label hook hands back their
    /// empty group name. A tool may still name them through that same hook; when it does not,
    /// they are simply what is left over next to the named groups.<br/><br/>
    /// The tool which declared the first field of the group names it.
    /// </remarks>
    private string GetGroupLabel(FieldGroup group)
    {
        var label = group.Fields[0].Tool.Implementation.GetSettingsGroupLabel(group.Key);
        return string.IsNullOrEmpty(label) ? T("General") : label;
    }

    private static IReadOnlyList<ToolSettingsGroupLink> GetGroupLinks(FieldGroup group) => group.Fields[0].Tool.Implementation.GetSettingsGroupLinks(group.Key);

    /// <summary>
    /// Finds the switch of the service whose settings a group holds, which its header shows, see IToolBackendHost.
    /// </summary>
    /// <returns>The switch, or null when the group belongs to no service, and its fields all look alike.</returns>
    private static BackendSwitch? FindBackendSwitch(FieldGroup group)
    {
        if (group.Fields[0].Tool.Implementation is not IToolBackendHost host || host.FindBackend(group.Key) is not { } backend)
            return null;

        var field = group.Fields.FirstOrDefault(field => field.Name == backend.SwitchField);
        return field is null ? null : new(backend, field);
    }

    private string? FindOrganizationDefault(SectionField field) => this.ToolSettingsService.FindOrganizationDefault(field.Tool.Definition, field.Name);

    /// <summary>
    /// The value which applies to a switch while the user chose none: what the organization suggests, or the default of the tool.
    /// </summary>
    private string GetSwitchDefault(BackendSwitch backendSwitch) => this.FindOrganizationDefault(backendSwitch.Field) ?? GetFieldDefaultValue(backendSwitch.Field);

    /// <summary>
    /// What the last test of a service showed: the one of this dialog, or else the one which the user kept.
    /// </summary>
    private DataToolBackendTest? FindLastTest(BackendSwitch backendSwitch) =>
        this.unsavedTests.GetValueOrDefault(backendSwitch.Field) ?? this.ToolSettingsService.FindLastTest(backendSwitch.Field.Tool.Definition, backendSwitch.Field.Definition.Group);

    /// <summary>
    /// What the tools want to say about their settings as they stand right now.
    /// </summary>
    /// <remarks>
    /// Asked on every render, so a warning follows the value it is about instead of waiting for
    /// the next save. These are not errors: they describe settings that are allowed and do
    /// something other than what they look like, and the dialog saves them either way. Tools which
    /// share an owner see the same values, so a warning two of them give appears once.
    /// </remarks>
    private IEnumerable<string> GetSettingsWarnings() => this.sections
        .SelectMany(section => section.Tools.SelectMany(tool => tool.Implementation.GetSettingsWarnings(section.Values)))
        .Distinct(StringComparer.Ordinal);

    private static string GetFieldLabel(SectionField field) => field.Tool.Implementation.GetSettingsFieldLabel(field.Name, field.Definition);

    private static string GetFieldDefaultValue(SectionField field) => field.Tool.Implementation.GetSettingsFieldDefaultValue(field.Name, field.Definition) ?? string.Empty;

    private string GetFieldDescription(SectionField field)
    {
        var description = field.Tool.Implementation.GetSettingsFieldDescription(field.Name, field.Definition);
        var defaultValue = GetFieldDefaultValue(field);
        if (string.IsNullOrWhiteSpace(defaultValue))
            return description;

        return string.Format(T("{0} Default: {1}"), description, defaultValue);
    }

    /// <summary>
    /// The description of a field whose editor shows its default itself, without the default.
    /// </summary>
    /// <remarks>
    /// The default of a list may span many entries, and the editor restores it with a button of its own. A choice
    /// names its default in its empty entry, by the label of the option rather than by the stored value, see
    /// GetEmptyChoiceLabel.
    /// </remarks>
    private static string GetFieldDescriptionWithoutDefault(SectionField field) => field.Tool.Implementation.GetSettingsFieldDescription(field.Name, field.Definition);

    /// <summary>
    /// The text of the empty entry of a choice: the option which applies then, or that nothing is set.
    /// </summary>
    /// <remarks>
    /// Whoever leaves a choice empty follows its default, so a stricter default of a later version reaches them as
    /// well. The entry says which option that is, since "Not set" reads as if nothing applied at all. A choice whose
    /// empty value means something of its own names no default; its description explains it.
    /// </remarks>
    private string GetEmptyChoiceLabel(SectionField field, IReadOnlyList<ToolSettingsOption> options) =>
        FindDefaultOption(field, options) is { } defaultOption ? string.Format(T("Default ({0})"), defaultOption.Label) : T("Not set");

    /// <summary>
    /// The placeholder of a choice: the text of its empty entry while nothing is chosen and a default applies.
    /// </summary>
    private string GetChoicePlaceholder(OwnerSection section, SectionField field, IReadOnlyList<ToolSettingsOption> options) =>
        string.IsNullOrWhiteSpace(GetValue(section, field.Name)) && FindDefaultOption(field, options) is not null ? this.GetEmptyChoiceLabel(field, options) : string.Empty;

    private static ToolSettingsOption? FindDefaultOption(SectionField field, IReadOnlyList<ToolSettingsOption> options) =>
        GetFieldDefaultValue(field) is { Length: > 0 } defaultValue ? options.FirstOrDefault(option => string.Equals(option.Value, defaultValue, StringComparison.Ordinal)) : null;

    private bool IsFieldDisabled(SectionField field) => this.ToolSettingsService.IsFieldLocked(field.Tool.Definition, field.Name);

    /// <summary>
    /// Whether an exclusion editor which the user sees holds a draft it cannot pass on.
    /// </summary>
    /// <remarks>
    /// The editor keeps an invalid draft to itself, so the values still hold the last valid list.
    /// Saving them would drop what the user typed without a word. A field which the tool hides or
    /// the organization locked holds no draft of the user.
    /// </remarks>
    private bool HasInvalidExclusionDraft() => this.sections
        .SelectMany(section => BuildVisibleFieldGroups(section).SelectMany(group => group.Fields))
        .Any(field => !this.IsFieldDisabled(field) && this.exclusionEditors.TryGetValue(field, out var editor) && !editor.IsValid);

    /// <summary>
    /// Whether a field must be filled in: when any tool of the section requires it.
    /// </summary>
    private static bool IsFieldRequired(OwnerSection section, SectionField field) => section.Tools.Any(tool => tool.Definition.SettingsSchema.Required.Contains(field.Name));

    /// <summary>
    /// Checks an API key while the user types it, and leaves every other field alone.
    /// </summary>
    private static Func<string, string?>? GetFieldValidation(ToolSettingsFieldDefinition fieldDefinition) => fieldDefinition.IsAPIKey ? APIKeyValidation.Validate : null;

    /// <summary>
    /// Lets an API key field pass its text on while the user types, so that its check follows the typing.
    /// </summary>
    /// <remarks>
    /// Every other field keeps passing its text on only when the user leaves it, as it always did.
    /// </remarks>
    private static double GetFieldDebounceInterval(ToolSettingsFieldDefinition fieldDefinition) => fieldDefinition.IsAPIKey ? TextFieldDefaults.VALIDATION_DEBOUNCE_MILLISECONDS : 0;

    /// <summary>
    /// Finds the first API key the user entered which cannot be sent.
    /// </summary>
    /// <remarks>
    /// Only a key the user can change stops the save. A key the organization locked is not theirs
    /// to fix, and refusing to save would block every other setting of the collection as well.
    /// </remarks>
    /// <param name="message">The field and what is wrong with its key, or empty when every key can be sent.</param>
    /// <returns>True when a key cannot be sent.</returns>
    private bool TryFindAPIKeyIssue(out string message)
    {
        foreach (var section in this.sections)
        {
            foreach (var field in section.FieldGroups.SelectMany(group => group.Fields))
            {
                if (!field.Definition.IsAPIKey || this.IsFieldDisabled(field))
                    continue;

                var issue = APIKeyValidation.Validate(GetValue(section, field.Name));
                if (issue is null)
                    continue;

                message = $"{GetFieldLabel(field)}: {issue}";
                return true;
            }
        }

        message = string.Empty;
        return false;
    }

    private static string GetFieldPlaceholder(OwnerSection section, SectionField field) =>
        string.IsNullOrWhiteSpace(GetValue(section, field.Name)) ? GetFieldDefaultValue(field) : string.Empty;

    private void UpdateValue(OwnerSection section, string fieldName, string? value)
    {
        section.Values[fieldName] = value ?? string.Empty;
        this.validationMessage = string.Empty;
    }

    /// <summary>
    /// Checks the settings of every tool, and saves those of each owner which has any, once per owner.
    /// </summary>
    /// <remarks>
    /// Nothing is saved while one tool is not satisfied, so a collection never ends up with some
    /// of its tools configured and the others not, which would leave it unusable all the same.<br/><br/>
    /// A secret the keyring refuses keeps the dialog open and says why, while everything else is
    /// saved: the user may fix the keyring, e.g., unlock it, and save again, or cancel.<br/><br/>
    /// Only the secrets the user changed are saved, see ToolSettingsService.LeaveOutUnchangedSecrets:
    /// a secret the keyring could not read when the dialog opened looks empty, and saving it empty
    /// would remove it.<br/><br/>
    /// A switch in the position of its default is not stored, see ToolBackend.FindValueToStore, also when the user did not
    /// touch it. Otherwise, saving the dialog would turn the default into a choice of the user.
    /// </remarks>
    private async Task Save()
    {
        if (this.item is null)
            return;

        if (this.TryFindAPIKeyIssue(out var apiKeyIssue))
        {
            this.validationMessage = apiKeyIssue;
            return;
        }

        if (this.HasInvalidExclusionDraft())
        {
            this.validationMessage = TA("Please correct the excluded files and folders before saving.");
            return;
        }

        foreach (var section in this.sections)
        {
            foreach (var tool in section.Tools)
            {
                var validationState = await this.ToolSettingsService.ValidateSettingsAsync(tool.Definition, section.Values, tool.Implementation);
                if (validationState.IsConfigured || validationState.MayBeSaved)
                    continue;

                this.validationMessage = !string.IsNullOrWhiteSpace(validationState.Message)
                    ? validationState.Message
                    : string.Format(TA("Please configure the required settings: {0}"), string.Join(", ", validationState.MissingRequiredFields));
                return;
            }
        }

        //
        // Changed first, as are the results of the tests, so that saving the settings of the tools stores them as
        // well. A collection without settings, such as the mailboxes, has no tests and stores the choice on its own:
        //
        var approvalNeedChanged = !this.IsApprovalNeedLocked && this.approvalNeed != this.item.ApprovalNeed.Need;
        if (approvalNeedChanged)
            this.ToolRegistry.SetApprovalNeed(this.item.Id, this.approvalNeed);

        foreach (var (field, test) in this.unsavedTests)
            this.ToolSettingsService.SetLastTest(field.Tool.Definition, field.Definition.Group, test);

        this.unsavedTests.Clear();

        var keyringIssue = string.Empty;
        var sectionsWithSettings = this.sections.Where(section => section.FieldGroups.Count > 0).ToList();
        foreach (var section in sectionsWithSettings)
        {
            var definitions = section.Tools.Select(tool => tool.Definition).ToList();
            var changedValues = ToolSettingsService.LeaveOutUnchangedSecrets(definitions, section.Values, section.LoadedValues);
            var fieldsFollowingDefault = new HashSet<string>(StringComparer.Ordinal);
            foreach (var backendSwitch in section.FieldGroups.Select(FindBackendSwitch).OfType<BackendSwitch>())
            {
                if (backendSwitch.Backend.FindValueToStore(section.Values, this.GetSwitchDefault(backendSwitch)) is { } switchValue)
                    changedValues[backendSwitch.Field.Name] = switchValue;
                else
                    fieldsFollowingDefault.Add(backendSwitch.Field.Name);
            }

            var result = await this.ToolSettingsService.SaveSettingsAsync(definitions, changedValues, fieldsFollowingDefault);
            if (!result.IsSaved && string.IsNullOrEmpty(keyringIssue))
                keyringIssue = this.DescribeKeyringIssue(section, result);
        }

        if (!string.IsNullOrEmpty(keyringIssue))
        {
            this.validationMessage = keyringIssue;
            return;
        }

        if (approvalNeedChanged && sectionsWithSettings.Count is 0)
        {
            await this.SettingsManager.StoreSettings();
            await this.MessageBus.SendMessage<bool>(this, Event.CONFIGURATION_CHANGED);
        }

        this.MudDialog.Close();
    }

    /// <summary>
    /// Tells the user which secret the keyring refused, and why.
    /// </summary>
    private string DescribeKeyringIssue(OwnerSection section, ToolSettingsSaveResult result)
    {
        var field = section.FieldGroups.SelectMany(group => group.Fields).FirstOrDefault(candidate => candidate.Name == result.FieldName);
        var fieldLabel = field is null ? result.FieldName : GetFieldLabel(field);
        var message = string.Format(TA("AI Studio could not save the field '{0}' in the secure storage of your operating system. Your other settings were saved."), fieldLabel);
        return string.IsNullOrWhiteSpace(result.Issue) ? message : $"{message} {result.Issue}";
    }

    /// <summary>
    /// The settings of the tools which share one settings owner, shown and saved together.
    /// </summary>
    /// <param name="Tools">The tools, in the order of the collection.</param>
    /// <param name="Values">The values as they are being edited, shared by all of these tools.</param>
    /// <param name="LoadedValues">The values as they were loaded when the dialog opened, to tell which secrets the user changed.</param>
    /// <param name="FieldGroups">The groups of their fields, in the order the tools declared them.</param>
    private sealed record OwnerSection(IReadOnlyList<SectionTool> Tools, Dictionary<string, string> Values, IReadOnlyDictionary<string, string> LoadedValues, IReadOnlyList<FieldGroup> FieldGroups);

    /// <param name="Definition">The tool.</param>
    /// <param name="Implementation">The implementation of the tool, which labels and checks its fields.</param>
    private sealed record SectionTool(ToolDefinition Definition, IToolImplementation Implementation);

    /// <param name="Name">The name of the field, as the schema names it.</param>
    /// <param name="Definition">The field, as the tool which presents it declared it.</param>
    /// <param name="Tool">The first tool of the section which declares the field, which labels and checks it.</param>
    private sealed record SectionField(string Name, ToolSettingsFieldDefinition Definition, SectionTool Tool);

    /// <param name="Key">The group's name from the schema, or empty for the ungrouped fields.</param>
    /// <param name="Fields">The fields of this group, in the order the tools declared them.</param>
    private sealed record FieldGroup(string Key, List<SectionField> Fields);

    /// <param name="Backend">The service whose settings the group holds.</param>
    /// <param name="Field">The field which holds the position of its switch.</param>
    private sealed record BackendSwitch(ToolBackend Backend, SectionField Field);
}