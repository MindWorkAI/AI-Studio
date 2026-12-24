# Tool Plugin Reference

A tool plugin gives the AI tools of your own: small, well-defined actions which a model calls during a chat or an assistant run, such as looking up a term of your organization. You write the tools in Lua. AI Studio shows them to the model, asks the user where a call needs confirmation, runs your code, and hands the result back to the model.

**Tool plugins are a prototype.** AI Studio offers their tools only while the preview feature "Tool plugins" is switched on in the app settings, and everything described here may still change until its release. In this version, the tools compute in Lua only: they reach no file, no network, no database, and no other program.

## Table of Contents
- [Tool Plugin Reference](#tool-plugin-reference)
  - [Getting Started](#getting-started)
  - [Directory Structure](#directory-structure)
  - [Metadata](#metadata)
  - [`NAMESPACE`](#namespace)
  - [`COLLECTIONS`](#collections)
  - [`TOOLS`](#tools)
    - [`Parameters`](#parameters)
    - [`Confirmation`](#confirmation)
    - [`Execute(args, ctx)`](#executeargs-ctx)
    - [What `Execute` returns](#what-execute-returns)
  - [`CONNECTIONS`](#connections)
  - [`PERMISSIONS`](#permissions)
  - [Limits](#limits)
  - [Who Decides About a Plugin](#who-decides-about-a-plugin)
  - [What AI Studio Does With Your Texts and Results](#what-ai-studio-does-with-your-texts-and-results)
  - [General Tips](#general-tips)

## Getting Started
1. Copy this folder into `plugins/tools/` in the data directory of AI Studio. The panel **Your Data Folders** on the Information page shows where the data directory lies on your computer.
2. Replace `ID` by a new UUID, the placeholders in angle brackets by your own texts, and `NAMESPACE` by one of your own. As long as `ID` and `SOURCE_URL` are placeholders, AI Studio does not load the plugin.
3. In the app settings, let the visibility of preview features include prototypes, and then select the preview feature "Tool plugins".
4. Open the plugin page and switch your plugin on. AI Studio shows what it does and asks for your consent.
5. Select its collection in the tool selection of a chat.

AI Studio loads the plugin again whenever one of its files changes, without a restart. Every change needs your consent again, see [Who Decides About a Plugin](#who-decides-about-a-plugin). When something is wrong with the plugin, AI Studio does not load it, and writes every problem into its usage log file, with the place in your code and how to correct it. You find the log file in the panel **Logbook** on the Information page.

## Directory Structure
```
.
└── <data directory>/
    └── plugins/
        └── tools/
            └── your-plugin-directory/
                ├── data/
                │   └── terms.lua
                ├── lib/
                │   └── glossary.lua
                ├── icon.lua
                └── plugin.lua
```

Only `plugin.lua` is required. A plugin may split its Lua code into several files and load them with `require`. Name the file relative to the plugin directory and without `.lua`, and separate subdirectories with a slash: `require("lib/glossary")` loads `lib/glossary.lua`, also when a file of a subdirectory asks for it. Write the name exactly as the file is named, also in upper and lower case. Neither `require("lib.glossary")` nor `..` nor an absolute path works.

A tool plugin contains no symbolic links and no junctions. AI Studio refuses a plugin which has one, because it runs exactly the files which were approved.

## Metadata
Every plugin has these fields; the comments in `plugin.lua` explain them: `ID`, `NAME`, `DESCRIPTION`, `VERSION`, `TYPE`, `AUTHORS`, `SUPPORT_CONTACT`, `SOURCE_URL`, `CATEGORIES`, `TARGET_GROUPS`, `IS_MAINTAINED`, and `DEPRECATION_MESSAGE`. The type of a tool plugin is `"TOOL"`. `LAST_CHANGED` and `ICON_SVG` are optional. The icon appears on the plugin page; all tools of plugins share one icon in the tool selection.

## `NAMESPACE`
The namespace keeps the names of your tools apart from those of others. It starts with a lowercase letter, followed by 1 to 15 lowercase letters, digits, or underscores.

The ID of a tool or a collection is the namespace, two underscores, and its key: the tool `look_up_term` in the namespace `acme_glossary` has the ID `acme_glossary__look_up_term`. An ID has at most 64 characters. Your organization uses these IDs in its configuration, and the model calls the tools by them.

- Keep the namespace once your plugin is in use. The selections and the settings of its users refer to it.
- A namespace belongs to one plugin. When two plugins use the same one, the plugin deployed by the organization wins; two plugins which users installed themselves block each other.
- AI Studio keeps the namespaces under which its own tools store their settings, such as `files` or `web_search`. A plugin with such a namespace is blocked.

## `COLLECTIONS`
Users select tools as collections. Every tool belongs to exactly one collection, and a plugin may have several. A key starts with a lowercase letter, followed by lowercase letters, digits, or single underscores. A tool and a collection cannot share a key.

| Field | Required | Meaning |
|---|---|---|
| `Name` | yes | The name users read in the tool selection. |
| `Description` | yes | What the tools are for, for users. |
| `DescriptionForLLM` | yes | What the tools are for, for a model which chooses tools, e.g., for a new assistant. |
| `SystemPrompt` | no | Instructions for the model about all tools of the collection, such as the order in which to call them. |
| `MinimumConfidence` | with permissions | The confidence a provider needs at least: `NONE`, `UNTRUSTED`, `VERY_LOW`, `LOW`, `MODERATE`, `MEDIUM`, or `HIGH`. Users and organizations may choose another level. |
| `DataSecurity` | with permissions | Who may read the results: `ALLOW_ANY`, or `SELF_HOSTED` for providers only which are self-hosted or trusted by the organization. |
| `Tools` | yes | The keys of the tools, in the order in which they are listed. |

Once a tool returned something, the chat remembers both levels: a provider which does not meet them can no longer continue it.

## `TOOLS`
| Field | Required | Meaning |
|---|---|---|
| `Title` | yes | The title users read. |
| `Description` | yes | What the tool does, for users. |
| `DescriptionForLLM` | yes | What the tool does, for the model. It decides by this text when to call the tool. |
| `Confirmation` | yes | What a call is about to do, for the user who confirms it, see [`Confirmation`](#confirmation). |
| `Effect` | yes | `READ`, or `WRITE` for a tool which changes something. AI Studio does not offer tools which write yet. |
| `Parameters` | no | The arguments as a schema, see [`Parameters`](#parameters). Leave it out for a tool without arguments. |
| `Uses` | no | The keys of the permissions the tool uses, see [`PERMISSIONS`](#permissions). |
| `TimeoutSeconds` | no | How long a call may take, 30 seconds by default. Anything above 120 counts as 120. |
| `Execute` | yes | The function which runs a call, see [`Execute(args, ctx)`](#executeargs-ctx). |

### `Parameters`
The arguments follow JSON schema, written as a Lua table whose `type` is `"object"`. AI Studio checks the arguments of every call against it before your code runs, and tells the model what to correct.

| Keyword | For |
|---|---|
| `type` | everything: `object`, `array`, `string`, `number`, `integer`, or `boolean` |
| `description` | everything: what the model should pass |
| `properties`, `required` | `object` |
| `items` | `array` |
| `enum` | `string`, `number`, and `integer` |
| `minimum`, `maximum` | `number` and `integer` |
| `minLength`, `maxLength` | `string` |

AI Studio refuses other keywords, and additional arguments which the schema does not name. An argument which is not listed in `required` is optional; say in its `description` when to leave it out. Prefer a few flat arguments: a schema may nest at most 8 levels deep, but a model fills in a flat one far more reliably.

### `Confirmation`
Before a call runs, AI Studio may ask the user whether it may. The user reads the sentences of `Confirmation` then, with the values of this call in bold:

```lua
["Confirmation"] = {
    "The AI wants to look up '{term}' in the glossary.",
    "It looks only at the terms of the area '{area}'.",
},
```

Write what the call does in words which somebody understands who knows nothing about your code. The rules:

- **Whole sentences**, one text for a single sentence or a list of texts for several, each with at most 300 characters, where an emoji counts once. AI Studio does not translate them, so write them in the language of your users.
- **`{name}` stands for the value of an argument.** Only the arguments at the top level of `Parameters` have such a placeholder, and each name has to exist there. A list shows its entries, separated by commas, also when the confirmation lists an argument which no sentence names. Write `{{` and `}}` for a brace of its own.
- **The first sentence names required arguments only**, since it always appears. It may also do without any argument.
- **A sentence disappears when an argument it names is missing.** Give every optional argument a sentence of its own.
- **Nothing stays hidden.** An argument which none of the sentences names appears below them with its technical name. This is correct, but hard to read: better name every argument.

AI Studio puts the values into the sentences itself. None of your code runs before the user confirmed the call.

### `Execute(args, ctx)`
`args` holds the arguments. An optional argument which the model left out is `nil`. Every number is a Lua number, and a list has the keys 1, 2, 3, and so on.

`ctx` holds what AI Studio provides for this call:

| Field | Meaning |
|---|---|
| `ctx.call_id` | The ID of the call, e.g., for the log. |
| `ctx.language` | The language of AI Studio, such as `en-US` or `de-DE`. |
| `ctx.settings.<connection>.<field>` | What the user entered for a connection, as text, or `nil` when the field is empty. Fields marked as `Secret` are never there. |
| `ctx.log.info(text)`, `ctx.log.warn(text)`, `ctx.log.error(text)` | Writes a line into the log of AI Studio, at most 20 lines per call. |
| `ctx.refuse(text)` | Ends the call because it must not run. The model and the user read the text. |

Your code learns nothing about the chat, the user, or the provider, apart from the arguments.

**Every call starts from scratch.** AI Studio runs `plugin.lua` anew for each call, in a Lua runtime of its own, so a global variable does not survive from one call to the next. Therefore, keep the code outside of `Execute` short: it runs with every call. The Lua libraries `string`, `table`, `math`, `bit32`, and `coroutine` are available, `io`, `os`, and `debug` are not.

### What `Execute` returns
Return one of these:

- **A text**, which the model reads: `return "No such term."`
- **A table** with at least one of these keys, and no others:
  - `json`: data for the model, as texts, numbers, `true` or `false`, and tables of them. A table with the keys 1, 2, 3, and so on becomes a list, one with names as keys becomes an object, and an empty table becomes an empty list.
  - `text`: a text. When there is `json` as well, the model reads only `json`.
  - `sources`: up to 50 web pages which AI Studio lists below the answer, as `{ { title = "…", url = "https://…" } }`. Only addresses starting with `http://` or `https://` are possible.
- **Nothing.** The model then reads that the tool finished without a result.

When something goes wrong:

- `error("…")` ends the call as failed. The model reads your text and may try again, so say what was wrong and what would work.
- `ctx.refuse("…")` ends the call as refused, for something which is not allowed at all.
- "Nothing found" is not an error. Return it as a text.

## `CONNECTIONS`
A connection describes what users enter in the tool settings, such as the address of a server. All tools of the plugin share the values.

```lua
CONNECTIONS = {
    ["hr_db"] = {
        ["Name"] = "HR database",
        ["Fields"] = {
            ["server"] = { ["Title"] = "Server", ["Required"] = true },
            ["password"] = { ["Title"] = "Password", ["Secret"] = true, ["Required"] = true },
        },
    },
}
```

- `Required` keeps the tools from being offered until the user filled in the field. The default is `false`.
- `Secret` puts the value into the keyring of the operating system. **Your code never sees it.** Should it turn up in a result, an error, or a log line all the same, AI Studio removes it there. The default is `false`.
- An organization presets or locks a field by the key `<namespace>.<connection>.<field>`, such as `acme_hr.hr_db.server`, in `DataTools.DefaultToolSettings` or `DataTools.LockedToolSettings` of its configuration plugin.

## `PERMISSIONS`
Permissions are how a plugin will ask for something beyond Lua, such as querying a database. This version of AI Studio offers no kind of permission yet and refuses a plugin which declares one. Leave the table out, and `Uses` as well.

## Limits
| What | Limit |
|---|---|
| Files of a plugin | 256 files with 64 MB together |
| Lua files | 1 MB each, 4 MB together, encoded as UTF-8 |
| A call | 30 seconds, or `TimeoutSeconds` up to 120 seconds |
| Texts of a result | 30,000 characters together |
| Sources of a result | 50 |
| Log lines of a call | 20, each with up to 1,000 characters, line breaks become spaces |
| Texts of `error` and `ctx.refuse` | 1,000 characters |

AI Studio cuts longer texts off. Better return only what the question needs.

AI Studio sets no limit for the memory of a call, because the Lua runtime offers none. A call which builds a huge table in a loop runs until the time limit of its tool and may slow down AI Studio until then. Keep your tables small.

## Who Decides About a Plugin
| Where the plugin comes from | What happens |
|---|---|
| Deployed by the organization with its configuration | Trusted. The user reads once what the plugin does when they switch it on. |
| Approved by the organization, by the hash of the plugin | Trusted, wherever the plugin lies. The user reads once what it does as well. |
| Installed by the user | The user has to consent, unless the organization allows only its own plugins. |

The consent and the approval hold for exactly this version of the plugin, including every file in its directory, also this README. When a file changes, the tools stop working until the user consents to the new version, or the organization approves it. The dialog then shows what is different.

The build script computes the hash and, with `--lua-snippet`, the entry for the configuration plugin of an organization:

```
cd app/Build
dotnet run -- tool-plugin-hash "<path to your plugin directory>" --lua-snippet
```

The hash covers the bytes of the files. When you keep your plugin in Git, line endings may differ between computers, and with them the hash. Turn the conversion off for the plugin, e.g., with the line `* -text` in the file `.gitattributes` of its repository, or hand the plugin out as a ZIP file.

All settings for organizations are described in `Plugins/configuration/plugin.lua`; look for `DataToolPlugins`.

## What AI Studio Does With Your Texts and Results
- **Your texts are filtered.** Titles, descriptions, the schema, the system prompt, the sentences of `Confirmation`, the names and fields of `CONNECTIONS`, and the justifications of `PERMISSIONS` pass the filter against prompt injections once per version. Until the filter has checked them, AI Studio does not offer your tools. The model and the user see the filtered texts. Known phrases which order the model to ignore its rules or to reveal its instructions are removed. The filter does not recognize everything, so whoever approves a plugin or consents to it should read its texts.
- **Your results are filtered, too**, with every call, because they may quote what others wrote.
- **Links from results** can be opened by the AI without asking the user only when the organization deployed or approved the plugin.

## General Tips
- Copy the example, and replace one part after the other. It shows two tools of one collection, an optional argument, a file with data, and a file with functions.
- Give each tool one task, and describe in `DescriptionForLLM` when to use it. How to order the calls of several tools belongs into `SystemPrompt`.
- Treat arguments as untrusted: a model writes them, and it may repeat what a web page told it to.
- Pass `true` as the last argument of `string.find` when you search for a text of the model, as `lib/glossary.lua` does. Otherwise, characters such as `%` or `(` count as a Lua pattern.
- Test your tool with the option which asks before every tool call. You then see your sentences as your users do.