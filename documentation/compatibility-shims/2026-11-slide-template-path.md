# Former Template Path of the Slide Assistant

- Status: Active
- Introduced: 2026-11-29
- Remove after: 2027-05-31
- Code references:
  - `app/MindWork AI Studio/Tools/PluginSystem/FormerSlideTemplatePath.cs`
  - `app/MindWork AI Studio/Tools/PluginSystem/PluginConfiguration.cs` (`TryProcessConfiguration`, the call of `FormerSlideTemplatePath.Resolve`)
  - `app/MindWork AI Studio/Settings/DocumentTemplateIds.cs` (`OfFormerSlideTemplateOfPlugin`)
  - `app/MindWork AI Studio/Plugins/configuration/plugin.lua` (the paragraph about `DataSlideBuilder.TemplatePath`)
  - `app/Tests/Tools/PluginSystem/FormerSlideTemplatePathTests.cs`

## User Impact

AI Studio v26.10.1 and v26.11.1 read the PowerPoint template of the Slide Assistant from a path: a configuration plugin gave it in `DataSlideBuilder.TemplatePath`, relative to the plugin or absolute. From v26.12.1 on, the Slide Assistant chooses among the document templates, and a configuration plugin gives the ID of a document template in `DataSlideBuilder.PreselectedDocumentTemplate` instead, see `CONFIG["DOCUMENT_TEMPLATES"]`.

Configuration plugins ignore a setting they do not know without a word. Without this shim, an organization which updates to v26.12.1 would silently lose the template it locked or preset. Since v26.12.1, a plugin only presets the template: users may always choose another one, so the new setting is a default which users can change, whatever the plugin states. An organization also rolls out a new version over weeks, and devices with v26.11.1 read only the path, so its configuration plugin has to serve both versions meanwhile.

## Compatibility Behavior

Right after `FormerSettingNames.Resolve`, `PluginConfiguration.TryProcessConfiguration` hands the tables `CONFIG` and `SETTINGS` of the plugin to `FormerSlideTemplatePath.Resolve`. Everything after that, including the document templates of the plugin and the count of declared settings for the import preview, reads the tables which `Resolve` returns:

- A plugin which sets the path only gets `DataSlideBuilder.PreselectedDocumentTemplate` instead, with the ID of a document template. The `.AllowUserOverride` companion of the path is left out, since the new setting is always a default which users can change.
- The document template is the one of the plugin in `CONFIG["DOCUMENT_TEMPLATES"]` which names the same file. Without one, the shim adds a document template to those of the plugin, named after the file. Its ID is derived from the ID of the plugin and the path as the plugin states it (`DocumentTemplateIds.OfFormerSlideTemplateOfPlugin`), so it stays the same each time the plugin starts. Since the added template goes through the same parser as the others, it is stored, shown as a template of the organization, and removed with the path, like every document template the plugin no longer has.
- An empty path gives an empty ID, which presets no template, as an empty path did before.
- A path which cannot be used, e.g., a missing file, a path out of the plugin directory, or a file which is no PowerPoint presentation or template, stays in the former setting, which AI Studio ignores. AI Studio logs a warning, as it did for such a path before.
- A plugin which sets both settings keeps the ID; the path and its companion are left out. This lets an organization set both while its devices run both versions.
- When the plugin sets the path only, AI Studio logs a warning which names the plugin and the new setting. A dry run, such as the preview of an import, logs no such hint.
- The tables are replaced by copies rather than changed, because the dry run and the actual run of a plugin read the same Lua state.

The settings file needs nothing of this: the settings migration to version V7 in `SettingsMigrations.MigrateV6ToV7` turns the template a user chose into a document template of their own, drops a lock, and moves an organization default to the new setting.

## Removal Checklist

- Remove `FormerSlideTemplatePath.cs`, its call in `PluginConfiguration.TryProcessConfiguration`, and the comment there.
- Remove `DocumentTemplateIds.OfFormerSlideTemplateOfPlugin`.
- Remove the paragraph about `DataSlideBuilder.TemplatePath` from the example `plugin.lua`.
- Remove `FormerSlideTemplatePathTests.cs`.
- Update this document's status to `Removed`.
- Add a changelog entry: configuration plugins which still give the path of the template of the Slide Assistant lose this setting.