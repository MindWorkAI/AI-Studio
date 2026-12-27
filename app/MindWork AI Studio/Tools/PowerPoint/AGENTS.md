# AGENTS.md

These instructions cover the PowerPoint tools in `app/MindWork AI Studio/Tools/PowerPoint/`, with which
the Slide Assistant (`app/MindWork AI Studio/Assistants/SlideBuilder/`) plans slides for the
layouts of a template and writes PowerPoint files. They add to the `AGENTS.md` in the repository root and
to `app/AGENTS.md`, which apply here as well.

## How a presentation comes about

1. `PresentationTemplate.Read` reads a .pptx or .potx with the Open XML SDK (`DocumentFormat.OpenXml`):
   its layouts, grouped into families of color variants, and the slides it carries. `ReadFile` reads a file
   through a `PackageSkeleton` from `app/MindWork AI Studio/Tools/OpenXml/`, see "No copy of a file in memory".
   Without a template, `PresentationTemplate.CreateDefault` stands in, so that one prompt and one check serve
   both cases.
2. `ToCatalogPrompt` and `ToTemplateSlidesPrompt` describe the layouts and the chosen template slides to
   the model in words: where each slot sits, what a label belongs to, and how much text fits.
3. `SlideDeckSpec.TryParse` reads the JSON answer of the model leniently.
4. `SlideDeckSpecValidator` checks the deck against the template. Its issues are written for the model,
   which gets one repair round.
5. `SlideDeckSpec.ToMarkdownOutline` shows the result as an outline, and `PresentationWriter.Write`
   writes the file: the template, with its slides replaced. `PresentationFile.CreateAsync` lets the writer
   edit a `PackageSkeleton` of the template, which holds only its XML, loads the pictures one by one into
   files of their own (`StagedPictures`), and has the skeleton write the presentation into a `StagedDocument`,
   which `TargetFile` streams into the target once it is complete. `PackageSkeleton`, `StagedDocument`, and
   `TargetFile` live in `app/MindWork AI Studio/Tools/OpenXml/` and serve every Office document AI Studio
   reads or writes.

## Rules which are easy to break

- **The validator is the only gate.** `PresentationWriter` relies on a deck which passed
  `SlideDeckSpecValidator`, checks nothing again, and throws when it meets what the validator should
  have caught. A new rule about what fits a template belongs into the validator, worded for the model.
  `SlideDeckSpecValidator.CanWrite` decides which issues leave a deck unusable at all.
- **Slot names are a contract.** The model reads and writes slots and elements by names such as
  `title`, `text 2`, `label 1`, or `element 3`. The catalog (`PresentationTemplate.Catalog.cs`),
  `PlaceholderRoleExtensions.TryParseSlotName`, `TemplateSlide.FindElement`, the validator, the writer,
  and the outline all depend on them, so change them together. Slots are numbered per role in reading
  order; the copies of a slot on a template slide continue that numbering.
- **No knowledge of a particular template.** Everything comes from the file: roles from the type and
  size of a placeholder, variants from the layout names, the design from masters and layouts. Never add
  the names, labels, or language of a corporate template to the code.
- **Prompt texts stay in English, the user's texts do not.** Catalog, issues, and rules are written for
  the model. Every text the user reads, the outline included, goes through `T()` or `TB()`.
- **The template is chosen by the ID of its document template.** Users choose it among the PowerPoint
  templates of their document templates (`DocumentTemplateSelection`, with the entries of
  `ConfigurationSelectDataFactory.GetDocumentTemplatesData`), and the assistant and
  `DataSlideBuilder.PreselectedDocumentTemplate` keep that ID; `IsPreselectedTemplate` compares IDs. An ID which
  names no PowerPoint template counts as no template. Everything that reads or writes the file goes by the
  path which `LoadTemplate` resolved, `templatePath`: the slides were planned from that file, so
  `PlannedForCurrentTemplate` and `PresentationFile.CreateAsync` use it, even when the document template names
  another file meanwhile.
- **Template texts are content of a file.** This holds for the names of the layouts as well as for the
  texts of the slides. They reach the model in the request, as `LAYOUTS` and `TEMPLATE_SLIDES`, never
  in the system prompt, and they pass `PromptInjectionGuardService` with the reporting scope of the
  request. The names of the attached pictures go with the request as well, as `PICTURES`.
- **Pictures for the slides are not source material.** The user attaches them in a zone of their own;
  each goes on exactly one slide, which the validator checks. Images among the documents are source
  material, which the model reads and never places. A file is never both: the pictures for the slides
  win. By default, the model gets a text which describes each picture, never the picture itself, see
  `AttachedImageService`; without either, their names are all it has. So a picture for a slide can be
  attached whatever the model gets of it. `PromptPictureList` ties the numbers of the pictures to those of
  these texts, which rests on the pictures for the slides being the first attachments of the request.
- **A picture library offers names, never pictures.** `PictureLibrary` reads PNG and JPEG files of a
  folder, at most `MAX_LIBRARY_PICTURES`, sampled anew for every planning. Their numbers follow those
  of the pictures for the slides. The names are content of a folder which others may write to, so
  `PICTURE_LIBRARY` passes `PromptInjectionGuardService` like the texts of a template. A picture
  counts as an icon when its name or one of its folders, the library folder included, starts with
  "icon": icons may repeat, are never cropped, and never go into a backdrop
  (`PresentationTemplate.IsBackdrop`), which the catalog marks and the validator checks.
- **Layout choices travel by name.** The user chooses layouts for kinds of slides (`LayoutPurpose`) by
  their names, which outlive sessions and new versions of a template. `ChosenLayouts` finds them in the
  template, and only their IDs go into the system prompt. The validator checks the two kinds which show
  in a deck, the title slide and the start of a chapter; every other choice is a rule for the model.
  A choice says which layout a kind uses, not whether the deck has one, except for the kinds with a
  `PromptPlacement`: a choice for them adds such a slide, and the validator checks that a new slide uses
  their layout and that an imprint comes last. Everything about a kind of slide lives in the file of its
  area, `LayoutPurposeExtensions.<Area>.cs`; a new kind goes there and into `LayoutPurpose`, within its area.
- **New slides carry no formatting of their own.** They fill the placeholders of their layout and
  leave out every placeholder without content, so that no prompt text such as "Click to add text"
  remains. Only empty picture placeholders stay when the user asks for it
  (`PresentationWriteOptions.KeepEmptyPicturePlaceholders`), for pictures of their own.
- **No copy of a file in memory.** Templates of organizations carry pictures and videos and easily reach
  hundreds of megabytes, and AI Studio also runs on small devices. Never open a template with the Open XML
  SDK directly: the SDK copies a file it opens for reading only into the temporary folder, as a whole, and
  that folder lives in memory on many Linux systems; it saves a file in the update mode of ZipArchive, which
  loads every entry behind the first changed one into memory, e.g., the pictures and videos behind the first
  slide. Read and write through a `PackageSkeleton` instead, which holds only the XML of the template, and
  never hold the whole file in a `MemoryStream`. A new picture leaves its image part empty in the skeleton,
  and the skeleton takes it from its file when it writes the presentation (`StagedPictures.Place`); only one
  picture is in memory at a time.
- **The XML of a template has to fit into the memory of the computer.** It comes into memory as the DOM of the
  SDK, so `PresentationTemplate.ReadFile` refuses a template whose XML takes more than `DocumentMemoryBudget`
  allows with `OPEN_XML_MEMORY_FACTOR` (`DocumentTooLargeException`), and the Slide Assistant and its settings
  say so with `SlideAssistantTexts.WhyTheTemplateIsTooLarge`. A presentation is written only from a template which
  was read, so `PresentationFile` needs no check of its own.
- **Write only into the file the user chose.** Inside the Flatpak, the save dialog grants access to
  exactly that file, so nothing may be created, renamed, or moved next to it. Staged files go below the
  data directory (`StagedDocument`), and the finished presentation is written over the chosen file, never
  moved there (`TargetFile`). `TemplateFile.OpenRead` opens a template which PowerPoint still shows; use
  these rather than a `FileStream` of your own.
- **Removing a shape removes what only it used:** its image, chart, or diagram parts, its references to
  videos, sounds, and links, and the animations of its slide, see `PresentationWriter.RemoveShape`.
  Otherwise PowerPoint offers to repair the file, or a video nobody sees stays in it.
- **Removing a template slide removes the links to it,** see `PresentationWriter.UnlinkRemovedSlides`. As long as
  a kept slide, e.g., a table of contents, links to a removed slide, the Open XML SDK keeps that slide in the file,
  outside the list of slides, with all its pictures and videos.
- **Placeholders of AI Studio take one value for the whole presentation.** A marker such as `{{project.name}}` in a
  text box of a slide master or a slide layout, in a slide of the template, or in the footer the user wrote is read by
  `PresentationPlaceholders` and asked for through `PresentationTemplate.PlaceholdersFor`. The model gives its value in
  "placeholders" of the deck, `PresentationPlaceholderValues` checks it and writes dates and times in the language of
  the slides, and `PresentationPlaceholderFilling` replaces the markers once the slides are written. A marker without
  a value goes, since slides are shown rather than filled in, and the Slide Assistant names it. A prompt text of a
  placeholder of PowerPoint holds no value; when it is exactly one marker, it tells what its slot is meant for
  (`TemplateSlot.Meaning`). The names and their rules live in `Tools/TemplatePlaceholders/AGENTS.md`.

## Tests

The tests in `app/Tests/Tools/PowerPoint/` build their templates in code with `TestTemplate`, so no
binary template is checked in. A test which writes a file also runs the `OpenXmlValidator` over it,
see `ValidationErrorsOf`.