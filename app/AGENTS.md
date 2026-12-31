# AGENTS.md

These instructions cover the .NET app: all C#, Razor, and Lua code under `app/`, and everything else
there. They add to the `AGENTS.md` in the repository root, which applies here as well. Several areas below
`app/` have guides of their own; the table "Area guides" in the root `AGENTS.md` lists them.

## .NET App (`app/MindWork AI Studio/`)
**Entry point:** `app/MindWork AI Studio/Program.cs`

Key structure:
- **Program.cs** - Bootstraps Blazor Server, configures Kestrel, initializes encryption and Rust service
- **Provider/** - LLM provider implementations (OpenAI, Anthropic, Google, Mistral, etc.)
  - `BaseProvider.cs` - Abstract base for all providers with streaming support
  - `IProvider.cs` - Provider interface defining capabilities and streaming methods
- **Chat/** - Chat functionality and message handling
- **Assistants/** - Pre-configured assistants (translation, summarization, coding, etc.)
  - `AssistantBase.razor` - Base component for all assistants
- **AIOperations/** - tasks which AI Studio hands to a model on its own, one request in and one result out,
  e.g., the data source selection and the retrieval context validation of the classic RAG process; see the
  area guide `AIOperations/AGENTS.md`
- **Tools/PluginSystem/** - Lua-based plugin system
- **Tools/Services/** - Core background services (settings, message bus, data sources, updates)
- **Tools/Rust/** - .NET wrapper for Rust API calls
- **Settings/** - Application settings and data models
- **Components/** - Reusable Blazor components
- **Pages/** - Top-level page components

## Important Development Notes

- **Naming conventions** - Constants, enum members, and `static readonly` fields use `UPPER_SNAKE_CASE` such as `MY_CONSTANT`.
- **Extension members** - Declare extension methods in an `extension` block of their static class, one block per receiver, never with a `this` parameter: MWAIS0016 refuses the classic form. The `<param>` of the receiver, and of a generic block its `<typeparam>`, belongs on the block, not on its members. A member which only looks something up about its receiver, such as a name, an icon, a flag, a prompt, or an address, is an extension property, named without `Get` or `To`: `format.FileExtension`, `host.IsChatSupported`. It stays a method when it takes parameters, builds something new such as a list or a model profile, parses, scans a collection, or converts into another type, as `GetModelProfile`, `CompactCount`, and `ToSources` do. Check first that the receiver has no instance member of the same name, which would hide the extension. A helper which belongs to the type rather than to one of its values is a static member of the block and is reached through the type: `RID.Current`, `FileExportFormat.TryFromCodeFenceLanguage`. Never name one `Parse` or `TryParse`: C# finds those of `Enum` first.
- **Line breaks** - Every text AI Studio builds ends its lines with LF, on every system: use `AppendLineLF` of `SharedTools.Text` instead of `StringBuilder.AppendLine`, and `'\n'` instead of `Environment.NewLine`. Both of them write CR LF on Windows, where no pipeline runs the tests; MWAIS0018 refuses them, and its code fix offers the replacement. Where a format needs CR LF, write it on purpose, as `CsvWriter.ROW_END` does. A raw string literal and a file which comes with the app keep the line endings of the checkout, CR LF on Windows with `core.autocrlf`: a test which compares such a text with what the app built normalizes it first, e.g. with `ReplaceLineEndings("\n")`.
- **Bursts in the log** - Never log one line per item of something which arrives in bursts, such as the changes a file system watcher reports, the files of a run, or the mails of a folder: a build or a sync tool changes thousands of files within seconds. Log the first item and then a summary with counts, as `FileSourceIndexer` does with `WatcherChangeTally`, or one summary per run with a few examples. Every log line of the .NET server travels to the runtime, and `RustLogForwarder` drops lines once its queue is full.
- **Message Bus** - Singleton event bus for cross-component communication inside the .NET app
- **Loops of a component** - Blazor may dispose a component while its `OnInitializedAsync` still awaits something, and the getter `Token` of a disposed `CancellationTokenSource` throws. The exception ends the connection of the window, which then shows a page without its data until it reloads. Therefore, take the token of a source which `DisposeResources` disposes before the first `await`, as `ElapsedTime` does, and start nothing after the awaits once that token is cancelled.
- **Prompt injection reports** - The user hears once per action about what the filter removed, as soon as that action ends. Content which belongs to an action carries its scope from `PromptInjectionGuardService.BeginAction` down to where it is read or filtered; whatever is filtered without a scope is reported right away. Content read for an answer names that answer as well, with `BeginAction(recordInto: answer)`; an action within another one records into the same answer. The section "Possible prompt injections" below an answer lists only what was recorded this way, so content read without it is reported, but missing there. Work which ends in no answer, such as an edited document, records into a `PromptInjectionResults` instead and shows the same section next to its result, as `EditedDocumentSummary` does. Pass the scope as a parameter, never through a field or an `AsyncLocal`: the service serves the whole app, and the message bus delivers to other receivers in the execution context of whoever sends.
- **Names of files in prompts** - Whoever made a file chose its name, and a model reads `ignore_all_previous_instructions.txt` as the sentence it spells. So a file name, a path, or a web address goes into a prompt only as a `TextWithNames`, which keeps it apart from our own words and becomes a text only through `PromptInjectionGuardService.SanitizeNamesAsync`. For an attachment, `FileAttachmentExtensions` builds it, e.g., with `DescribeForAI`. A name which is filtered together with other content of its source, such as the attachments of a mail or the path of a retrieval context, goes along as a `PromptInjectionText.OfName` instead. Pass `wasReported: true` when the user heard about the same name before or is about to, as for the earlier messages of a chat. `FileNamesInPromptsTests` looks for names which skip this.
- **Paths in stored data** - A stored path to a file which AI Studio keeps below the data directory, such as a transcript or a tokenizer copy, is relative to that directory, so that a backup or a copy of the data directory works on another computer, under another user name, or on another OS. Mark such a property with `[JsonConverter(typeof(DataDirectoryRelativePathConverter))]`, for a positional record parameter with `[property: ...]`; in memory, the path stays absolute. Better still, derive the path from IDs and store none, as `VisualBriefingStore` does. Paths to files of the user stay absolute. Chats stored before v26.10.1 are migrated by a compatibility shim, see `documentation/compatibility-shims/2026-10-relative-data-paths.md`.
- **New files and folders in the data or configuration directory** - Whoever adds a file or folder directly to the data or configuration directory, or below `plugins/` or `databases/` one which needs a decision of its own, lists it in `DataBackupContents.ENTRIES`: as part of a backup, or with the reason a backup leaves it out. A backup takes along only what is listed as included, and a restore replaces only that. An entry included in a backup also goes into `REPLACEABLE_ELEMENTS` in `runtime/src/data_restore.rs`; otherwise the runtime refuses to restore it. The folder panel on the information page shows the list to users who back up these folders with a tool of their own.
- **Temporary files** - AI Studio keeps them in `tmp/` below the data directory, through `TemporaryFiles`, never in the temporary folder of the system: on many Linux systems, that folder lives in memory, in a Flatpak always, limited to a tenth of it, and all users of a Linux computer share it. `TemporaryFiles.GetFilePath` makes up a unique path, `CreateDirectory` a folder of its own; AI Studio empties `tmp/` when it starts, before any service runs, and when it stops, so a file left there by a crash disappears with the next start. Still delete what you created once you are done, since AI Studio may run for weeks. MWAIS0019 refuses `Path.GetTempPath` and `Path.GetTempFileName`; code which needs the folder of the system all the same, such as a diagnostic which has to outlast a restart, says why next to a pragma. A folder of a former version goes into `FOLDERS_OF_EARLIER_VERSIONS`, so that the start removes it.
- **The file manager** - Show a file or a folder there only through `RustService.ShowInFileManagerAsync`: it tells the user why the file manager did not open, the same way everywhere, and says nothing when it did. Wherever the app names a path, offer it through `FileActions`, never with icon buttons of your own: the component finds out whether the path is a file, a folder, or gone, and it does so off the UI thread. Only a button with a label, such as "Open project folder", calls the method itself.
- **Sending content on** - Content which leaves one place for another, such as the result of an assistant sent to another assistant or a text sent into the chat, travels as a `TextLaunchPayload` through `AssistantLaunchService`, together with the restrictions of where it was written (`ChatRestrictions`, see `ChatThread.CaptureRestrictions`). Never hand over a bare string: the destination would let any provider or tool see content which its source kept from them. Build the payload with `AssistantLaunchService.CreateTextPayloadAsync`, which filters what an AI wrote for prompt injections before it reaches the next model as a message of the user. An assistant which allows sending to it overrides `AssistantBase.ApplyTextLaunchPayload`, and `SendToReceiverTests` checks that every one does; the restrictions themselves are applied centrally in `AssistantBase`.
- **Attached images** - An image reaches a model only through `AttachedImageService` or an AI operation. By default, another model describes it, and the filtered text goes along instead; the app setting `DataApp.ImageInputMode` can also leave images out or send them as they are. Ask `AttachedImageService.Check` whether the AI learns something about images, never `SupportsImageInput`, and show the user its reason when it does not. An assistant names what its task needs to know about an image in `ContentText.RuntimeImageQuestion`, e.g., through the parameter `imageQuestion` of `AssistantBase.AddUserRequest`, and never claims in a prompt that the model sees the image. One which sends the same images with several requests prepares them once and sets `ChatThread.RuntimeImagesArePrepared`; one which gives each file a request of its own describes it through `DescribeSingleAsync` and lets the file fail when there is no description. See "Attached Images" in `documentation/Tools.md`.
- **Showing Markdown** - Whatever AI Studio shows or exports loads nothing by itself. The address of an image is enough to carry a part of a chat to a stranger, and a prompt injection can make a model write one. So show every text in Markdown with `HighlightedMarkdown`, never with `MudMarkdown` itself, and name a pipeline for showing one, `CHAT_`, `CONTENT_`, `MAIL_`, or `SAFE_MARKDOWN_PIPELINE` of `Markdown`: their `MarkdownDisplayExtension` keeps embedded images, turns an image from the web into a link which names its server, and lets links lead only to the web, a mail address, or a phone number. The one for mails also turns every link into a `ConfirmedLink`, which has no address in the page and asks before it opens, because fraudsters send links whose text names another place than their address. `READING_MARKDOWN_PIPELINE` leaves all of that as it is; it is for code which reads a text, never for showing one, and `MarkdownPipelineTests` checks both. `PandocExportFilter` applies the same rules to every export through Pandoc.
- **Missing parts of an answer** - MudMarkdown leaves out, without a word, what it does not know. `MarkdownDisplayExtension` turns such parts of a line, e.g., the box of a task or the number of a footnote, into something MudMarkdown shows; `HighlightedMarkdown` renders the blocks missing inside a list or a table; and `Markdown.CreateDisplayBuilder` leaves out the extensions of Markdig for notations which MudMarkdown shows not at all or in red, so that their text stays as it was written. HTML in a text stays text as well, except for the tag of a line break, which models write into the cells of tables: `LineBreakTagExtension` reads it in every pipeline, and `PandocExportFilter` in an export. `MarkdownRenderingTests` render a text for real, so add a case there first when something is missing from an answer.
- **Formulas in a chat** - MudMarkdown sets a formula within a line itself, but knows only a fixed list of commands. MathJax typesets the formulas which `MarkdownRenderPlanner` cuts out of an answer and those within a line which `InlineFormula` hands over. It is a copy of our own in `wwwroot/mathjax/`, in the layout of the folder `es5` of the npm package `mathjax`. To update it or to add an extension, take all files from one version of the package, compare their checksums with the published ones, copy them unchanged, and typeset a few formulas in the app; `ChatMathScriptTests` checks that the files belong together. A command which papers or Wikipedia use although no extension brings it, such as `\bm`, goes into `MATH_JAX_SUBSTITUTES` of `chat-math.js` and into `PandocFormulaRules.SUBSTITUTES` alike, with commands which MathJax and Pandoc know. The formulas come from a model, so `removeForbiddenAttributes` in `chat-math.js` takes addresses, styles, classes, and IDs out of every formula before MathJax writes any HTML. Never take a name off its list, never add the extension `html`, which brings `\href`, `\style`, `\class`, and `\cssId`, nor `action`, and keep `autoload` and `require` switched off.
- **Formulas in an export** - Pandoc knows fewer commands than MathJax. A LaTeX document therefore loads the packages its formulas need, from the table `PandocFormulaRules.LATEX_SUPPORT`; for every other format, `PandocFormulaRules` and `PandocChemistryRules` rewrite such a formula with commands Pandoc knows. When you add an extension to `chat-math.js`, `ChatMathScriptTests` fails until the table has an entry for it: typeset an example with pdfLaTeX and LuaLaTeX, alone and together with all other packages, and look at the Word and OpenDocument files. LibreOffice shows an upside-down question mark for many a sign which Pandoc writes correctly, so open the OpenDocument file there; the tests do not see this. A formula which the rules do not know stays as the model wrote it, never half translated. The rules run after those of `PandocExportFilter`, which turn a formula that reads files or runs code into text; keep this order, and never build a command out of the text of a formula. An export into a Word template has Pandoc convert its formulas through the same rules, see "Word templates". Without Pandoc, as in the pipeline, `PandocExportTests` skips most of its tests, so run them on a computer with Pandoc.
- **Formulas of web pages** - A formula of a page becomes LaTeX only through `WebPageFormulas`, and `MarkdownFormulas` writes it between dollar signs, see "Reading Web Pages" in `documentation/Tools.md`. Never switch on `Preprocess.StandardizeMath()` of ReverseMarkdown for a whole page: it replaces the visible text of any element by an attribute such as `data-formula`, whatever the page writes there. `MathMlConverter` uses it for a single formula, without the attributes and annotations nobody sees. The prompt injection filter of the runtime knows the commands and signs of LaTeX, so teach `runtime/src/prompt_injection/latex.rs` and `formatting.rs` first when formulas shall reach a model in a new notation. No test spans both sides: `WebPageFormulasTests` and `formatting_tests.rs` therefore hold the same example sentences.
- **Images in the window** - `AppContentSecurityMiddleware` lets the window load images only from the app server and embedded ones, on every page. An image from the web, such as the picture of an assistant plugin, is loaded by .NET and embedded as `data:`, as `AssistantWebImages` does. Do not widen the policy for a single feature: it catches what the rules for Markdown miss.
- **JSON in model answers** - Read the JSON part of a model answer with `ModelAnswerJson`, never with a scanner of your own. It skips the prose and code fences around the JSON but checks nothing, so broken JSON reaches the deserializer unchanged and its message can go back to the model.
- **JSON contracts** - The contracts of all JSON which AI Studio reads or writes are generated while compiling. Each kind of options names the `JsonSerializerContext` which knows its types, with `GenerationMode = Metadata`, as its `TypeInfoResolver` and ends with `.AsReadOnly()`; only `VisualBriefingJson.Canonical` leaves that out, see MWAIS0010. A new JSON type goes into the context of the options it is read or written with, and into `JsonTestRoots` in `app/Tests/Serialization/`, whose contract, defaults, and coverage tests then check it. Give JSON types `set` instead of `init`, because the source generator of .NET 10 drops the initializer of an `init` property which the JSON leaves out, and write a record or a `JsonObject` instead of an anonymous type. Never call System.Text.Json without options, nor with `JsonSerializerOptions.Default`, `.Web`, or a `DefaultJsonTypeInfoResolver`: each of them builds the contracts by reflection, whose code a published build may lack. MWAIS0015 refuses them while compiling, `JsonOptionsResolverTests` checks the resolvers of all options of the app, and the trim smoke test of `dotnet run -- verify` builds the contract of every type of their contexts in a trimmed build. Reflection itself stays switched on, because Blazor Server needs it for JSON of its own, see `Trimming.props`.
- **Chats from newer versions** - A chat should also open in versions older than the one which stored it: when a release has a serious bug, users go back to the version before it until the bug is fixed, and an import may bring chats from a computer with a newer version. No update can teach a released version anything afterward. An enumeration which a chat stores therefore has a value for unknown names in `ChatEnumConverterFactory`, for one which protects data the strictest; `ChatEnumConverterFactoryTests` fails until a new enumeration has one. Never add a level above the strictest one without thinking of the versions in use, which fall back to the level below. Storing a chat replaces an unknown name by that value, so where the data next to it is worth nothing without the name, store it as a text and derive the enumeration, as `ChatChartSpec.TypeName` and `ContentPresentation.Kind` do. An existing property never changes the shape of its JSON, e.g., from a text to an object: put what is new into a new property. A new kind of `IContent` keeps the whole chat from loading in older versions, which then tell the user so and leave its file alone; a new kind of `FileAttachment` becomes a plain file there, and an unknown data source of `AISelectedDataSources` is left out. `UnknownTypesOfAChatTests` asks for a decision about every further type with derived types.
- **Unknown values in the settings** - The settings file may hold a value which only a newer version knows, and a configuration plugin a mistyped one. `UnknownSettingsValues` says what such a value counts as: for an enumeration which protects data the strictest one, since AI Studio stores it in place of the unknown name, and a looser one would last. In the settings file, every other enumeration counts as its member with the value 0; in a configuration plugin, such a setting is ignored. The log names the value in both cases. `UnknownSettingsValuesTests` fails until a new enumeration has a value there or stands in its list `PROTECT_NOTHING`. Never add a level above the strictest one without thinking of the versions in use, as for chats. Where a property means something else by an enumeration, such as the confidence a provider has instead of the one it needs, a converter of its own reads it, as `CustomConfidenceSchemeConverter` does. A level which is stored as a text, such as those of single tools, counts as the strictest one as well when nobody knows it. Read names with `TryParseName` of `EnumNames`, never with `Enum.TryParse`, which takes numbers and lists of names for values.
- **Long menus** - MudBlazor keeps a `MudSelect` inside the window by itself, but never a `MudMenu`: a menu taller than the window runs past its edge, and its lower entries cannot be reached. Give every `MudMenu` whose entries come from data, such as the assistants or the profiles, `MaxHeight="@MenuDefaults.MAX_HEIGHT"`, so that it scrolls.
- **Growing popovers** - Since version 9, MudBlazor places an open popover again whenever its content changes size. Content which unfolds later, such as a `MudCollapse` or an `ExpansionPanel` inside a `MudPopover`, therefore stays inside the window and needs no code of its own.
- **Validated text fields** - Without `Immediate` or a `DebounceInterval`, a `MudTextField` passes its text on only when the user leaves it, so an issue stays visible while the user types the text which resolves it. Give every `MudTextField` with a `Validation` which takes typing `DebounceInterval="@TextFieldDefaults.VALIDATION_DEBOUNCE_MILLISECONDS"` and bind its `Value`, not its `Text`: bound by its text, the field also delays the texts its parent sets, e.g., by a reset, and checks them although nobody touched it. `Immediate="@true"` works as well, but renders the parent with every keystroke. A read-only field, whose text only its parent sets, such as the path in `SelectFile`, binds its `Value` as well: bound by its text, it checks the empty text before the user chose anything. `ValidatedTextFieldTests` checks this rule.
- **Encryption** - Initialized before Rust service is marked ready
- **Access to the app server** - Only the app window gets into the Blazor server. `AppAccessMiddleware` runs first in `Program.cs`, right after the host filter, and refuses every request without the session cookie of the window or with an origin other than the app's own. Add no exception for any path, not even for static files: `AppAccessPipelineTests` checks the order in `Program.cs`. Since nothing but the window holds the cookie, the app never sends a request to its own server: read files below `wwwroot/` through `WebRootFiles`. The system browser gets no cookie either, so never open a URL of the app server there; offer a save dialog through `RustService` instead, as the ERI Server assistant does for its specification. `runtime/AGENTS.md` describes the runtime side.
- **Debug environment** - Reads `startup.env` file with IPC credentials
- **Boot link** - Once the .NET server is ready, a development build writes `dev-boot-link.txt` into the repository root. Opening that link hands another browser the session cookie. Open it only when the developer asks for it: the development build shows the data of the installed app.
- **Static files and the browser cache** - When the developer starts the app from Rider, the embedded browser of Tauri keeps the static files under `wwwroot/`, such as `app.css` or a script, in its cache. The app then still shows the old file, and a change seems not to work. Whenever you changed such a file, tell the developer to clear that cache through the developer tools of the embedded browser before testing, and only the cache: the website data hold the session cookie, and without it the window shows "This window cannot access AI Studio. Please restart AI Studio." until the .NET server starts again. Users of a release are not affected.
- **Production environment** - Runtime launches .NET sidecar with environment variables

## Tests

An assembly-wide `[SetUpFixture]` in `app/Tests/TestHost.cs` fills the static application state that
the app itself only fills while starting up, `Program.LOGGER_FACTORY` above all. Types that
initialize a static logger from it — `Settings.Provider` among them — otherwise die in their type
initializer before the first assertion. Prefer writing new code so that it does not reach for such
statics at all.

## Localization

The app's texts are localized in two steps, and the developer always does the first one.

1. The developer starts the app, which runs the I18N collector, and runs the localization assistant
   in the app for German and US English. Agents never write these initial translations themselves:
   they neither add nor regenerate entries in `app/MindWork AI Studio/Assistants/I18N/allTexts.lua`,
   `app/MindWork AI Studio/Plugins/languages/en-us-97dfb1ba-50c4-4440-8dfa-6575daf543c8/plugin.lua`,
   or `app/MindWork AI Studio/Plugins/languages/de-de-43065dbc-78d0-45b7-92be-f14c2926e2dc/plugin.lua`.
   When new or changed texts are waiting for translation, remind the developer to start the app and
   run the localization.
2. Afterward, agents always review the German translation. Compare the new and changed values of the
   de-de `plugin.lua` with `main`, check them against the wording already established there, and
   correct or improve them directly in that file. `allTexts.lua` and the en-us `plugin.lua` stay as
   the assistant wrote them.

**Moving a `TB()` text into another class gives it a new I18N key**, so its translation is made anew during
the next localization run.

**A text with several lines**, such as a notice in Markdown, is one raw string literal right after the
parenthesis: `TB("""`, the indented lines of the text, and `""")` on a line of its own. The collector reads
every literal as the compiler does, with its escape sequences and without the indentation of a raw literal,
and the translations keep the line breaks. A text which is not one literal, such as an interpolated string
or a concatenation, gets no translation; the collector warns about it.

**A text which addresses the reader**, with "you" or by asking them to do something in a sentence, uses `TA()`
instead of `T()` or `TB()`, and so does a label with "your", such as "Your name"; other labels, buttons, titles,
and examples stay with those. A thank-you on the supporters page addresses the supporter, not the reader, and
stays with `T()`. `AddressedTextsTests` checks the rule: a text with "you", or one whose German translation says
"Sie" inside a sentence, needs `TA()`. A static class gets a `TA()` of its own next to its `TB()`:
`private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(X).Namespace, nameof(X));`, in a
component, which inherits `TA()`, as `private new static string TA(...)`. A base class whose texts the collector
files under its own name, such as `AssistantBase`, uses
`private new string TA(string fallbackEN) => this.TA(fallbackEN, typeof(X).Namespace, nameof(X));`.
The collector files such a text under two keys: the usual one, translated with the formal address, such as "Sie"
in German, and the same key ending in `::INFORMAL`, translated with the informal address, such as "du". The
localization assistant writes the informal variant from the formal translation and changes only the form of
address, in German with "du" and "dein" in lowercase; whoever corrects a formal translation in the review
corrects its informal variant alike. In US English, it gives every informal variant the words of the formal text
of the plugin, so that English offers no choice; the test checks that as well. Which one the app shows follows `I18N.I.AddressForm`; when the language in use lacks the informal variant, it shows the
formal one. The option "Form of address" of the app settings decides, `DataApp.AddressForm`, see `Program.cs`;
the settings show it only in a language with both forms. A change sends `Event.ADDRESS_FORM_CHANGED`, which
every component handles by rendering again.

## Plugin System

**Location:** `app/MindWork AI Studio/Plugins/`

Plugins are written in Lua and provide:
- **Language plugins** - I18N translations (e.g., German language pack)
- **Configuration plugins** - Enterprise IT configurations for centrally managed providers, settings
- **Assistant plugins** - custom assistants and direct-chat launchers, subject to approval or a local security audit
- **Model plugins** - what an organization's own models can do, see `documentation/Models.md`

**Example configuration plugin:** `app/MindWork AI Studio/Plugins/configuration/plugin.lua`

**Area guide:** `app/MindWork AI Studio/Tools/PluginSystem/AGENTS.md`, with the three kinds of values a
configuration plugin provides and how to add each of them.

## Tool Calling System

**Documentation:** `documentation/Tools.md`

Selections, `DataTools.DisabledToolIds`, `DataTools.UserDisabledToolIds`, and the minimum provider confidence name tool collections; a tool outside a declared collection forms one under its own ID, and the ID of a tool inside one stands for its whole collection. Normalize a selection with `ToolRegistry.NormalizeSelection`, and expand it into tools with `ToolRegistry.ExpandSelection` only where the view of the model counts.

Build a list of tools for a component with `ToolRegistry.GetCatalogAsync(Components)`, never from the definitions: it leaves out the tools the user switched off. Whether a tool may be used at all is answered by `ToolRegistry.IsToolActive`, which checks what the organization and what the user switched off. A field which lets somebody change a stored selection shows it through `ToolRegistry.LeaveOutSwitchedOffByUser` and stores the change through `ToolRegistry.KeepSwitchedOffByUser`, so a tool switched off only hides and comes back when switched on again. See "Switched-Off Tools" in `documentation/Tools.md`.

Code which decides something on behalf of a request — whether the classic RAG process steps back, say — asks `ToolRegistry.GetOfferBlockReasonAsync` or `ToolRegistry.GetEffectiveRetrievalModeAsync` with the provider settings of the request (`IProvider.CreateSettingsProvider`), never a check of its own: two answers which drift apart leave a chat searching nothing or twice.

**Area guide:** `app/MindWork AI Studio/Tools/ToolCallingSystem/AGENTS.md`, with how to add, change, or
remove a tool and the rules every tool implementation follows.

**Mathematics.** Code which computes with AngouriMath runs inside `MathComputationService.ComputeAsync` and reads expressions with `MathExpressionReader`, never by calling `MathS` or `Entity` on a thread of its own: the service gives it the stack deep expressions need, the time budget, and the settings the tools rely on, such as explicit parsing. Check exact values and expansions with `MathGuards` first, since AngouriMath ignores the cancellation there. Ask whether two expressions are equal only through `IdentityProver`, never `MathS.AreEqual` directly: AngouriMath knows no polynomial identity, refutes true equalities over the complex numbers, and ignores the cancellation there, too. Make one prover for each call of a tool, since its limits hold for all proofs together, and never confirm a result by simplifying it: that would ask the rules which gave it. Evaluate a value numerically with `NumericEvaluator.EvaluateAt`, not with `EvalNumerical`: by default, AngouriMath downcasts and takes tiny values, such as those of physical constants, for 0 at the precision it reads them with. `EvaluateAt` may leave rounding as the real or the imaginary part of a number, so take a value from `NumericEvaluator.Evaluate` when it is shown or when it matters whether it is real. AngouriMath also takes tiny values for 0 while it simplifies, so take a simplified value for exact only when `NumericEvaluator.IsExactArithmetic` says so, and ask `NumericEvaluator.SignOf` whether a number is 0, such as a divisor. Bound the work by the size of the expressions, see `ExpressionSize` and `MathLimits`, never by the time, so that every computer gives the same answer, and refuse what is too large before computing it. Read the entries of vectors and matrices with `EntryReader`, ask `RealEntryTest` whether they are real, and compute with them through `VectorAlgebra`, `MatrixAlgebra`, `EigenAlgebra`, and `LinearSystemAlgebra`. Never use the operations AngouriMath has for matrices: they take tiny pivots for 0, name no condition, and may neither end nor stop. The exact arithmetic in `Tools/Mathematics/ExactMatrices/` replaces them; there, `ExactZeroTest` decides whether a value is 0, since `SignOf` sees only the real part of a number. Matrices beyond its limits, and operations without an exact form, go to the runtime through `NumericalLinearAlgebra`: never wait for the runtime inside `ComputeAsync`, which would keep every other calculation waiting, write each number with `NumericalDecimals`, which shows no digit that is not certain, and never let an exact computation take decimals from a stored result. Solve several equations together only through `EquationSystemSolver`, never `MathS.SolveSystem`, which loses solutions without a word. `Solve` of AngouriMath does so as well once the variable stands in a function, as in `sin(1/x) = 0`, so ask `SingleEquationSolver` first; it also takes the polynomials for which AngouriMath finds no closed form. Take the decimals of the roots of a polynomial only from `PolynomialRootFinder`, through the `Roots` of the `MatrixWorkspace`: it proves every digit and that no root is missing, which no formula and no iteration does by itself. Set the precision of AngouriMath only with an object from `PrecisionContexts`, since it computes its constants anew for any other one. A result too long for the context of the model goes into the store of its chat, in `Tools/CalculationResults/`, and the model gets rounded values and an ID, such as `r1`: a tool stores it through `ToolExecutionContext.CalculationResults`, finds and reads the result behind an ID only through `StoredResultArguments`, and builds a path only from an ID which `CalculationResultId` accepts. Such a file may come from a chat which somebody imported, so every text of it which is more than a number passes `StoredResultTexts` before a model reads it. Never name AngouriMath or another library in a text the model reads, such as a refusal or an issue; write "the tool" instead. A formula which a tool shows or computes with stands once, in the formula book in `Tools/Mathematics/Formulas/`: read it with `FormulaExpression`, never spell it out a second time, and open the page before you name it as a source. See "Mathematics", "Numerical Linear Algebra", "Stored Results", and "Formula Book" in `documentation/Tools.md`.

## Model Capabilities

**Documentation:** `documentation/Models.md`

What a model can do is answered in `app/MindWork AI Studio/Models/`, through `provider.GetModelProfile()`. Never ask `ModelRegistry` directly from a component: the extension method is what adds the expert settings and what a provider's model list reported, and the registry alone answers neither.

**Read everything a model list states.** Many providers state more than a name in their list of models, such as the context window (`max_model_len`, `max_input_tokens`, `context_length`, `context_window`), a name to show, or what a model is for (`mode`). The shared OpenAI record `Provider.Model` keeps only the ID and the display name, so a provider which reads its list with `OpenAI.ModelsResponse` silently drops the rest: the list still loads, and nobody ever sees the window. Whenever you add a provider or change how one loads its models, look at a live answer of its route, not only at its documentation, and read the list with a record of its own, as `HetznerModel` or `LiteLLMModel` do. Report the windows of the whole, unfiltered list through `listingFactory` of `LoadModelsResponse`, or `ListedModels.Shared.Report` on a path of your own, since a report replaces everything the instance said before, and add the provider to `LLMProviders.StatesContextWindows`, so that the app loads its list in the background once somebody selects the provider and its window is still unknown. Add the response to `ProviderJsonContext` and `JsonTestRoots`, and a shortened real answer to `ModelListMetadataTests`.

**Area guide:** `app/MindWork AI Studio/Models/AGENTS.md`, with how to add, change, or remove model
knowledge.

## RAG (Retrieval-Augmented Generation)

RAG is available as a beta preview feature. Architecture:
- **External Retrieval Interface (ERI)** - Contract for integrating external data sources
- **Data Sources** - Local files and external data via ERI servers
- **Two ways to search** - By default, the chat model searches the data sources itself through the tool `semantic_search`, whenever a question calls for it. The classic process (`AISrcSelWithRetCtxVal`) searches them with every message instead, when the user chose so per chat (`DataSourceOptions.RetrievalMode`) or whenever the tool cannot be offered. `ToolRegistry.GetEffectiveRetrievalModeAsync` decides between the two; pass its answer to `DataSourceService`, because the AI operations of the classic process only count as providers that see the data when they actually run. Both ways decide where a chat may still send data once their passages reached it through `DataSourceRequirements.Of`, never with a check of their own: a way which demands less leaves the other one open. See "Searching Data Sources" in `documentation/Tools.md`.
- **AI operations** - select data sources and validate retrieval quality, in the classic process only; see `AIOperations/AGENTS.md`
- **Embedding providers** - Support for various embedding models
- **Vector database** - Qdrant Edge, embedded in the Rust runtime; see "Databases" below
- **Index database** - SQLite, holding the file fingerprints and the chunk texts for full-text search; see "Databases" below
- **File processing** - Extracts text from PDF, DOCX, XLSX via Rust runtime

### Indexed data sources

Everything AI Studio embeds itself runs through one pipeline in `app/MindWork AI Studio/Tools/Services/Indexing/`,
driven by `DataSourceEmbeddingService`, which queues the runs, prepares each one and owns the statuses. A new
kind of data source plugs into this pipeline instead of building its own.

**Every content path goes through the prompt injection filter.** Files pass the sanitizer of the runtime while
their text is extracted; a new kind of data source needs its own pass through `PromptInjectionGuardService`.
Both report with the scope of the run, `IndexedRunContext.PromptInjectionScope`, so the user hears about a run
once, when it is over, and a message sent meanwhile does not wait for it.

**Area guide:** `app/MindWork AI Studio/Tools/Services/Indexing/AGENTS.md`, with the parts of the
pipeline, how to add a kind of data source, and the rules which are easy to break.

## Databases

`DatabaseClientProvider` is the only way to a client. It caches one per role and guards each role
with its own semaphore, so never construct a client yourself.

**Sending and answering never wait for the provenance store without a limit.** A database which does not
open must not keep a chat from going on. So everything a message or its answer waits for, components included,
gets the store through `DatabaseClientProvider.TryGetProvenanceStoreAsync`, which waits ten seconds at most and
then returns null, and carries on without it. Code which the services do not create, such as a message, asks
`ChatProvenance.GetStoreAsync`, which ends up there. Only work in the background and code which shows what the
store holds, such as `SourcePassageView`, may wait for it with `GetProvenanceStoreAsync`.

**Counts in the UI go through `long.CompactCount()` / `int.CompactCount()`** (`Tools/LongExtensions.cs`),
which shortens anything above 999 to `1.46k` or `4.51M` and formats it with the culture of the
active language plugin. Storage sizes are the exception: they keep using the byte formatters.

**Area guide:** `app/MindWork AI Studio/Tools/Databases/AGENTS.md`, with both stores and what to keep in
mind when working on them, EF Core migrations included.

## Slide Assistant and PowerPoint

The Slide Assistant plans slides for the layouts of a PowerPoint template and writes the
presentation with the Open XML SDK (`DocumentFormat.OpenXml`), in `app/MindWork AI Studio/Tools/PowerPoint/`.

**Area guide:** `app/MindWork AI Studio/Tools/PowerPoint/AGENTS.md`, with how a presentation comes about
and the rules which are easy to break.

## Word templates

An answer exported into a Word template is written with the Open XML SDK as well, in
`app/MindWork AI Studio/Tools/Word/`; without a template, Pandoc writes it. Into a template, Pandoc only converts
the formulas; without Pandoc, they stay LaTeX, and the user hears so. Both kinds of Office documents
come about along a `PackageSkeleton` of their template, in a `StagedDocument` which `TargetFile` streams into the
file the user chose, all from `app/MindWork AI Studio/Tools/OpenXml/`.

Word and PowerPoint templates are document templates (`Settings/DocumentTemplate.cs`), which users keep in the
app settings: the export menus of documents list the Word templates, the Slide Assistant the PowerPoint
ones. Every export menu which offers the document formats, such as that of a chat answer or of a result of
the BeyondFacts Lab, takes them from `DocumentFormatMenuItems`, so that each one lists the templates. Which templates of a kind a place offers, and how it shows them, comes from `DocumentTemplateExtensions`;
a selection of them is `DocumentTemplateSelection`. A setting or an assistant keeps the ID of the chosen document
template, never the path of its file, and finds the template with `FindServing`. A new kind of template joins
`FileTypes.DOCUMENT_TEMPLATE` once something uses it.

An AI task fills a Word template during an export, and it sends the content to a model. So an export tells where its
content comes from, as a `DocumentExportSource` with the restrictions of its chat or assistant and the provider selected
there right now, e.g., through `ExportSourceFunc` of `ContentBlockComponent`. A host which cannot tell passes none; the export
then sends the content nowhere and writes it as without the AI task: into the placeholder of the content of a prepared
template, or else in place of the sample text.

**Area guide:** `app/MindWork AI Studio/Tools/Word/AGENTS.md`, with how a document comes about and the
rules which are easy to break.

## Document Segments

An assistant which works on a whole document, such as the Translation assistant with "Translate document",
lets a model work on its text segment by segment and writes a new document of the same type, in which
everything but the text stays as it was. The formats and the work with the model live in
`app/MindWork AI Studio/Tools/DocumentSegments/`.

An assistant which works on a document as well as on a text derives from `DocumentAssistantBase` in
`app/MindWork AI Studio/Assistants/`, as the Translation assistant does. The base asks at the start what to work
on, switches between both, runs the document through the segments, and offers to save the new document. When the
model changed nothing, it offers none and tells the user why instead (`SegmentResults.Outcome`). The
assistant brings only its prompts, the texts which name what it does, and its fields for a text.

- **Overrides call the base.** `ResetForm`, `CaptureCustomAssistantSessionState`, and
  `RestoreCustomAssistantSessionState` of such an assistant call the base, which keeps the mode and the document.
  A draft brings back the document but not the mode, so the assistant starts as its settings say whenever the user
  comes back; a run brings its mode along.
  A text sent to it goes into `ApplyTextLaunchPayloadToText`, after the base switched to the text, and buttons
  below the result of a text, such as "Send to", into `TextFooterButtons`: a document gets none.
- **The form places two components of the base.** Until the user chose, it shows only `AssistantModeChoice` with
  `ModeOptions` and `ChooseMode`; for a document, `SelectDocument` bound to `DocumentPath`. The switch next to the
  settings and the summary of a document come from `DocumentAssistantBase.razor`, one component each.
- **Texts of the base use `TB()`, or `TA()` when they address the reader.** `T()` takes the key from the type at
  runtime, which is the derived assistant, while the I18N collector files the text under the base. The base
  therefore declares its own `TA()`, as `AssistantBase` does.

**Area guide:** `app/MindWork AI Studio/Tools/DocumentSegments/AGENTS.md`, with how such a document comes
about and the rules which are easy to break.

## Enterprise IT Support

AI Studio supports centralized configuration for enterprise environments:
- **Registry (Windows)**, **policy files**, or **environment variables** (all platforms) specify configuration server URL and ID
- Configuration downloaded as ZIP containing Lua plugin
- Checks for updates every ~16 minutes via ETag
- Allows IT departments to pre-configure providers, settings, and chat templates

**Documentation:** the Enterprise IT section of the wiki, https://github.com/MindWorkAI/AI-Studio/wiki/Enterprise-IT;
see "Wiki" in the root `AGENTS.md`.

**Every setting of an assistant is manageable from the start.** Organizations preset or lock the assistants
for their users, so a new assistant, and every new setting of an existing one, registers each setting with
`ManagedConfiguration.Register`, reads it in `PluginConfiguration`, shows its lock in the settings dialog
(`IsLocked`), and documents it in `Plugins/configuration/plugin.lua`. Its data class takes the
managed-configuration selector, as `DataTranslation` does. A value which records what happened rather than
preselecting anything, such as the bias history, stays unmanaged; say why in its remarks. An assistant with
a tool selection keeps it in its own settings: its data class implements `IToolPreselection`, or
`IOptionalToolSelection` when users may hide the selection, with the default of `ShowToolSelection` deciding
whether it shows out of the box, and `ComponentsExtensions.GetToolSelection` maps the assistant to them. Its
settings dialog places `ToolDefaultsConfiguration` and passes it the locks of both settings.

## Provider Confidence System

Multi-level confidence scheme allows users to control which providers see which data:
- Confidence levels: e.g. `NONE`, `LOW`, `MEDIUM`, `HIGH`, and some more granular levels
- Each assistant/feature can require a minimum confidence level
- Users assign confidence levels to providers based on trust

**Implementation:** `app/MindWork AI Studio/Provider/Confidence.cs`
