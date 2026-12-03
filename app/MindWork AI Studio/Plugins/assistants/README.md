# Assistant Plugin Reference

This folder keeps the Lua manifest (`plugin.lua`) that defines a custom assistant. Treat it as the single source of truth for how AI Studio renders your assistant UI and builds the submitted prompt.

## Table of Contents
- [Assistant Plugin Reference](#assistant-plugin-reference)
  - [How to Use This Documentation](#how-to-use-this-documentation)
  - [Directory Structure](#directory-structure)
  - [Structure](#structure)
    - [Minimal Requirements Assistant Table](#example-minimal-requirements-assistant-table)
  - [Categories](#categories)
    - [Custom categories](#custom-categories)
    - [Categories your organization disabled](#categories-your-organization-disabled)
  - [Continuing in a Chat](#continuing-in-a-chat)
  - [Data Sources in Form Assistants](#data-sources-in-form-assistants)
    - [Supported types (matching the Blazor UI components):](#supported-types-matching-the-blazor-ui-components)
  - [Component References](#component-references)
    - [Icons](#icons)
    - [`TEXT_AREA` reference](#text_area-reference)
    - [`DROPDOWN` reference](#dropdown-reference)
    - [`BUTTON` reference](#button-reference)
      - [`Action(input)` interface](#actioninput-interface)
    - [`BUTTON_GROUP` reference](#button_group-reference)
    - [`SWITCH` reference](#switch-reference)
    - [`COLOR_PICKER` reference](#color_picker-reference)
    - [`DATE_PICKER` reference](#date_picker-reference)
    - [`DATE_RANGE_PICKER` reference](#date_range_picker-reference)
    - [`TIME_PICKER` reference](#time_picker-reference)
  - [Prompt Assembly - UserPrompt Property](#prompt-assembly---userprompt-property)
  - [Advanced Prompt Assembly - BuildPrompt()](#advanced-prompt-assembly---buildprompt)
    - [Interface](#interface)
    - [`input` table shape](#input-table-shape)
    - [Using component metadata inside BuildPrompt](#using-component-metadata-inside-buildprompt)
      - [Example: build a prompt from two fields](#example-build-a-prompt-from-two-fields)
      - [Example: reuse a label from `Props`](#example-reuse-a-label-from-props)
    - [Using `profile` inside BuildPrompt](#using-profile-inside-buildprompt)
      - [Example: Add user profile context to the prompt](#example-add-user-profile-context-to-the-prompt)
  - [Advanced Layout Options](#advanced-layout-options)
    - [`LAYOUT_GRID` reference](#layout_grid-reference)
    - [`LAYOUT_ITEM` reference](#layout_item-reference)
    - [`LAYOUT_PAPER` reference](#layout_paper-reference)
    - [`LAYOUT_STACK` reference](#layout_stack-reference)
    - [`LAYOUT_ACCORDION` reference](#layout_accordion-reference)
    - [`LAYOUT_ACCORDION_SECTION` reference](#layout_accordion_section-reference)
  - [Useful Lua Functions](#useful-lua-functions)
    - [Included lua libraries](#included-lua-libraries)
    - [Logging helpers](#logging-helpers)
      - [Example: Use Logging in lua functions](#example-use-logging-in-lua-functions)
    - [Date/time helpers (assistant plugins only)](#datetime-helpers-assistant-plugins-only)
      - [Example: Use Logging in lua functions](#example-use-logging-in-lua-functions)
  - [General Tips](#general-tips)
  - [Useful Resources](#useful-resources)

## How to Use This Documentation
Use this README in layers. The early sections are a quick reference for the overall assistant manifest shape and the available component types, while the later `... reference` sections are the full detail for each component and advanced behavior.

When you build a plugin, start with the directory layout and the `Structure` section, then jump to the component references you actually use. The resource links at the end are the primary sources for Lua and MudBlazor behavior, and the `General Tips` section collects the practical rules and gotchas that matter most while authoring `plugin.lua`.

## Minimal Example
If you want to see a complete assistant plugin, start with `examples/translation/plugin.lua` in this folder. It mirrors the built-in translation assistant in a reduced form.

This example shows:
- `WEB_CONTENT_READER`
- `FILE_CONTENT_READER`
- a plain `TEXT_AREA`
- a `DROPDOWN` for the target language
- `PROVIDER_SELECTION`
- `ASSISTANT.BuildPrompt(input)` for prompt assembly

Treat the example as the recommended minimum viable pattern for assistant plugins, not as a feature-by-feature clone of `AssistantTranslation.razor`.

## Directory Structure
Each assistant plugin lives in its own directory under the assistants plugin root, `plugins/assistants/` in the data directory of AI Studio. The panel **Your Data Folders** on the Information page shows where the data directory lies on your computer. In practice, you usually keep the manifest in `plugin.lua`, optional icon rendering in `icon.lua`, and any bundled media in `assets/`.

```
.
└── <data directory>/
    └── plugins/
        └── assistants/
            └── your-assistant-directory/
                ├── assets/
                │   └── your-media-files.jpg
                ├── icon.lua
                └── plugin.lua
```

A plugin may split its Lua code into several files and load them with `require`. Name the file relative to the plugin directory and without `.lua`, and separate subdirectories with a slash: `require("icon")` loads `icon.lua`, and `require("lib/helpers")` loads `lib/helpers.lua`. A plugin can only load files from its own directory, and `dofile` and `loadfile` are not available.

## Structure
- `ASSISTANT` is the root table. Every assistant requires `Title` and `Description`.
- Form assistants additionally require `SystemPrompt`, `SubmitText`, `AllowProfiles`, and a nested `UI` definition.
- Direct chat launchers instead require a `LaunchBehavior`: either `"OPEN_WORKSPACE_CHAT_BY_NAME"` together with a `WorkspaceName`, or `"OPEN_TEMPORARY_CHAT"` for a chat that belongs to no workspace. AI Studio stops reading the form-only fields as soon as a launch behavior is active, so older launchers that still carry them keep working.
- `ToolIds` is optional for both kinds and names the tools the assistant runs with, such as `{"web_search"}`. When present, it must list at least one unique, non-empty tool ID; omit the field instead of writing an empty list. For a form assistant, naming tools takes the choice away from users: the tool selection disappears, and the assistant always runs with exactly these tools. For a launcher, the tools are merely preselected and users may change them once the chat is open. Naming a tool is a wish, not a permission: a tool switched off in the settings stays off, one whose settings are incomplete cannot run, and every tool still has to meet the confidence requirements of the provider in use. A tool ID unknown to the installation is skipped. Tools which only make sense together form a tool collection, such as `mailboxes` for searching, reading, and counting mails; name such tools by the ID of their collection. The ID of one of its tools selects the whole collection as well.
- `ChatSystemPrompt` is optional for form assistants and decides which system prompt a chat gets that continues the result of your assistant: `"AI_STUDIO_DEFAULT"`, `"ASSISTANT"`, or `"CUSTOM"` together with `CustomChatSystemPrompt`. See [Continuing in a Chat](#continuing-in-a-chat).
- `DEPLOYED_USING_CONFIG_SERVER` identifies who manages the assistant plugin. Set it to `false` for locally managed plugins. A missing field is also treated as local for compatibility with existing plugins. Enterprise-distributed plugins must set it to `true` and cannot be revised with AI in AI Studio.
- `AI_STUDIO_ASSISTANT_BUILDER = {Generated = true, SchemaVersion = 1}` is reserved for plugins generated by the AI Studio Assistant Builder. It enables Builder-specific actions such as safe deletion and must not be added to manually authored or enterprise-distributed assistants. Newly generated Builder assistants always set `DEPLOYED_USING_CONFIG_SERVER = false` explicitly.
- `UI.Type` is always `"FORM"` and `UI.Children` is a list of component tables.
- Each component table declares `Type`, an optional `Children` array, and a `Props` table that feeds the component’s parameters.

### Example: Minimal Requirements Assistant Table
```lua
DEPLOYED_USING_CONFIG_SERVER = false

ASSISTANT = {
    ["Title"] = "",
    ["Description"] = "",
    ["SystemPrompt"] = "",
    ["SubmitText"] = "",
    ["AllowProfiles"] = true,
    ["UI"] = {
        ["Type"] = "FORM",
        ["Children"] = {
          -- Components
        }
    },
}
```

## Categories
`CATEGORIES` decides where the assistants page shows your assistant: under the heading of each category it names, next to the built-in assistants of the same category. An assistant with `CATEGORIES = { "BUSINESS", "SCIENCE" }` appears under "Business" and under "Science", but only once under each heading. Name at least one category, and name only categories which fit your assistant: users and organizations decide by the categories what they see.

| Key | Heading on the assistants page |
|---|---|
| `COMMON` | General |
| `BUSINESS` | Business |
| `EDUCATION` | Learning & Reflecting |
| `SOFTWARE_DEVELOPMENT` | Software Development |
| `ART` | Art |
| `CONTENT_CREATION` | Content Creation |
| `ENTERTAINMENT` | Entertainment |
| `FICTION` | Fiction |
| `FITNESS` | Fitness |
| `FOOD` | Food |
| `GAMING` | Gaming |
| `HEALTH` | Health |
| `INDUSTRY` | Industry |
| `MUSIC` | Music |
| `NEWS` | News |
| `PARTY` | Party |
| `POLITICAL` | Political |
| `SCIENCE` | Science |
| `SHOPPING` | Shopping |
| `SOCIAL` | Social |
| `SPORTS` | Sports |
| `TECHNOLOGY` | Technology |
| `TRAVEL` | Travel |
| `UTILITY` | Utility |
| `WEATHER` | Weather |
| `WRITING` | Writing |
| `AI_STUDIO_DEVELOPMENT` | AI Studio Development |
| `CUSTOM` | Your own categories, see below |

- AI Studio shows the headings in the language of the user. The page starts with "General", "Business", "Learning & Reflecting", and "Software Development", continues with the other categories in alphabetical order, then with custom categories, and ends with "AI Studio Development".
- `CORE` belongs to configuration and language plugins. An assistant which names it appears under "General", just like one with `COMMON`.
- Write the keys exactly as listed. AI Studio skips an unknown key, and a plugin without any known key does not load.
- Users can collapse a category or hide it on the assistants page. They also decide whether the "Send to ..." menu keeps offering the assistants of such a category.
- Requires AI Studio v26.11.2 or newer. Older versions do not know `COMMON`, `AI_STUDIO_DEVELOPMENT`, and `CUSTOM`, skip them, and refuse a plugin which names no other key. To reach older versions as well, add a key they know, e.g., `CATEGORIES = { "COMMON", "CORE" }`: both stand for "General", so the assistant appears there once.

### Custom categories
When no category fits, name your own: add `CUSTOM` to `CATEGORIES` and the names to `CUSTOM_CATEGORIES`.

```lua
CATEGORIES = { "SCIENCE", "CUSTOM" }
CUSTOM_CATEGORIES = { "Space Travel" }
```

- AI Studio shows the names as you write them, in every language, so write them in the language of your users.
- Names which differ only in case share one heading, also when they come from different plugins.
- `CUSTOM` needs `CUSTOM_CATEGORIES` with at least one name, and `CUSTOM_CATEGORIES` needs `CUSTOM`. A name must not be empty. Otherwise, AI Studio does not load the plugin.

### Categories your organization disabled
Organizations can disable categories on their devices, e.g., `ENTERTAINMENT`, through the settings `DataApp.DisabledAssistantCategories` and `DataApp.DisabledCustomAssistantCategories` of a configuration plugin. An assistant of a disabled category disappears: from the assistants page, from links, and from the Assistant Builder. Users cannot switch it on.

- An assistant with several categories stays available while one of them is not disabled.
- Assistant plugins the organization deployed itself are never disabled by their categories: a plugin stored below the directory of a configuration plugin, or one which declares `DEPLOYED_USING_CONFIG_SERVER = true` and whose code the organization approved.

## Continuing in a Chat
Users can continue the result of a form assistant in a chat: "Send to ..." → "New Chat" opens a chat with the conversation of the assistant. Which system prompt that chat gets is your decision, made in the optional field `ChatSystemPrompt`:

| Value | The chat gets |
|---|---|
| `"AI_STUDIO_DEFAULT"` | The default prompt of AI Studio. A chat gets this one as well when the field is missing. |
| `"ASSISTANT"` | Your `SystemPrompt`, so the chat keeps the role and the rules of your assistant. |
| `"CUSTOM"` | The prompt in `CustomChatSystemPrompt`, which you write for the chat. |

Choose `"ASSISTANT"` when your system prompt suits follow-up questions as well. When it demands a fixed format or JSON, or forbids questions, write a prompt for the chat instead: keep the role and the context of your assistant, and tell the model to answer the follow-up questions of the user about the result.

```lua
ASSISTANT = {
    -- ...
    ["SystemPrompt"] = "You translate the text into plain language. Answer with the translation only.",
    ["ChatSystemPrompt"] = "CUSTOM",
    ["CustomChatSystemPrompt"] = "You are an expert in plain language. The user had a text translated into plain language and asks follow-up questions about the translation. Explain your choices and revise the translation when asked.",
    -- ...
}
```

- `CustomChatSystemPrompt` belongs to `"CUSTOM"` only, and `"CUSTOM"` needs it. Otherwise, as with an unknown value, AI Studio does not load the plugin.
- AI Studio wraps the prompt for the chat with the same security preamble and postamble as your `SystemPrompt`, and the security audit checks it as well.
- In the chat, the view of the complete system prompt names your assistant as the source of the prompt.
- Direct chat launchers do not read these fields: their chat gets the prompt of its chat template, or the default prompt of AI Studio.
- Requires AI Studio v26.11.1 or newer. Older versions ignore both fields, and their chats get the default prompt of AI Studio.

## Data Sources in Form Assistants
Every form assistant offers the data source selection of AI Studio next to the profile and tool selection, as long as the preview of the data sources is switched on. You do not add anything to `plugin.lua` for it.

- All assistant plugins start with the same data sources: those preselected for new chats, switched on. An organization presets or locks them through the keys `DataAssistantPlugins.*` of a configuration plugin, and may hide the selection. Users have no settings of their own for them; they change the data sources in the selection of the assistant, for its next runs.
- Do not add a data source component of your own. A form assistant cannot name data sources or ERI servers in `plugin.lua`; `DataSourceIds` belongs to direct chat launchers only.
- Do not connect to an ERI server, open network connections, or search data in Lua. AI Studio signs in, checks which provider may see which data source, searches, cites the sources, warns, and falls back as in the chat.
- Your `SystemPrompt` may tell the model how to use passages from the data sources, but it must not promise that there are any: users may switch the data sources off, and a search may find nothing. The assistant has to work without them.
- The optional field "Expected data from data sources" of the Assistant Builder describes what the data sources of the new assistant provide. The Builder turns it into guidance in the `SystemPrompt`; it selects no data source.
- Requires AI Studio v26.11.2 or newer. Older versions offer no data sources in form assistants.

## Direct Launch into a Chat
Assistant plugins can optionally skip the normal assistant page and open a chat directly from the tile. The chat either lives in a workspace or in none at all; everything else about the two behaviors is the same.

```lua
ASSISTANT = {
    ["Title"] = "Open Chat",
    ["Description"] = "Open a new chat in the XXX workspace.",
    ["LaunchBehavior"] = "OPEN_WORKSPACE_CHAT_BY_NAME",
    ["WorkspaceName"] = "XXX",
    ["ProviderId"] = "11111111-1111-1111-1111-111111111111", -- optional
    ["ProfileId"] = "22222222-2222-2222-2222-222222222222", -- optional
    ["ChatTemplateId"] = "33333333-3333-3333-3333-333333333333", -- optional
    ["DataSourceIds"] = { -- optional; when present, at least one unique data source is required
        "44444444-4444-4444-4444-444444444444",
        "55555555-5555-5555-5555-555555555555",
    },
    ["ToolIds"] = { -- optional; preselects these tools in the opened chat
        "web_search",
    },
}
```

A launcher without a workspace uses the other behavior and omits `WorkspaceName`. Every optional chat selection shown above works here as well:

```lua
ASSISTANT = {
    ["Title"] = "Quick Question",
    ["Description"] = "Open a disappearing chat with your research profile.",
    ["LaunchBehavior"] = "OPEN_TEMPORARY_CHAT",
    ["ProfileId"] = "22222222-2222-2222-2222-222222222222", -- optional
}
```

- `WorkspaceName` is resolved case-insensitively after trimming.
- If the workspace does not exist yet, AI Studio creates it automatically.
- Use `OPEN_TEMPORARY_CHAT` when the chat needs no home of its own, for instance, a quick start that only preselects a profile and a few data sources. AI Studio then opens the same disappearing chat the chat page offers: it is kept apart from the workspaces and cleaned up according to the workspace maintenance settings of the installation.
- `OPEN_TEMPORARY_CHAT` must not carry a `WorkspaceName`. A name next to it stops the plugin from loading rather than being ignored, so a leftover or mistyped name cannot silently turn a workspace launcher into a disappearing one.
- Omitted optional IDs use the chat defaults active when the tile is opened. An explicit empty GUID selects no profile or no chat template; an empty provider or data-source GUID is invalid.
- `ProviderId` overrides both the chat-specific and app-wide default provider. It must name a provider that is permitted for chats at the required confidence level.
- Explicit data sources are enabled and manually preselected, automatic source selection is disabled, and the normal automatic-validation setting is retained. Every referenced source must currently be available and permitted for the effective provider. This describes a launcher whose chat template brings no data source options of its own; see the rule below for the case where it does.
- Invalid or unavailable references stop the launch with an error before a workspace or chat is created.
- A selected chat template supplies the chat system prompt, profile allowance, predefined user prompt, attachments, and cloned example conversation. A launcher `SystemPrompt`, if retained in an older plugin, is ignored, so there is never a second competing system prompt.
- When the selected chat template does not allow profiles, the template wins: the launcher `ProfileId` is dropped and the chat starts without a profile. This matches the disabled profile selection such a template produces in the chat.
- A chat template may preselect tools and data sources as well. When it does, it decides them alone: the launcher `ToolIds` and `DataSourceIds` are dropped, and AI Studio writes a warning into the log naming both sides. The rule is the same for tools and for data sources, so there is only one to remember.
- A chat template may also preselect a provider and a profile, and the same rule applies: they win over the launcher `ProviderId` and `ProfileId`, with a warning in the log. A provider of the template which is gone or does not meet the confidence level required for chats, and a profile of the template which is gone, are left out instead of stopping the launch; the launcher then decides as if the template named none.
- A chat template may name a workspace for its chats as well. Here the launcher wins when it names a workspace of its own, because that choice was made on purpose. A launcher that opens a disappearing chat opens it in the workspace of its template instead, which is created when it does not exist yet; if that fails, the chat stays a disappearing chat.
- The reason the template wins as a whole rather than field by field is a difference in what the two can express. A launcher can only ever say "these sources, picked by hand", while a chat template carries the whole data source options and can also say "let an AI task pick the sources for each message". A mix of both would be something neither of them asked for.
- The data sources of a chat template are checked exactly like the ones of a launcher: a source which no longer exists, or which is not permitted for the effective provider, stops the launch before a workspace or chat is created. The message then names the chat template as the cause, not the launcher. A template which leaves the choice to an AI task names no source and is therefore not checked here; that decision is made per message in the chat.
- The predefined user prompt and the attachments of the selected chat template are placed into the chat input, unless the user already has an unsent draft there.

### Editing a launcher in AI Studio
Users can change a launcher without touching Lua and without asking a model: the tile on the assistants page and the plugins page both offer a settings dialog for the name, the title, the description, and every chat selection above. Changing a launcher is picking from drop-downs, so there is nothing to prompt about, and locally managed launchers therefore get this dialog instead of the AI revision.

Saving rewrites the whole `plugin.lua` in a canonical shape. Comments, formatting, and anything beyond the metadata and the `ASSISTANT` table would be lost that way, so AI Studio offers the dialog only for launchers that are:

- locally managed, meaning not internal and not deployed by a configuration server,
- made of a single `plugin.lua` without companion Lua files, and
- free of `ICON_SVG` and any `require(...)`.

Launchers with an own icon or extra Lua code keep the plugin code editor and the AI revision, so nothing an author wrote gets dropped. `AI_STUDIO_ASSISTANT_BUILDER` is carried over unchanged: the dialog never adds it to a manually authored plugin.


#### Supported types (matching the Blazor UI components):

- `TEXT_AREA`: user input field based on `MudTextField`; requires `Name`, `Label`, and may include `HelperText`, `HelperTextOnFocus`, `Adornment`, `AdornmentIcon`, `AdornmentText`, `AdornmentColor`, `Counter`, `MaxLength`, `IsImmediate`, `UserPrompt`, `PrefillText`, `IsSingleLine`, `ReadOnly`, `Class`, `Style`.
- `DROPDOWN`: selects between variants; `Props` must include `Name`, `Label`, `Default`, `Items`, and optionally `UserPrompt`.
- `BUTTON`: invokes a Lua callback; `Props` must include `Name`, `Text`, `Action`, and may include `IsIconButton`, `Variant`, `Color`, `IsFullWidth`, `Size`, `StartIcon`, `EndIcon`, `IconColor`, `IconSize`, `Class`, `Style`. Use this for stateless actions, including icon-only action buttons.
- `BUTTON_GROUP`: groups multiple `BUTTON` children in a `MudButtonGroup`;`Props` must include `Name`, `Children` must contain only `BUTTON` components and `Props` may include `Variant`, `Color`, `Size`, `OverrideStyles`, `Vertical`, `DropShadow`, `Class`, `Style`.
- `LAYOUT_GRID`: renders a `MudGrid`; `Children` must contain only `LAYOUT_ITEM` components and `Props` may include `Justify`, `Spacing`, `Class`, `Style`.
- `LAYOUT_ITEM`: renders a `MudItem`; use it inside `LAYOUT_GRID` and configure breakpoints with `Xs`, `Sm`, `Md`, `Lg`, `Xl`, `Xxl`, plus optional `Class`, `Style`.
- `LAYOUT_PAPER`: renders a `MudPaper`; may include `Elevation`, `Height`, `MaxHeight`, `MinHeight`, `Width`, `MaxWidth`, `MinWidth`, `IsOutlined`, `IsSquare`, `Class`, `Style`.
- `LAYOUT_STACK`: renders a `MudStack`; may include `IsRow`, `IsReverse`, `Breakpoint`, `Align`, `Justify`, `Stretch`, `Wrap`, `Spacing`, `Class`, `Style`.
- `LAYOUT_ACCORDION`: renders a `MudExpansionPanels`; may include `AllowMultiSelection`, `IsDense`, `HasOutline`, `IsSquare`, `Elevation`, `HasSectionPaddings`, `Class`, `Style`.
- `LAYOUT_ACCORDION_SECTION`: renders a `MudExpansionPanel`; requires `Name`, `HeaderText`, and may include `IsDisabled`, `IsExpanded`, `IsDense`, `HasInnerPadding`, `HideIcon`, `HeaderIcon`, `HeaderColor`, `HeaderTypo`, `HeaderAlign`, `MaxHeight`, `ExpandIcon`, `Class`, `Style`.
- `SWITCH`: boolean option; requires `Name`, `Label`, `Value`, and may include `OnChanged`, `Disabled`, `UserPrompt`, `LabelOn`, `LabelOff`, `LabelPlacement`, `Icon`, `IconColor`, `CheckedColor`, `UncheckedColor`, `Class`, `Style`.
- `COLOR_PICKER`: color input based on `MudColorPicker`; requires `Name`, `Label`, and may include `Placeholder`, `ShowAlpha`, `ShowToolbar`, `ShowModeSwitch`, `PickerVariant`, `UserPrompt`, `Class`, `Style`.
- `DATE_PICKER`: date input based on `MudDatePicker`; requires `Name`, `Label`, and may include `Value`, `Color`, `Placeholder`, `HelperText`, `DateFormat`, `PickerVariant`, `UserPrompt`, `Class`, `Style`.
- `DATE_RANGE_PICKER`: date range input based on `MudDateRangePicker`; requires `Name`, `Label`, and may include `Value`, `Color`, `PlaceholderStart`, `PlaceholderEnd`, `HelperText`, `DateFormat`, `PickerVariant`, `UserPrompt`, `Class`, `Style`.
- `TIME_PICKER`: time input based on `MudTimePicker`; requires `Name`, `Label`, and may include `Value`, `Color`, `Placeholder`, `HelperText`, `TimeFormat`, `AmPm`, `PickerVariant`, `UserPrompt`, `Class`, `Style`.
- `PROVIDER_SELECTION` / `PROFILE_SELECTION`: hooks into the shared provider/profile selectors.
- `WEB_CONTENT_READER`: renders `ReadWebContent`; include `Name`, `UserPrompt`, `Preselect`, `PreselectContentCleaner`. Before AI Studio v26.11.2, `PreselectContentCleaner` was called `PreselectContentCleanerAgent`. AI Studio still reads the former name, also in the props a callback returns, so existing plugins need no change; callbacks see the prop under its current name only.
- `FILE_CONTENT_READER`: renders `ReadFileContent`; use it when exactly one expected file should be read and inserted into the prompt; include `Name`, and optionally `UserPrompt`, `ShowAttachedDocumentState`, `Class`, `Style`. `ShowAttachedDocumentState` defaults to `true`; set it to `false` only when the loaded-document indicator should be hidden.
- `FILE_ATTACHMENTS`: renders `AttachDocuments`; use it when the assistant should accept multiple documents/images or an unpredictable number of files as context; include `Name`, and may include `Heading`, `UserPrompt`, `CatchAllDocuments`, `UseSmallForm`, `Class`, `Style`. Keep `UseSmallForm = false` by default unless compact layout is explicitly required.
- **Drop zones and `CatchAllDocuments`**: `FILE_CONTENT_READER` and `FILE_ATTACHMENTS` both accept dropped files. `CatchAllDocuments` makes one of them the default target of the whole assistant, so that a file dropped anywhere in it still arrives there. That only makes sense while the assistant has exactly **one** drop zone. With several, set `CatchAllDocuments = false`: it defaults to `true` when the prop is absent, and users then have to aim at the zone they mean instead of watching their file land in a neighbouring one. AI Studio enforces the rule at runtime, so a `true` value is ignored anyway as soon as a second drop zone exists.
- `IMAGE`: embeds a static illustration; `Props` must include `Src` plus optionally `Alt` and `Caption`. `Src` can be an HTTP/HTTPS URL, a `data:` URI, or a plugin-relative path (`plugin://assets/your-image.png`). The runtime will convert plugin-relative paths into `data:` URLs (base64).
- `HEADING`, `TEXT`, `LIST`: descriptive helpers.

Images referenced via the `plugin://` scheme must exist in the plugin directory (e.g., `assets/example.png`). Drop the file there and point `Src` at it. The component will read the file at runtime, encode it as Base64, and render it inside the assistant UI.

| Component                  | Required Props                      | Optional Props                                                                                                                                                                                                       | Renders                                                                                                                             |
|----------------------------|-------------------------------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|-------------------------------------------------------------------------------------------------------------------------------------|
| `TEXT_AREA`                | `Name`, `Label`                     | `HelperText`, `HelperTextOnFocus`, `Adornment`, `AdornmentIcon`, `AdornmentText`, `AdornmentColor`, `Counter`, `MaxLength`, `IsImmediate`, `UserPrompt`, `PrefillText`, `IsSingleLine`, `ReadOnly`, `Class`, `Style` | [MudTextField](https://www.mudblazor.com/components/textfield)                                                                      |
| `DROPDOWN`                 | `Name`, `Label`, `Default`, `Items` | `IsMultiselect`, `HasSelectAll`, `SelectAllText`, `HelperText`, `OpenIcon`, `CloseIcon`, `IconColor`, `IconPositon`, `Variant`, `UserPrompt`                                                                         | [MudSelect](https://www.mudblazor.com/components/select)                                                                            |
| `BUTTON`                   | `Name`, `Text`, `Action`            | `IsIconButton`, `Variant`, `Color`, `IsFullWidth`, `Size`, `StartIcon`, `EndIcon`, `IconColor`, `IconSize`, `Class`, `Style`                                                                                         | [MudButton](https://www.mudblazor.com/components/button) / [MudIconButton](https://www.mudblazor.com/components/button#icon-button) |
| `BUTTON_GROUP`             | `Name`, `Children`                  | `Variant`, `Color`, `Size`, `OverrideStyles`, `Vertical`, `DropShadow`, `Class`, `Style`                                                                                                                             | [MudButton](https://www.mudblazor.com/components/button) / [MudIconButton](https://www.mudblazor.com/components/button#icon-button) |
| `SWITCH`                   | `Name`, `Label`, `Value`            | `OnChanged`, `Disabled`, `UserPrompt`, `LabelOn`, `LabelOff`, `LabelPlacement`, `Icon`, `IconColor`, `CheckedColor`, `UncheckedColor`, `Class`, `Style`                                                              | [MudSwitch](https://www.mudblazor.com/components/switch)                                                                            |
| `PROVIDER_SELECTION`       | `None`                              | `None`                                                                                                                                                                                                               | [`internal`](https://github.com/MindWorkAI/AI-Studio/blob/main/app/MindWork%20AI%20Studio/Components/ProviderSelection.razor)       |
| `PROFILE_SELECTION`        | `None`                              | `None`                                                                                                                                                                                                               | [`internal`](https://github.com/MindWorkAI/AI-Studio/blob/main/app/MindWork%20AI%20Studio/Components/ProfileSelection.razor)        |
| `FILE_CONTENT_READER`      | `Name`                              | `UserPrompt`, `ShowAttachedDocumentState`, `Class`, `Style`                                                                                                                                                           | [`internal`](https://github.com/MindWorkAI/AI-Studio/blob/main/app/MindWork%20AI%20Studio/Components/ReadFileContent.razor)         |
| `FILE_ATTACHMENTS`         | `Name`                              | `Heading`, `UserPrompt`, `CatchAllDocuments`, `UseSmallForm`, `Class`, `Style`                                                                                                                                        | [`internal`](https://github.com/MindWorkAI/AI-Studio/blob/main/app/MindWork%20AI%20Studio/Components/AttachDocuments.razor)         |
| `WEB_CONTENT_READER`       | `Name`                              | `UserPrompt`, `Preselect`, `PreselectContentCleaner`, `Class`, `Style`                                                                                                                                               | [`internal`](https://github.com/MindWorkAI/AI-Studio/blob/main/app/MindWork%20AI%20Studio/Components/ReadWebContent.razor)          |
| `COLOR_PICKER`             | `Name`, `Label`                     | `Placeholder`, `Color`, `ShowAlpha`, `ShowToolbar`, `ShowModeSwitch`, `PickerVariant`, `UserPrompt`, `Class`, `Style`                                                                                                | [MudColorPicker](https://www.mudblazor.com/components/colorpicker)                                                                  |
| `DATE_PICKER`              | `Name`, `Label`                     | `Value`, `Color`, `Placeholder`, `HelperText`, `DateFormat`, `PickerVariant`, `UserPrompt`, `Class`, `Style`                                                                                                         | [MudDatePicker](https://www.mudblazor.com/components/datepicker)                                                                    |
| `DATE_RANGE_PICKER`        | `Name`, `Label`                     | `Value`, `Color`, `PlaceholderStart`, `PlaceholderEnd`, `HelperText`, `DateFormat`, `PickerVariant`, `UserPrompt`, `Class`, `Style`                                                                                  | [MudDateRangePicker](https://www.mudblazor.com/components/daterangepicker)                                                          |
| `TIME_PICKER`              | `Name`, `Label`                     | `Value`, `Placeholder`, `HelperText`, `TimeFormat`, `AmPm`, `PickerVariant`, `UserPrompt`, `Class`, `Style`                                                                                                          | [MudTimePicker](https://www.mudblazor.com/components/timepicker)                                                                    |
| `HEADING`                  | `Text`                              | `Level`                                                                                                                                                                                                              | [MudText Typo="Typo.<h2\|h3\|h4\|h5\|h6>"](https://www.mudblazor.com/components/typography)                                         |
| `TEXT`                     | `Content`                           | `None`                                                                                                                                                                                                               | [MudText Typo="Typo.body1"](https://www.mudblazor.com/components/typography)                                                        |
| `LIST`                     | `None`                              | `Items (LIST_ITEM)`, `Class`, `Style`                                                                                                                                                                                | [MudList](https://www.mudblazor.com/componentss/list)                                                                               |
| `LIST_ITEM`                | `Type`, `Text`                      | `Href`,  `Icon`, `IconColor`                                                                                                                                                                                         | [MudList](https://www.mudblazor.com/componentss/list)                                                                               |
| `IMAGE`                    | `Src`                               | `Alt`, `Caption`,`Src`                                                                                                                                                                                               | [MudImage](https://www.mudblazor.com/components/image)                                                                              |
| `BUTTON_GROUP`             | `None`                              | `Variant`, `Color`, `Size`, `OverrideStyles`, `Vertical`, `DropShadow`, `Class`, `Style`                                                                                                                             | [MudButtonGroup](https://www.mudblazor.com/components/buttongroup)                                                                  |
| `LAYOUT_PAPER`             | `None`                              | `Elevation`, `Height`, `MaxHeight`, `MinHeight`, `Width`, `MaxWidth`, `MinWidth`, `IsOutlined`, `IsSquare`, `Class`, `Style`                                                                                         | [MudPaper](https://www.mudblazor.com/components/paper)                                                                              |
| `LAYOUT_ITEM`              | `None`                              | `Xs`, `Sm`, `Md`, `Lg`, `Xl`, `Xxl`, `Class`, `Style`                                                                                                                                                                | [MudItem](https://www.mudblazor.com/api/MudItem)                                                                                    |
| `LAYOUT_STACK`             | `None`                              | `IsRow`, `IsReverse`, `Breakpoint`, `Align`, `Justify`, `Stretch`, `Wrap`, `Spacing`, `Class`, `Style`                                                                                                               | [MudStack](https://www.mudblazor.com/components/stack)                                                                              |
| `LAYOUT_GRID`              | `None`                              | `Justify`, `Spacing`, `Class`, `Style`                                                                                                                                                                               | [MudGrid](https://www.mudblazor.com/components/grid)                                                                                |
| `LAYOUT_ACCORDION`         | `None`                              | `AllowMultiSelection`, `IsDense`, `HasOutline`, `IsSquare`, `Elevation`, `HasSectionPaddings`, `Class`, `Style`                                                                                                      | [MudExpansionPanels](https://www.mudblazor.com/components/expansionpanels)                                                          |
| `LAYOUT_ACCORDION_SECTION` | `Name`, `HeaderText`                | `IsDisabled`, `IsExpanded`, `IsDense`, `HasInnerPadding`, `HideIcon`, `HeaderIcon`, `HeaderColor`, `HeaderTypo`, `HeaderAlign`, `MaxHeight`, `ExpandIcon`, `Class`, `Style`                                          | [MudExpansionPanel](https://www.mudblazor.com/components/expansionpanels)                                                           |
More information on rendered components can be found [here](https://www.mudblazor.com/docs/overview).

## Component References

### Icons
Every prop which takes an icon, such as `AdornmentIcon`, `StartIcon`, or the `Icon` of a `SWITCH`, accepts two kinds of names:

- A Lucide icon as `"lucide:"` followed by its name on [lucide.dev](https://lucide.dev/icons/), such as `"lucide:house"` or `"lucide:wand-sparkles"`. AI Studio itself uses Lucide icons, so prefer them: they look like the rest of the app. Names are lowercase and exact; older names which Lucide still knows, such as `"lucide:home"`, keep working.
- An icon of MudBlazor by its C# name, such as `"Icons.Material.Filled.Home"`. These names keep working as well; see the [MudBlazor icons](https://www.mudblazor.com/features/icons#icons).

An unknown name shows no icon.

### `TEXT_AREA` reference
- Use `Type = "TEXT_AREA"` to render a MudBlazor text input or textarea.
- Required props:
  - `Name`: unique state key used in prompt assembly and `BuildPrompt(input)`.
  - `Label`: visible field label.
- Optional props:
  - `HelperText`: helper text rendered below the input.
  - `HelperTextOnFocus`: defaults to `false`; show helper text only while the field is focused.
  - `Adornment`: one of `Start`, `End`, `None`; invalid or omitted values fall back to `Start`.
  - `AdornmentIcon`: icon for the adornment, see [Icons](#icons).
  - `AdornmentText`: plain adornment text. Do not set this together with `AdornmentIcon`.
  - `AdornmentColor`: one of the MudBlazor `Color` enum names such as `Primary`, `Secondary`, `Warning`; invalid or omitted values fall back to `Default`.
  - `Counter`: nullable integer. Omit it to hide the counter entirely. Set `0` to show only the current character count. Set `1` or higher to show `current/max`.
  - `MaxLength`: maximum number of characters allowed; defaults to `524288`.
  - `IsImmediate`: defaults to `false`; updates the bound value on each input event instead of on blur/change.
  - `UserPrompt`: prompt context text for this field.
  - `PrefillText`: initial input value.
  - `IsSingleLine`: defaults to `false`; render as a one-line input instead of a textarea.
  - `ReadOnly`: defaults to `false`; disables editing.
  - `Class`, `Style`: forwarded to the rendered component for layout/styling.

#### Example Textarea component
```lua
{
  ["Type"] = "TEXT_AREA",
  ["Props"] = {
    ["Name"] = "Budget",
    ["Label"] = "Budget",
    ["HelperText"] = "Enter the expected amount.",
    ["Adornment"] = "Start",
    ["AdornmentIcon"] = "lucide:circle-dollar-sign",
    ["AdornmentColor"] = "Success",
    ["Counter"] = 0,
    ["MaxLength"] = 100,
    ["IsImmediate"] = true,
    ["UserPrompt"] = "Use this budget information in your answer.",
    ["PrefillText"] = "",
    ["IsSingleLine"] = true
  }
}
```
---

### `DROPDOWN` reference
- Use `Type = "DROPDOWN"` to render a MudBlazor select field.
- Required props:
  - `Name`: unique state key used in prompt assembly, button actions, and `BuildPrompt(input)`.
  - `Label`: visible field label.
  - `Default`: dropdown item table with the shape `{ ["Value"] = "<internal value>", ["Display"] = "<visible label>" }`.
  - `Items`: array of dropdown item tables with the same shape as `Default`.
- Optional props:
  - `UserPrompt`: prompt context text for this field.
  - `ValueType`: has no effect and is accepted only so that older plugins keep loading; leave it out. The selected values always reach prompt building and button actions as text, i.e., as the `Value` of their items.
  - `IsMultiselect`: defaults to `false`; when `true`, the component allows selecting multiple items.
  - `HasSelectAll`: defaults to `false`; enables MudBlazor's select-all behavior for multiselect dropdowns.
  - `SelectAllText`: custom label for the select-all action in multiselect mode.
  - `HelperText`: helper text rendered below the dropdown.
  - `OpenIcon`: icon used while the dropdown is closed, see [Icons](#icons).
  - `CloseIcon`: icon used while the dropdown is open, see [Icons](#icons).
  - `IconColor`: one of the MudBlazor `Color` enum names such as `Primary`, `Secondary`, `Warning`; invalid or omitted values fall back to `Default`.
  - `IconPositon`: one of `Start` or `End`; controls where the icon adornment is rendered.
  - `Variant`: one of the MudBlazor `Variant` enum names such as `Text`, `Filled`, `Outlined`; invalid or omitted values fall back to `Outlined`.
  - `Class`, `Style`: forwarded to the rendered component for layout/styling.
- Dropdown item shape:
  - `Value`: the internal raw value stored in component state and passed to prompt building.
  - `Display`: the visible label shown to the user in the menu and selection text.
- Behavior notes:
  - For single-select dropdowns, `input.<Name>.Value` is a single raw value such as `germany`.
  - For multiselect dropdowns, `input.<Name>.Value` is an array-like Lua table of raw values.
  - `input.<Name>.Display` contains the visible label for single-select dropdowns.
  - For multiselect dropdowns, `input.<Name>.Display` is an array-like Lua table of visible labels in the same order as `Value`.
  - `Default` should usually also exist in `Items`. If it is missing there, the runtime currently still renders it as an available option.

#### Example Dropdown component
```lua
{
  ["Type"] = "DROPDOWN",
  ["Props"] = {
    ["Name"] = "targetCountries",
    ["Label"] = "Target countries",
    ["UserPrompt"] = "Use the selected countries in your answer.",
    ["IsMultiselect"] = true,
    ["HasSelectAll"] = true,
    ["SelectAllText"] = "Select all countries",
    ["HelperText"] = "Pick one or more countries.",
    ["OpenIcon"] = "lucide:chevron-down",
    ["CloseIcon"] = "lucide:chevron-up",
    ["IconColor"] = "Secondary",
    ["IconPositon"] = "End",
    ["Variant"] = "Filled",
    ["Default"] = { ["Value"] = "germany", ["Display"] = "Germany" },
    ["Items"] = {
      { ["Value"] = "germany", ["Display"] = "Germany" },
      { ["Value"] = "austria", ["Display"] = "Austria" },
      { ["Value"] = "france", ["Display"] = "France" }
    },
    ["Class"] = "mb-3",
    ["Style"] = "min-width: 16rem;"
  }
}
```
---

### `BUTTON` reference
- Use `Type = "BUTTON"` to render a clickable action button.
- `BUTTON` is the only action-button component in the assistant plugin API. Keep plugin authoring simple by treating it as one concept with two visual modes:
  - default button mode: text button, optionally with start/end icons
  - icon-button mode: set `IsIconButton = true` to render the action as an icon-only button
- Do not model persistent on/off state with `BUTTON`. For boolean toggles, use `SWITCH`. The plugin API intentionally does not expose a separate `TOGGLE_BUTTON` component.
- Required props:
  - `Name`: unique identifier used to track execution state and logging.
  - `Text`: button label used for standard buttons. Keep providing it for icon buttons too so the manifest stays self-describing.
  - `Action`: Lua function called on button click.
- Optional props:
  - `IsIconButton`: defaults to `false`; when `true`, renders the action as a `MudIconButton` using `StartIcon` as the icon glyph.
  - `Variant`: one of the MudBlazor `Variant` enum names such as `Filled`, `Outlined`, `Text`; omitted values fall back to `Filled`.
  - `Color`: one of the MudBlazor `Color` enum names such as `Default`, `Primary`, `Secondary`, `Info`; omitted values fall back to `Default`.
  - `IsFullWidth`: defaults to `false`; when `true`, the button expands to the available width.
  - `Size`: one of the MudBlazor `Size` enum names such as `Small`, `Medium`, `Large`; omitted values fall back to `Medium`.
  - `StartIcon`: icon rendered before the button text, or used as the icon itself when `IsIconButton = true`, see [Icons](#icons).
  - `EndIcon`: icon rendered after the button text, see [Icons](#icons).
  - `IconColor`: one of the MudBlazor `Color` enum names for text-button icons; omitted values fall back to `Inherit`.
  - `IconSize`: one of the MudBlazor `Size` enum names; omitted values fall back to `Medium`.
  - `Class`, `Style`: forwarded to the rendered component for layout/styling.

#### `Action(input)` interface
- The function receives the same `input` structure as `ASSISTANT.BuildPrompt(input)`.
- Return `nil` for no state update.
- Each named component is available as `input.<Name>` and exposes:
  - `Type`: component type such as `TEXT_AREA` or `SWITCH`
  - `Value`: current component value
  - `Props`: readable component props
- To update component state, return a table with a `state` table.
- `state` keys must reference existing component `Name` values.
- Each component update may include:
  - `Value`: updates the current state value
  - `Props`: partial prop updates for writable props
- Supported `Value` write targets:
  - `TEXT_AREA`, single-select `DROPDOWN`, `WEB_CONTENT_READER`, `FILE_CONTENT_READER`, `COLOR_PICKER`, `DATE_PICKER`, `DATE_RANGE_PICKER`, `TIME_PICKER`: string values
  - multiselect `DROPDOWN`: array-like Lua table of strings
  - `FILE_ATTACHMENTS`: array-like Lua table of file path strings
  - `SWITCH`: boolean values
- Unknown component names, wrong value types, unsupported prop values, and non-writeable props are ignored and logged.

#### Example Button component
```lua
{
  ["Type"] = "BUTTON",
  ["Props"] = {
    ["Name"] = "buildEmailOutput",
    ["Text"] = "Build output",
    ["Variant"] = "Filled",
    ["Color"] = "Primary",
    ["IsFullWidth"] = false,
    ["Size"] = "Medium",
    ["StartIcon"] = "lucide:wand-sparkles",
    ["EndIcon"] = "lucide:arrow-right",
    ["IconColor"] = "Inherit",
    ["IconSize"] = "Medium",
    ["Action"] = function(input)
      local email = input.emailContent and input.emailContent.Value or ""
      local translate = input.translateEmail and input.translateEmail.Value or false
      local output = email

      if translate then
        output = output .. "\n\nTranslate this email:"
      end

      return {
        state = {
          outputTextField = {
            Value = output
          }
        }
      }
    end,
    ["Class"] = "mb-3",
    ["Style"] = "min-width: 12rem;"
  }
}
```

#### Example Icon-Button action
```lua
{
  ["Type"] = "BUTTON",
  ["Props"] = {
    ["Name"] = "refreshPreview",
    ["Text"] = "Refresh preview",
    ["IsIconButton"] = true,
    ["Variant"] = "Outlined",
    ["Color"] = "Primary",
    ["Size"] = "Medium",
    ["StartIcon"] = "lucide:refresh-cw",
    ["Action"] = function(input)
      return {
        state = {
          outputTextField = {
            Value = "Preview refreshed at " .. Timestamp()
          }
        }
      }
    end
  }
}
```
---

### `BUTTON_GROUP` reference
- Use `Type = "BUTTON_GROUP"` to render multiple `BUTTON` children as a single MudBlazor button group.
- Required structure:
  - `Name`: unique state key used in prompt assembly and `BuildPrompt(input)`.
  - `Children`: array of `BUTTON` component tables. Other child component types are ignored.
- Optional props:
  - `Variant`: one of the MudBlazor `Variant` enum names such as `Filled`, `Outlined`, `Text`; omitted values fall back to `Filled`.
  - `Color`: one of the MudBlazor `Color` enum names such as `Default`, `Primary`, `Secondary`, `Info`; omitted values fall back to `Default`.
  - `Size`: one of the MudBlazor `Size` enum names such as `Small`, `Medium`, `Large`; omitted values fall back to `Medium`.
  - `OverrideStyles`: defaults to `false`; enables MudBlazor button-group style overrides.
  - `Vertical`: defaults to `false`; when `true`, buttons are rendered vertically instead of horizontally.
  - `DropShadow`: defaults to `true`; controls the group shadow.
  - `Class`, `Style`: forwarded to the rendered `MudButtonGroup` for layout/styling.
- Child buttons use the existing `BUTTON` props and behavior, including Lua `Action(input)`. That includes `IsIconButton = true` when you want an icon-only action inside the group.

#### Example Button-Group component
```lua
{
  ["Type"] = "BUTTON_GROUP",
  ["Props"] = {
    ["Variant"] = "Filled",
    ["Color"] = "Primary",
    ["Size"] = "Medium",
    ["OverrideStyles"] = false,
    ["Vertical"] = false,
    ["DropShadow"] = true
  },
  ["Children"] = {
    {
      ["Type"] = "BUTTON",
      ["Props"] = {
        ["Name"] = "buildEmailOutput",
        ["Text"] = "Build output",
        ["Action"] = function(input)
          return {
            state = {
              outputBuffer = {
                Value = input.emailContent and input.emailContent.Value or ""
              }
            }
          }
        end,
        ["StartIcon"] = "lucide:wrench"
      }
    },
    {
      ["Type"] = "BUTTON",
      ["Props"] = {
        ["Name"] = "logColor",
        ["Text"] = "Log color",
        ["Action"] = function(input)
          local colorValue = input.colorPicker and input.colorPicker.Value or ""
          LogError("ColorPicker value: " .. colorValue)
          return nil
        end,
        ["EndIcon"] = "lucide:bug"
      }
    }
  }
}
```
---

### `SWITCH` reference
- Use `Type = "SWITCH"` to render a boolean toggle.
- Required props:
  - `Name`: unique state key used in prompt assembly and `BuildPrompt(input)`.
  - `Value`: initial boolean state (`true` or `false`).
- Optional props:
  - `Label`: If set, renders the switch inside an outlines Box, otherwise renders it raw. Visible label for the switch field.
  - `OnChanged`: Lua callback invoked after the switch value changes. It receives the same `input` table as `BUTTON.Action(input)` and may return `{ state = { ... } }` to update component state. The new switch value is already reflected in `input.<Name>.Value`.
  - `Disabled`: defaults to `false`; disables user interaction while still allowing the value to be included in prompt assembly.
  - `UserPrompt`: prompt context text for this field.
  - `LabelOn`: text shown when the switch value is `true`.
  - `LabelOff`: text shown when the switch value is `false`.
  - `LabelPlacement`: one of `Bottom`, `End`, `Left`, `Right`, `Start`, `Top`; omitted values follow the renderer default.
  - `Icon`: icon displayed inside the switch thumb, see [Icons](#icons).
  - `IconColor`: one of the MudBlazor `Color` enum names such as `Primary`, `Secondary`, `Warning`; omitted values default to `Inherit`.
  - `CheckedColor`: color used when the switch state is `true`; omitted values default to `Inherit`.
  - `UncheckedColor`: color used when the switch state is `false`; omitted values default to `Inherit`.
  - `Class`, `Style`: forwarded to the rendered component for layout/styling.

#### Example Switch component
```lua
{
  ["Type"] = "SWITCH",
  ["Props"] = {
    ["Name"] = "IncludeSummary",
    ["Label"] = "Include summary",
    ["Value"] = true,
    ["OnChanged"] = function(input)
      local includeSummary = input.IncludeSummary and input.IncludeSummary.Value or false
      return {
        state = {
          SummaryMode = {
            Value = includeSummary and "short-summary" or "no-summary"
          }
        }
      }
    end,
    ["Disabled"] = false,
    ["UserPrompt"] = "Decide whether the final answer should include a short summary.",
    ["LabelOn"] = "Summary enabled",
    ["LabelOff"] = "Summary disabled",
    ["LabelPlacement"] = "End",
    ["Icon"] = "lucide:file-text",
    ["IconColor"] = "Primary",
    ["CheckedColor"] = "Success",
    ["UncheckedColor"] = "Default",
    ["Class"] = "mb-6",
  }
}
```
---

### `COLOR_PICKER` reference
- Use `Type = "COLOR_PICKER"` to render a MudBlazor color picker.
- Required props:
  - `Name`: unique state key used in prompt assembly and `BuildPrompt(input)`.
  - `Label`: visible field label.
- Optional props:
  - `Placeholder`: default color hex string (e.g. `#FF10FF`) or initial hint text.
  - `ShowAlpha`: defaults to `true`; enables alpha channel editing.
  - `ShowToolbar`: defaults to `true`; shows picker/grid/palette toolbar.
  - `ShowModeSwitch`: defaults to `true`; allows switching between HEX/RGB(A)/HSL modes.
  - `PickerVariant`: one of `DIALOG`, `INLINE`, `STATIC`; invalid or omitted values fall back to `STATIC`.
  - `UserPrompt`: prompt context text for the selected color.
  - `Class`, `Style`: forwarded to the rendered component for layout/styling.

#### Example Colorpicker component
```lua
{
  ["Type"] = "COLOR_PICKER",
  ["Props"] = {
    ["Name"] = "accentColor",
    ["Label"] = "Accent color",
    ["Placeholder"] = "#FFAA00",
    ["ShowAlpha"] = false,
    ["ShowToolbar"] = true,
    ["ShowModeSwitch"] = true,
    ["PickerVariant"] = "STATIC",
    ["UserPrompt"] = "Use this as the accent color for the generated design."
  }
}
```

---

### `DATE_PICKER` reference
- Use `Type = "DATE_PICKER"` to render a MudBlazor date picker.
- Required props:
  - `Name`: unique state key used in prompt assembly and `BuildPrompt(input)`.
  - `Label`: visible field label.
- Optional props:
  - `Value`: initial date string. Use the same format as `DateFormat`; default recommendation is `yyyy-MM-dd`.
  - `Placeholder`: hint text shown before a date is selected.
  - `Color`: one of the MudBlazor `Color` enum names such as `Primary`, `Secondary`, `Warning`; omitted values default to `Primary`.
  - `HelperText`: helper text rendered below the picker.
  - `DateFormat`: output and parsing format; defaults to `yyyy-MM-dd`.
  - `PickerVariant`: one of `Dialog`, `Inline`, `Static`; invalid or omitted values fall back to `Dialog`.
  - `UserPrompt`: prompt context text for the selected date.
  - `Class`, `Style`: forwarded to the rendered component for layout/styling.

#### Example DatePicker component
```lua
{
  ["Type"] = "DATE_PICKER",
  ["Props"] = {
    ["Name"] = "deadline",
    ["Label"] = "Deadline",
    ["Value"] = "2026-03-31",
    ["Placeholder"] = "YYYY-MM-DD",
    ["Color"] = "Warning",
    ["HelperText"] = "Pick the target completion date.",
    ["DateFormat"] = "yyyy-MM-dd",
    ["PickerVariant"] = "Dialog",
    ["UserPrompt"] = "Use this as the relevant deadline."
  }
}
```

---

### `DATE_RANGE_PICKER` reference
- Use `Type = "DATE_RANGE_PICKER"` to render a MudBlazor date range picker.
- Required props:
  - `Name`: unique state key used in prompt assembly and `BuildPrompt(input)`.
  - `Label`: visible field label.
- Optional props:
  - `Value`: initial range string using `<start> - <end>`, for example `2026-03-01 - 2026-03-31`.
  - `Color`: one of the MudBlazor `Color` enum names such as `Primary`, `Secondary`, `Warning`; omitted values default to `Primary`.
  - `PlaceholderStart`: hint text for the start date input.
  - `PlaceholderEnd`: hint text for the end date input.
  - `HelperText`: helper text rendered below the picker.
  - `DateFormat`: output and parsing format for both dates; defaults to `yyyy-MM-dd`.
  - `PickerVariant`: one of `Dialog`, `Inline`, `Static`; invalid or omitted values fall back to `Dialog`.
  - `UserPrompt`: prompt context text for the selected date range.
  - `Class`, `Style`: forwarded to the rendered component for layout/styling.

#### Example DateRangePicker component
```lua
{
  ["Type"] = "DATE_RANGE_PICKER",
  ["Props"] = {
    ["Name"] = "travelWindow",
    ["Label"] = "Travel window",
    ["Value"] = "2026-06-01 - 2026-06-07",
    ["Color"] = "Secondary",
    ["PlaceholderStart"] = "Start date",
    ["PlaceholderEnd"] = "End date",
    ["HelperText"] = "Select the full period.",
    ["DateFormat"] = "yyyy-MM-dd",
    ["PickerVariant"] = "Dialog",
    ["UserPrompt"] = "Use this as the allowed date range."
  }
}
```

---

### `TIME_PICKER` reference
- Use `Type = "TIME_PICKER"` to render a MudBlazor time picker.
- Required props:
  - `Name`: unique state key used in prompt assembly and `BuildPrompt(input)`.
  - `Label`: visible field label.
- Optional props:
  - `Value`: initial time string. Use the same format as `TimeFormat`; default recommendations are `HH:mm` or `hh:mm tt`.
  - `Placeholder`: hint text shown before a time is selected.
  - `Color`: one of the MudBlazor `Color` enum names such as `Primary`, `Secondary`, `Warning`; omitted values default to `Primary`.
  - `HelperText`: helper text rendered below the picker.
  - `TimeFormat`: output and parsing format; defaults to `HH:mm`, or `hh:mm tt` when `AmPm = true`.
  - `AmPm`: defaults to `false`; toggles 12-hour mode.
  - `PickerVariant`: one of `Dialog`, `Inline`, `Static`; invalid or omitted values fall back to `Dialog`.
  - `UserPrompt`: prompt context text for the selected time.
  - `Class`, `Style`: forwarded to the rendered component for layout/styling.

#### Example TimePicker component
```lua
{
  ["Type"] = "TIME_PICKER",
  ["Props"] = {
    ["Name"] = "meetingTime",
    ["Label"] = "Meeting time",
    ["Value"] = "14:30",
    ["Placeholder"] = "HH:mm",
    ["Color"] = "Error",
    ["HelperText"] = "Pick the preferred meeting time.",
    ["TimeFormat"] = "HH:mm",
    ["AmPm"] = false,
    ["PickerVariant"] = "Dialog",
    ["UserPrompt"] = "Use this as the preferred time."
  }
}
```

## Prompt Assembly - UserPrompt Property
Each component exposes a `UserPrompt` string. When the assistant runs, `AssistantDynamic` recursively iterates over the component tree and, for each component that has a prompt, emits:

```
context:
<UserPrompt>
---
user prompt:
<value extracted from the component>
```

For switches the “value” is the boolean `true/false`; for `WEB_CONTENT_READER` and `FILE_CONTENT_READER` it is the fetched or selected content; for `FILE_ATTACHMENTS` it is the selected file paths and the files are also attached to the chat request; for color pickers it is the selected color text (for example `#FFAA00` or `rgba(...)`, depending on the picker mode); for date and time pickers it is the formatted date, date range, or time string. Always provide a meaningful `UserPrompt` so the final concatenated prompt remains coherent from the LLM’s perspective.

## Advanced Prompt Assembly - BuildPrompt()
If you want full control over prompt composition, define `ASSISTANT.BuildPrompt` as a Lua function. When present, AI Studio calls it and uses its return value as the final user prompt. The default prompt assembly is skipped.

---
### Interface
- `ASSISTANT.BuildPrompt(LuaTable input) => string` must return a **string**, the complete User Prompt.
- If the function is missing, returns `nil`, or returns a non-string, AI Studio falls back to the default prompt assembly.
- Errors in the function are caught and logged, then fall back to the default prompt assembly.
---
### `input` table shape
The function receives a single `input` Lua table with:
- `input.<Name>`: one entry per named component
  - `Type` (string, e.g. `TEXT_AREA`, `DROPDOWN`, `SWITCH`, `COLOR_PICKER`, `DATE_PICKER`, `DATE_RANGE_PICKER`, `TIME_PICKER`)
  - `Value` (current component value)
  - `Props` (readable component props)
- `input.profile`: selected profile data
  - `Name`, `NeedToKnow`, `Actions`, `Num`
  - When no profile is selected, values match the built-in "Use no profile" entry
  - `profile` is a reserved key in the input table
```
input = {
  ["<Name>"] = {
    Type = "<TEXT_AREA|DROPDOWN|SWITCH|WEB_CONTENT_READER|FILE_CONTENT_READER|FILE_ATTACHMENTS|COLOR_PICKER|DATE_PICKER|DATE_RANGE_PICKER|TIME_PICKER>",
    Value = "<string|boolean|table>",
    Props = {
      Name = "<string>",
      Label = "<string?>",
      UserPrompt = "<string?>"
    }
  },
  profile = {
    Name = "<string>",
    NeedToKnow = "<string>",
    Actions = "<string>",
    Num = <number>
  }
}

-- <Name> is the value you set in the components name property
```
---

### Using component metadata inside BuildPrompt
`input.<Name>.Type` and `input.<Name>.Props` are useful when you want to build prompts from a few specific fields without depending on the default `UserPrompt` assembly.

#### Example: build a prompt from two fields
```lua
ASSISTANT.BuildPrompt = function(input)
  local topic = input.Topic and input.Topic.Value or ""
  local includeSummary = input.IncludeSummary and input.IncludeSummary.Value or false

  local parts = {}
  if topic ~= "" then
    table.insert(parts, "Topic: " .. topic)
  end

  if includeSummary then
    table.insert(parts, "Add a short summary at the end.")
  end

  return table.concat(parts, "\n")
end
```

#### Example: reuse a label from `Props`
```lua
ASSISTANT.BuildPrompt = function(input)
  local main = input.Main
  if not main then
    return ""
  end

  local label = main.Props and main.Props.Label or "Main"
  local value = main.Value or ""
  return label .. ": " .. value
end
```

#### Example: resolve a dropdown display value
```lua
ASSISTANT.BuildPrompt = function(input)
  local language = input.TargetLanguage
  if not language then
    return ""
  end

  local selectedValue = language.Value or ""
  local selectedDisplay = language.Display or selectedValue

  return "Translate to: " .. selectedDisplay .. " (" .. selectedValue .. ")"
end
```
---

### Callback result shape
Callbacks may return a partial state update:

```lua
return {
  state = {
    ["<Name>"] = {
      Value = "<optional new value>",
      Props = {
        -- optional writable prop updates
      }
    }
  }
}
```

- `Value` is optional
- `Props` is optional
- `Props` updates are partial
- non-writeable props are ignored and logged

---

### Using `profile` inside BuildPrompt
Profiles are optional user context (e.g., "NeedToKnow" and "Actions"). You can inject this directly into the user prompt if you want the LLM to always see it.

#### Example: Add user profile context to the prompt
```lua
ASSISTANT.BuildPrompt = function(input)
  local parts = {}
  if input.profile and input.profile.NeedToKnow ~= "" then
    table.insert(parts, "User context:")
    table.insert(parts, input.profile.NeedToKnow)
    table.insert(parts, "")
  end
  table.insert(parts, input.Main and input.Main.Value or "")
  return table.concat(parts, "\n")
end
```
## Advanced Layout Options

### `LAYOUT_GRID` reference
A 12-column grid system for organizing content with responsive breakpoints for different screen sizes.
```
+------------------------------------------------------------+
|                           12                               |
+------------------------------------------------------------+

+----------------------------+  +----------------------------+
|            6               |  |            6               |
+----------------------------+  +----------------------------+

+------------+  +------------+  +-----------+  +-------------+
|      3     |  |      3     |  |     3     |  |      3      |
+------------+  +------------+  +-----------+  +-------------+

```

- Use `Type = "LAYOUT_GRID"` to render a MudBlazor grid container.
- Required props:
  - `Name`: unique identifier for the layout node.
- Required structure:
  - `Children`: array of `LAYOUT_ITEM` component tables. Other child component types are ignored.
- Optional props:
  - `Justify`: one of the MudBlazor `Justify` enum names such as `FlexStart`, `Center`, `SpaceBetween`; omitted values fall back to `FlexStart`.
  - `Spacing`: integer spacing between grid items; omitted values fall back to `6`.
  - `Class`, `Style`: forwarded to the rendered `MudGrid` for layout/styling.

#### Example: How to define a flexible grid
```lua
{
  ["Type"] = "LAYOUT_GRID",
  ["Props"] = {
    ["Name"] = "mainGrid",
    ["Justify"] = "FlexStart",
    ["Spacing"] = 2
  },
  ["Children"] = {
    {
      ["Type"] = "LAYOUT_ITEM",
      ["Props"] = {
        ["Name"] = "contentColumn",
        ["Xs"] = 12,
        ["Lg"] = 8
      },
      ["Children"] = {
        ["Type"] = "<TEXT_AREA|BUTTON|BUTTON_GROUP|SWITCH|PROVIDER_SELECTION|...>",
        ["Props"] = {...},
      },
    },
    {
      ["Type"] = "LAYOUT_ITEM",
      ["Props"] = {
        ["Name"] = "contentColumn2",
        ["Xs"] = 12,
        ["Lg"] = 8
      },
      ["Children"] = {
        ["Type"] = "<TEXT_AREA|BUTTON|BUTTON_GROUP|SWITCH|PROVIDER_SELECTION|...>",
        ["Props"] = {...},
      },
    },
    ...
  }
}
```
For a visual example and a full explanation look [here](https://www.mudblazor.com/components/grid#spacing)

---

### `LAYOUT_ITEM` reference
`LAYOUT_ITEM` is used to wrap children components to use them into a grid.
The Breakpoints define how many columns the wrapped components take up in a 12-column grid.
Read more about breakpoint [here](https://www.mudblazor.com/features/breakpoints#breakpoints).

- Use `Type = "LAYOUT_ITEM"` to render a MudBlazor grid item.
- Required props:
  - `Name`: unique identifier for the layout node.
- Intended parent:
  - Use this component inside `LAYOUT_GRID`.
- Optional props:
  - `Xs`, `Sm`, `Md`, `Lg`, `Xl`, `Xxl`: integer breakpoint widths. Omit a breakpoint to leave it unset.
  - `Class`, `Style`: forwarded to the rendered `MudItem` for layout/styling.
- `Children` may contain any other assistant components you want to place inside the item.

#### Example: How to wrap a child component and define its breakpoints
```lua
{
  ["Type"] = "LAYOUT_ITEM",
  ["Props"] = {
    ["Name"] = "contentColumn",
    ["Xs"] = 12,
    ["Lg"] = 8
  },
  ["Children"] = {
    {
      ["Type"] = "<TEXT_AREA|BUTTON|BUTTON_GROUP|SWITCH|PROVIDER_SELECTION|...>",
      ["Props"] = {...},
    }
  }
}
```
For a full explanation look [here](https://www.mudblazor.com/api/MudItem#pages)

---

### `LAYOUT_PAPER` reference
- Use `Type = "LAYOUT_PAPER"` to render a MudBlazor paper container.
- Required props:
  - `Name`: unique identifier for the layout node.
- Optional props:
  - `Elevation`: integer elevation; omitted values fall back to `1`.
  - `Height`, `MaxHeight`, `MinHeight`, `Width`, `MaxWidth`, `MinWidth`: CSS size values such as `100%`, `24rem`, `50vh`.
  - `IsOutlined`: defaults to `false`; toggles outlined mode.
  - `IsSquare`: defaults to `false`; removes rounded corners.
  - `Class`, `Style`: forwarded to the rendered `MudPaper` for layout/styling.
- `Children` may contain any other assistant components you want to wrap.

#### Example: How to define a MudPaper wrapping child components
```lua
{
  ["Type"] = "LAYOUT_PAPER",
  ["Props"] = {
    ["Name"] = "contentPaper",
    ["Elevation"] = 2,
    ["Width"] = "100%",
    ["IsOutlined"] = true
  },
  ["Children"] = {
    {
      ["Type"] = "<TEXT_AREA|BUTTON|BUTTON_GROUP|SWITCH|PROVIDER_SELECTION|...>",
      ["Props"] = {...},
    },
    ...
  }
}
```
For a visual example and a full explanation look [here](https://www.mudblazor.com/components/paper#material-design)

---

### `LAYOUT_STACK` reference
- Use `Type = "LAYOUT_STACK"` to render a MudBlazor stack layout.
- Required props:
  - `Name`: unique identifier for the layout node.
- Optional props:
  - `IsRow`: defaults to `false`; renders items horizontally.
  - `IsReverse`: defaults to `false`; reverses the visual order.
  - `Breakpoint`: one of the MudBlazor `Breakpoint` enum names such as `Sm`, `Md`, `Lg`; omitted values fall back to `None`.
  - `Align`: one of the MudBlazor `AlignItems` enum names such as `Start`, `Center`, `Stretch`; omitted values fall back to `Stretch`.
  - `Justify`: one of the MudBlazor `Justify` enum names such as `FlexStart`, `Center`, `SpaceBetween`; omitted values fall back to `FlexStart`.
  - `Stretch`: one of the MudBlazor `StretchItems` enum names such as `None`, `Start`, `End`, `Stretch`; omitted values fall back to `None`.
  - `Wrap`: one of the MudBlazor `Wrap` enum names such as `Wrap`, `NoWrap`, `WrapReverse`; omitted values fall back to `Wrap`.
  - `Spacing`: integer spacing between child components; omitted values fall back to `3`.
  - `Class`, `Style`: forwarded to the rendered `MudStack` for layout/styling.
- `Children` may contain any other assistant components you want to arrange.

#### Example: Define a stack of children components
```lua
{
  ["Type"] = "LAYOUT_STACK",
  ["Props"] = {
    ["Name"] = "toolbarRow",
    ["IsRow"] = true,
    ["Align"] = "Center",
    ["Justify"] = "SpaceBetween",
    ["Spacing"] = 2
  },
  ["Children"] = {
    {
      ["Type"] = "<TEXT_AREA|BUTTON|BUTTON_GROUP|SWITCH|PROVIDER_SELECTION|...>",
      ["Props"] = {...},
    },
    ...
  }
}
```
For a visual example and a full explanation look [here](https://www.mudblazor.com/components/stack#basic-usage)

---

### `LAYOUT_ACCORDION` reference
- Use `Type = "LAYOUT_ACCORDION"` to render a MudBlazor accordion container (`MudExpansionPanels`).
- Required props:
  - `Name`: unique identifier for the layout node.
- Required structure:
  - `Children`: array of `LAYOUT_ACCORDION_SECTION` component tables. Other child component types are ignored by intent and should be avoided.
- Optional props:
  - `AllowMultiSelection`: defaults to `false`; allows multiple sections to stay expanded at the same time.
  - `IsDense`: defaults to `false`; reduces the visual density of the accordion.
  - `HasOutline`: defaults to `false`; toggles outlined panel styling.
  - `IsSquare`: defaults to `false`; removes rounded corners from the accordion container.
  - `Elevation`: integer elevation; omitted values fall back to `0`.
  - `HasSectionPaddings`: defaults to `false`; toggles the section gutter/padding behavior.
  - `Class`, `Style`: forwarded to the rendered `MudExpansionPanels` for layout/styling.

#### Example: Define an accordion container
```lua
{
  ["Type"] = "LAYOUT_ACCORDION",
  ["Props"] = {
    ["Name"] = "settingsAccordion",
    ["AllowMultiSelection"] = true,
    ["IsDense"] = false,
    ["HasOutline"] = true,
    ["IsSquare"] = false,
    ["Elevation"] = 0,
    ["HasSectionPaddings"] = true
  },
  ["Children"] = {
    {
      ["Type"] = "LAYOUT_ACCORDION_SECTION",
      ["Props"] = {
        ["Name"] = "generalSection",
        ["HeaderText"] = "General"
      },
      ["Children"] = {
        {
          ["Type"] = "<TEXT_AREA|BUTTON|BUTTON_GROUP|SWITCH|PROVIDER_SELECTION|...>",
          ["Props"] = {...},
        }
      }
    }
  }
}
```
Use `LAYOUT_ACCORDION` as the outer wrapper and put the actual content into one or more `LAYOUT_ACCORDION_SECTION` children.

---

### `LAYOUT_ACCORDION_SECTION` reference
- Use `Type = "LAYOUT_ACCORDION_SECTION"` to render one expandable section inside `LAYOUT_ACCORDION`.
- Required props:
  - `Name`: unique identifier for the layout node.
  - `HeaderText`: visible header text shown in the section title row.
- Intended parent:
  - Use this component inside `LAYOUT_ACCORDION`.
- Optional props:
  - `IsDisabled`: defaults to `false`; disables user interaction for the section.
  - `IsExpanded`: defaults to `false`; sets the initial expanded state.
  - `IsDense`: defaults to `false`; reduces section density.
  - `HasInnerPadding`: defaults to `true`; controls the inner content gutter/padding.
  - `HideIcon`: defaults to `false`; hides the expand/collapse icon.
  - `HeaderIcon`: icon rendered before the header text, see [Icons](#icons).
  - `HeaderColor`: one of the MudBlazor `Color` enum names such as `Primary`, `Secondary`, `Warning`; omitted values fall back to `Inherit`.
  - `HeaderTypo`: one of the MudBlazor `Typo` enum names such as `body1`, `subtitle1`, `h6`; omitted values follow the renderer default.
  - `HeaderAlign`: one of the MudBlazor `Align` enum names such as `Start`, `Center`, `End`; omitted values follow the renderer default.
  - `MaxHeight`: nullable integer max height in pixels for the expanded content area.
  - `ExpandIcon`: icon used for the expand/collapse control, see [Icons](#icons).
  - `Class`, `Style`: forwarded to the rendered `MudExpansionPanel` for layout/styling.
- `Children` may contain any other assistant components you want to reveal inside the section.

#### Example: Define an accordion section
```lua
{
  ["Type"] = "LAYOUT_ACCORDION_SECTION",
  ["Props"] = {
    ["Name"] = "advancedOptions",
    ["HeaderText"] = "Advanced options",
    ["IsDisabled"] = false,
    ["IsExpanded"] = true,
    ["IsDense"] = false,
    ["HasInnerPadding"] = true,
    ["HideIcon"] = false,
    ["HeaderIcon"] = "lucide:sliders-horizontal",
    ["HeaderColor"] = "Primary",
    ["HeaderTypo"] = "subtitle1",
    ["HeaderAlign"] = "Start",
    ["MaxHeight"] = 320,
    ["ExpandIcon"] = "lucide:chevron-down"
  },
  ["Children"] = {
    {
      ["Type"] = "<TEXT_AREA|BUTTON|BUTTON_GROUP|SWITCH|PROVIDER_SELECTION|...>",
      ["Props"] = {...},
    }
  }
}
```
`MaxHeight` is an integer pixel value, unlike `LAYOUT_PAPER` sizing props which accept CSS length strings such as `24rem` or `50vh`.

## Useful Lua Functions
### Included lua libraries
- [Basic Functions Library](https://www.lua.org/manual/5.2/manual.html#6.1)
- [Coroutine Manipulation Library](https://www.lua.org/manual/5.2/manual.html#6.2)
- [String Manipulation Library](https://www.lua.org/manual/5.2/manual.html#6.4)
- [Table Manipulation Library](https://www.lua.org/manual/5.2/manual.html#6.5)
- [Mathematical Functions Library](https://www.lua.org/manual/5.2/manual.html#6.6)
- [Bitwise Operations Library](https://www.lua.org/manual/5.2/manual.html#6.7)
---

### Logging helpers
The assistant runtime exposes basic logging helpers to Lua. Use them to debug custom prompt building.

- `LogDebug(message)`
- `LogInfo(message)`
- `LogWarning(message)`
- `LogError(message)`
- `InspectTable(table)` returns a readable string representation of a Lua table for debugging.

#### Example: Use Logging in lua functions
```lua
ASSISTANT.BuildPrompt = function(input)
  LogInfo("BuildPrompt called")
  LogDebug(InspectTable(input))
  return input.Text and input.Text.Value or ""
end
```
---

### Date/time helpers (assistant plugins only)
Use these when you need timestamps inside Lua.

- `DateTime(format)` returns a table with date/time parts plus a formatted string.
  - `format` is optional; default is `yyyy-MM-dd HH:mm:ss` (ISO 8601-like).
  - `formatted` contains the date in your desired format (e.g. `dd.MM.yyyy HH:mm`) or the default.
  - `formatted` looks the same on every computer, whatever its region settings: `:` and `/` stay as written, the calendar is the Gregorian one, and the names of months and days are English, e.g., `MMMM` gives `March`.
  - Members: `year`, `month`, `day`, `hour`, `minute`, `second`, `millisecond`, `formatted`.
- `Timestamp()` returns a UTC timestamp in ISO-8601 format (`O` / round-trip), e.g. `2026-03-02T21:15:30.1234567Z`.

#### Example: Use the datetime functions in lua 
```lua
local dt = DateTime("yyyy-MM-dd HH:mm:ss")
LogInfo(dt.formatted)
LogInfo(Timestamp())
LogInfo(dt.day .. "." .. dt.month .. "." .. dt.year)
```

## General Tips

1. Give every component a _**unique**_ `Name`— it’s used to track state and treated like an Id.
2. Keep in mind that components and their properties are _**case-sensitive**_ (e.g. if you write `["Type"] = "heading"` instead of `["Type"] = "HEADING"` the component will not be registered). Always copy-paste the component from the `plugin.lua` manifest to avoid this.
3. When you expect default content (e.g., a textarea with instructions), keep `UserPrompt` but also set `PrefillText` so the user starts with a hint.
4. If you need extra explanatory text (before or after the interactive controls), use `TEXT` or `HEADING` components.
5. Keep `Preselect`/`PreselectContentCleaner` flags in `WEB_CONTENT_READER` to simplify the initial UI for the user.

## Useful Resources
- [translation example](./examples/translation/plugin.lua)
- [plugin.lua - Lua Manifest](https://github.com/MindWorkAI/AI-Studio/tree/main/app/MindWork%20AI%20Studio/Plugins/assistants/plugin.lua)
- [Lucide Icons](https://lucide.dev/icons/), named as `"lucide:<name>"`
- [MudBlazor Icons](https://www.mudblazor.com/features/icons#icons), the older way to name an icon
- [AI Studio Repository](https://github.com/MindWorkAI/AI-Studio/)
- [Lua 5.2 Reference Manual](https://www.lua.org/manual/5.2/manual.html)
- [MudBlazor Documentation](https://www.mudblazor.com/docs/overview)
