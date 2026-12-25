# AGENTS.md

These instructions cover the Word tools in `app/MindWork AI Studio/Tools/Word/`, with which AI Studio
exports an answer into a Word template of the user. They add to the `AGENTS.md` in the repository root and
to `app/AGENTS.md`, which apply here as well. Without a template, Pandoc writes the document instead; that
path does not run through here. With one, Pandoc only converts the formulas, when it is there. Users choose
the template in an export menu for documents, such as that of a chat answer or of a result of the BeyondFacts
Lab, among the Word templates of their document templates; `DocumentFormatMenuItems` builds that part of every
such menu. The Batch Processing Assistant writes its Word
result files into a template as well, which users choose in its form.

## How a document comes about

`DocumentWriter` in `app/MindWork AI Studio/Tools/DocumentWriting/` is the way in: the export of an answer,
the Batch Processing Assistant, and the tool `create_document` write through it, so that the same text gives the
same document everywhere. It asks and tells the user nothing. What came out, e.g., that the AI did not fill the
template or that the formulas stay LaTeX, is part of its result (`DocumentWriteResult`), and whoever asked for the
document tells the user or the model; `DocumentExport` holds the texts for the user, `CreatedDocumentIssues` those
for the model. Who works out what goes where in the template is up to the caller as well
(`DocumentWriteTemplate.PrepareFillingAsync`).

1. `WordFormulaConverter.ConvertAsync` has Pandoc turn the formulas of the content (`WordContent.FormulasOf`) into
   Word formulas, all in one call. `DocumentWriter` does so first and passes the `WordFormulas` along; without
   Pandoc, there are none.
2. `WordDocumentFile.CreateAsync` writes a `PackageSkeleton` of the template, which holds only its XML, lets
   the writer edit it, and has the skeleton write the document into a `StagedDocument`, with the pictures of
   the template streamed through. `TargetFile` streams the document into the target once it is complete. All
   three live in `app/MindWork AI Studio/Tools/OpenXml/` and serve every Office document AI Studio reads or writes.
3. `WordDocumentWriter.Write` opens the skeleton with the Open XML SDK (`DocumentFormat.OpenXml`), turns a
   template (.dotx) into a document, and replaces the body: everything goes but a cover page with what
   follows it up to the text, and the properties of the last section, together with whatever only the
   body used. Before, `WordTemplatePages.Prepare` reads what the pages keep and prepares a cover page
   with what follows it, and `WordSections` hands the last section the layout of the main section and
   what the document keeps of the sections before it. Afterward, `WordFooterClearance` keeps the text
   clear of the shapes of the footers, and `WordPackageCleanup` removes what only the old body used.
4. `MarkdownWordConverter` reads the Markdown with Markdig, through `Markdown.SAFE_MARKDOWN_PIPELINE`,
   once, and turns its blocks into paragraphs and tables: `MarkdownWordInlines` converts what a block
   holds within its lines, such as bold text and links, `MarkdownWordLists` the lists, and
   `MarkdownWordTables` the tables. `WordStyles` finds the styles they use in the template, and
   `WordNumbering` adds the numbering of the lists.

Some things Markdown knows have no counterpart which a template could style: a picture is replaced by its
description, and the footnotes follow the text as a list, with their numbers raised, rather than going to the
foot of the page.

## Rules which are easy to break

- **No knowledge of a particular template.** Everything comes from the file. Never add the names,
  styles, or language of a corporate template to the code.
- **Styles are found by name, never by ID.** Word stores the built-in styles under their English name,
  e.g., "heading 1", in every language, while the ID follows the language of the Word which saved the
  file: a German Word stores the first heading as "berschrift1". `WordStyles` looks up the name and adds
  a plain definition when the template lacks a style; a heading level it lacks looks like the nearest
  one above it which the template defines, and is numbered as many levels deeper when the template
  numbers that one, e.g., 1.1 below chapter 1.
- **The top heading level of the answer becomes the first one of the template.** Models start with
  `##`, and templates often style or number their chapters from the first level on. The levels are
  read from the answer alone (`MarkdownWordConverter.HeadingLevelsOf`), because the sources AI Studio
  adds below it always start with `#`.
- **A heading shows one number.** Models like to number their headings, e.g., `## 1. Introduction`, and many
  templates number their chapters through the heading styles. When the style of a heading shows a number, also
  through the styles it is based on (`WordStyles.ShownNumberingOf`, `WordNumbering.ShowsNumber`), the heading
  leaves the number of the answer out (`WordHeadingNumbers`). That holds only when the answer numbers its headings
  as a whole (`WordHeadingLevels.HeadingsCarryNumbers`), so that a heading which starts with a date, e.g.,
  "10. June", keeps it.
- **A title box of the template takes the heading the answer starts with.** A text box on the first
  page with a paragraph in the style "Title", found by its name, is the title box (`WordShapes.TitleBoxOf`).
  Its first title paragraph takes the text of that heading, with the look of its first run, e.g.,
  white letters; further title paragraphs go, and subtitles stay empty. The heading goes from the
  text then, and the top level of the headings after it becomes the first one of the template
  (`WordHeadingLevels.TopLevelBelowTitle`). Without a heading at the start, the box keeps its sample text.
- **New content carries no formatting of its own.** Paragraphs, lists, and tables take their look from
  the styles of the template; a table takes the style the template names for new tables. Only what
  Markdown itself marks, such as bold text or the alignment of a column, is formatted directly. The table of
  aligned columns in a filled template is the one exception, see "Filling a template".
- **No lines across the page.** Models like to put `---` between the parts of an answer. A template divides its
  text by its headings and sections, so `MarkdownWordConverter` leaves such lines out, and `WordContent` does not
  offer them to the model which fills a template. Only the footnotes keep a line above them. The export without a
  template, through Pandoc, keeps the lines.
- **Formulas come from Pandoc, and nothing else does.** Pandoc gets only the LaTeX of the formulas, never the text,
  the links, or the pictures of the content, and its result gives only an `m:oMath` which holds nothing but elements
  and attributes of the namespace of math, so that no picture, link, or field gets into a document this way. Whatever
  does not fit stays LaTeX: a formula which Pandoc does not know, or all of them when Pandoc is missing, fails, or
  takes too long. The document is written all the same, and only when all formulas stay LaTeX does the user hear why
  (`DocumentExport.FormulaNoticeOf`). Older versions of Pandoc break the schema of Word in two places, which
  `WordFormulaConverter` corrects.
- **A formula is known by its LaTeX and by whether it stands on a line of its own** (`WordFormula`), since Pandoc
  places, e.g., the limits of a sum by it. Code which reads the text of a paragraph uses `WordFormulas.TextOf`, or
  counts a formula as `WordLayoutEstimate` and `WordHeadingNumbers` do: the SDK does not count it as text, so a
  paragraph with nothing but a formula looks empty otherwise.
- **Word centers a formula which is alone in its paragraph,** whatever the alignment of the paragraph is, e.g., in a
  cell. A space without any width behind it keeps it in the text (`MarkdownWordInlines.KeepLoneFormulaInText`). A
  formula on a line of its own becomes an `m:oMathPara` instead, which takes the alignment the template sets for
  formulas. Title boxes, running heads, and the values of slots take only text, so formulas stay LaTeX there.
- **Lists take the numbering of the template.** "List Bullet", "List Number", or "List Paragraph" of a
  template often bring the bullets or numbers of the organization along. `MarkdownWordLists.LookOf`
  picks the first one whose numbering is of the kind of the list; only without one does a list get a
  numbering of its own. The further paragraphs of an item switch the numbering of their style off.
- **List items keep the indentation of their style.** Word lets the indentation of a style win over
  the one of the numbering the style brings along, but not when the paragraph names the numbering
  itself, as every item of the answer does. So the items of the first level state the indentation
  of their style directly; otherwise they move in as far as the numbering says, which often differs.
  This only restores the look of the template, unlike formatting of their own.
- **Lists keep most of a narrow place for their text.** A numbering moves each level in by a fixed distance,
  which suits the width of a page. In a narrow column, e.g., one for notes next to the text, three levels alone
  would leave room for a letter per line. So the converter learns the width in which its text runs
  (`MarkdownWordConverter.TextWidth`): the narrowest column of the sections the text runs in, a column of aligned
  columns, a cell which states its width, or a text box. No level moves in by more than a third of it; deeper ones
  stand where the last one which fits does, and only their bullets or numbers tell them apart.
- **Every numbered list counts on its own.** Word goes on counting across all lists which share a
  numbering instance, so `WordNumbering` gives each numbered list an instance of its own, which restarts
  the count, also when it takes the numbering definition of the template.
- **The blocks are spaced the way the template spaces its own text.** When the default paragraph style
  leaves no space after a paragraph (`WordStyles.LeavesNoSpaceAfterParagraphs`), the template separates
  its paragraphs with empty ones, and `MarkdownWordConverter.Convert` does the same between the blocks
  of the answer. A heading brings its own space along.
- **A body and a table cell end with a paragraph,** and two tables never follow each other directly,
  or Word joins them. `MarkdownWordConverter.EndWithParagraph` and the case for tables see to it.
- **No copy of a file in memory, nor in the temporary folder of the system.** Templates of organizations
  carry pictures and easily reach a hundred megabytes. The SDK saves a package it opened for editing in the
  update mode of ZipArchive, which loads every entry behind the first changed one into memory, and it copies
  a package it opens for reading only into the temporary folder of the system, which lives in memory on many
  Linux systems. So the writer edits the `PackageSkeleton` of the template, never the template or a copy of
  it, and a `MemoryStream` with the whole file is out of the question.
- **The XML of a template has to fit into the memory of the computer.** It comes into memory as the DOM of the
  SDK, so `WordDocumentFile` refuses a template whose XML takes more than `DocumentMemoryBudget` allows with
  `OPEN_XML_MEMORY_FACTOR` (`DocumentTooLargeException`). `DocumentExport` tells the user so before the
  save dialog, and the Batch Processing Assistant before its first document. `PackageSkeleton.XmlSizeOf` reads the size from the directory of the archive, without unpacking.
- **Write only into the file the user chose.** Inside the Flatpak, the save dialog grants access to
  exactly that file. `StagedDocument` and `TargetFile` keep this rule; use them rather than a `FileStream`
  of your own. That file is never the template itself, which the document would replace as a whole:
  `WordDocumentFile` refuses it (`IsTheTemplate`), and `DocumentExport` and the Batch Processing Assistant
  tell the user before.
- **The pages of the answer take the layout of the main section.** The main section holds the text of
  the template up to its last heading after the first page (`WordTemplatePages.MainSection`), i.e.,
  the layout of its chapters. Sections after it go with the sample text, e.g., pages of instructions
  with headers of their own, which would otherwise show on every page. The last section becomes a
  copy of the main one. When a cover page and what follows it share a section with the first
  chapter, often with narrower margins than the sections of the chapters after it, they end with a
  copy of that section, and the answer starts on a new page.
- **The last section inherits what the removed sections state.** Corporate templates state their headers
  and footers once, in the first section, e.g., a cover page, and the sections after it inherit them, as
  Word lets a section without a header or footer of a kind do. `WordSections.MergeSections` hands
  them to the last section before the others go. The first page of the document is the first page of
  the template: its own header and footer come from the first section, and an empty paragraph makes up
  for a larger top margin there, so that the text starts below a picture in that header.
- **A cover page stays, with what follows it up to the text.** A first page without any text of its
  own is a cover page, e.g., the one of a report with its number, title, and authors as placeholders.
  It stays as it is, and so does what the template places between it and its first heading, e.g., a
  table of document properties and a table of contents, with their sections (`WordTemplatePages.FrontMatter`).
  The answer starts after them. A table of contents, like any list which Word generates, keeps its
  field, but not the entries for the sample chapters, which would show errors for their page numbers.
  Word updates the fields of the document when it opens it, after asking, so that the table lists the
  headings of the answer.
- **The text of the first page starts where the one of the template does.** Templates also move it
  down with empty paragraphs, e.g., below a picture and a title. `WordTemplatePages` keeps the empty
  paragraphs before the first text of the first page, without their content. The first page ends
  with the first page break the file states; where Word breaks a page because its text fills it, the
  file marks this only as far as Word laid the text out when it saved the file.
- **A first page with columns of its own stays a section of its own.** Some templates run the text
  of their first page in other columns than on the pages after it, e.g., next to a wide margin for
  pictures, which is on the left on the first page and on the right on the others.
  `WordSections.FirstPageSectionOf` keeps a copy of the first section then, and `EndFirstPage`
  ends it where `WordLayoutEstimate` finds the page well filled. Only Word knows where it breaks a
  page, so the estimate errs on the safe side: it counts the characters with the width of a common
  font, but fills only part of the page, for fonts with wider characters. A first page with room to
  spare looks better than one which overflows into a second page in its layout. A heading never ends
  the page, and when everything fits, the document has only the section of the first page.
- **Shapes of the design stay, shapes of the sample text go.** Templates float pictures, text boxes,
  and lines around their text, e.g., pictures with captions in a wide margin, a box for the title
  above the text, or a picture behind the whole page. `WordShapes` tells them from the sample content
  by where they lie, never by what they show: a shape outside the area in which the text of its page
  runs, or one behind the text which the text does not flow around, belongs to the design. The first
  page keeps those of the first page of the template, while a cover page stays as a whole anyway; a
  next page of its own keeps those of the first page of the main section. Their paragraphs go with the body,
  so the shapes move to the first paragraph of their page, with positions in relation to the page.
  A position in relation to a paragraph is only as exact as `WordLayoutEstimate` finds the paragraph.
  The shapes keep their markup for Word 2010 and later, without the alternative for older versions.
  Shapes only in the older markup (VML), frames, and embedded objects are not taken over.
- **The text stays clear of the shapes of the footers.** Word keeps the text away from the text of a
  footer, but not from the shapes floating in it, e.g., an address in a text box. Templates keep
  their sample text short enough to end above them; an answer runs on. So
  `WordFooterClearance.KeepTextClearOfFooters` moves the bottom margin of each section up as far as
  such a shape reaches across the text, see `WordShapes.FootOf`. Only the footers the pages of the
  section show count, and only shapes in the lower half of the page which lie across the text: a
  logo in a wide margin beside the text is in nobody's way.
- **No header or footer belongs to two sections.** Word refuses such a document as damaged, although
  the validator of the Open XML SDK lets it pass. When the first page stays a section of its own, the
  last section inherits its headers and footers, as Word lets it, rather than referring to them as well.
- **Removing the body removes what only it used:** pictures, charts, embedded objects, the headers of
  removed sections, the targets of links, comments, and notes, see
  `WordPackageCleanup.RemoveWhatOnlyTheBodyUsed`. Otherwise Word offers to repair the file, or the
  document carries hidden remains of the template. It runs last, once the content is in place, so
  that whatever the document still refers to stays, e.g., the header of a first page of its own.

## Filling a template

Templates of organizations often hold places to fill, e.g., the date, the recipient, and the subject of a
letter. To fill them, AI Studio and a model share the work: AI Studio reads the template and writes into
it, while the model only says what the places mean and what goes into them. The model never sees the XML.

`WordTemplateOutlineReader.Read` reads a template once and returns two things: the outline
(`WordTemplateOutline`), which a model reads as JSON (`WordTemplateOutlineJson`), and a map
(`WordTemplateMap`) from the IDs of the outline to the elements of the opened document. The outline lists:

- the slots, `S1`, `S2`, and so on: the places an export may fill, with how the template marks them
  (`WordSlotKind`). These are form fields of the older kind, content controls, fields such as DOCPROPERTY
  or DATE, bookmarks, frames, cells next to a label, text boxes in the body, short paragraphs in a style
  of their own before the first heading, and the placeholders of AI Studio, e.g., `{{meeting.date}}`, wherever the
  plain text of the runs of a paragraph holds them, also across runs (`WordRunText`, see
  `Tools/TemplatePlaceholders/AGENTS.md`), and also within a content control; those in a footnote, an endnote, or a
  row within a content control, e.g., one of Word's repeating sections, take nothing, and become slots only so that the
  check of the template reports them (`WordPlaceholderLayout`);
- the blocks of the body, `B1`, `B2`, and so on, with a preview, of which a model names the ranges that
  take the content; a table shows the widths of its columns, the labels above them, and its first rows instead
  (`WordOutlineTable`), so that a model tells a table of labels and values from one which takes entries row by row;
  a block without text says so, since it would otherwise look like one which continues a run of sample text, and so
  does a block of a list which Word generates from the document, such as a table of contents (`WordGeneratedLists`);
- the sections, with the widths of their columns and the labels above them.

What the slots and blocks mean, an AI task finds out: `DocumentStructureAnalysisOperation` in
`AIOperations/DocumentStructureAnalysis/`. `DocumentTemplateStructureService` in `Tools/DocumentTemplateFilling/`
reads the outline through `WordDocumentFile.ReadOutlineAsync`, filters its texts for prompt injections, and runs
the task once per template file. `DocumentTemplateAnalysisStore` keeps the result in the data folder, named after
the SHA-256 of the file, until nobody used it for 90 days, which every start of the app and every new analysis check
(`DocumentTemplateAnalysisCleanupService`); "Analyze again" in the list of the document templates forgets it, and so
does deleting the template, unless another one uses the same file (`ForgetDeletedAsync`).

What goes where for an export, a second AI task decides: `DocumentTemplateFillingOperation` in
`AIOperations/DocumentTemplateFilling/`. It reads only the slots which hold a value and the regions, never the blocks
of the body, and names the blocks of the content by their IDs, `C1`, `C2`, and so on, so that they are taken over
word for word, also in the cells of aligned columns, beside which it may write Markdown of its own, e.g., a note on an
entry (`WordCellFill`). Minutes often carry nearly all of their text in one column, which the model would otherwise
have to write out once more, at the risk of shortening it. Only a block which does not fit the template as it is, e.g., a table whose statements belong into
separate slots, may it write anew, as `N1`, `N2`, and so on, each replacing blocks of the content
(`WordFillPlan.Rewritten`, `WordBlockReference`); the setting `AdaptContent` decides whether it may (`MayRewrite`).
`DocumentTemplateFillingChecker` turns its answer into a `WordFillPlan`, the only way from a model to the writer:
every slot and region of the plan exists, every value fits its slot, every block of the content goes to one
place, is replaced, or is left out for a reason, and every block written anew goes to one place. A slot without a format of its own shows a date in full, without the weekday, in
the language of the template (`WordDates.LongDateOf`). A model may be wrong about a block it leaves out, so the
checker holds it to a few rules: a template with a region, or with a slot or a field which takes blocks, gets at least
one block there; a block which a slot holds needs a value other than a check box; and the text of a cell may take the
place of blocks only while the model may write blocks anew. The plan keeps the blocks left out (`WordFillPlan.Omitted`),
and the result of a filled template names them (`WordFillResult`), so that the export and the Batch Processing Assistant
tell the user what the document lacks.

`WordTemplateFiller.Fill` fills a template as a whole: the blocks of the content (`WordContent`) go into the regions
and into the slots which take them, the values into the other slots. `WordDocumentFile.CreateAsync` with a
`WordTemplateFilling` chooses between it and `WordDocumentWriter`: when the file is no longer the one the AI task planned
for (`WordTemplateFilling.FileHash`, from the same reading as the outline of the plan), e.g., since somebody added a
paragraph before the sample text, which would move every region by a block, or the fingerprints of the file differ from
those of the analysis, or the content would go where the filler cannot write, the content replaces the body instead, in a
new skeleton, and the outcome of its result (`WordFillOutcome`) tells why, so that the user hears about it.

An export fills a template only when it knows where its content comes from (`DocumentExportSource`): the restrictions
of its chat or assistant decide which models may see the content, and the model which the chat or assistant uses at
the moment of the export may fill the template when the AI task has no model of its own. That is the model selected
right now, never one the chat stored: a user who selects another model just to export expects that one to fill the
template, see `DocumentExportSource.OfChat`. Whichever model fills meets three minimum confidences: that of the AI task,
that of the chat or assistant, which the source carries (`DocumentExportSource.Of`), and that of the analysis whenever
the template has one, since the prompt then carries texts of the template (`DocumentTemplateFillingService.RestrictionsOf`);
a prepared template sends none. Every host of `ContentBlockComponent` passes `ExportSourceFunc`, and
`DocumentExportFilling.Of` leaves the AI task out when the source is unknown or the settings switch it off. After the
save dialog, `DocumentExport` runs the rest of the export apart from the window, so that the user may go on in another
chat or assistant: the notification of the export (`FileExportProgress`) shows the steps of
`DocumentTemplateFillingService.PrepareAsync` and lets the user cancel the export, which then writes nothing. When the
AI task cannot fill the template, `DocumentExport` writes the content as without the AI task and tells the user why: into the
placeholder of the content of a prepared template, see `WordPlaceholderFallback`, or else in place of the sample text
(`DocumentTemplateFillingPreparation.HoldsPlaceholderOfTheContent`). The Batch Processing Assistant has its template analyzed once, before its first
document (`DocumentTemplateFillingService.AnalyzeAheadAsync`), so that a template which cannot be analyzed costs
nothing per document, and then fills each result file; a result file which the AI task could not fill says so in its
row.

Rules which are easy to break:

- **A prepared template needs no analysis.** A template whose placeholders of AI Studio tell where the content goes,
  through a placeholder of the content, e.g., `{{content}}`, or the fields of a row which repeats, gets its structure
  from them, without a model (`PlaceholderStructure` in `Tools/DocumentTemplateFilling/`): they take what an export
  brings, and every other slot stays as it is, also a form field. No text of such a template reaches a model, only the
  names and the descriptions of the catalog.
- **A partly prepared template is analyzed for the rest.** When its placeholders take only values, e.g.,
  `{{meeting.date}}`, the analysis still finds out which sample text the content replaces. It reads the outline
  without the slots of the placeholders, with the names of the placeholders each block holds
  (`PlaceholderStructure.ForAnalysis`), and may put no region over such a block. The placeholders join what it found
  (`PlaceholderStructure.Merge`); the store keeps only the analysis, which counts only while it still fits the
  placeholders (`PlaceholderStructure.Fits`), since a newer catalog may know a name the template already holds. Its
  texts pass the prompt injection filter, as those of any template the AI analyzes. The AI task which fills it gets
  the placeholders by their names and the slots of the analysis by their IDs, in one prompt, and answers both at once.
- **An analysis sees the first 400 blocks at most.** The outline lists no more blocks of the body (`MAX_BLOCKS`), so
  that it fits into the context of small models, and tells how many it leaves out (`WordTemplateOutline.OmittedBlocks`).
  A slot keeps the ID of its block all the same, also behind them, so that it stays in the body, e.g., a placeholder of
  the content near the end of a long template; whoever looks up a block by its ID reads its index from the ID
  (`WordOutlineBlock.IndexOfId`) rather than searching the listed blocks. An analysis of a longer template would leave
  the sample text of the rest in every document, so such a template gets none (`TEMPLATE_TOO_LONG`), and the export
  writes the content in place of its sample text. A prepared template needs no analysis, so its length does not matter.
- **Placeholders take their values by name.** A value goes into every place of its placeholder, e.g., the
  date of a meeting in the text and in a header. A placeholder alone in its paragraph takes blocks of the content, also
  in a text box of the body, or becomes a table of contents (`WordTableOfContents`), never in a text box; any other
  takes its value with the look of the run where it starts. The placeholders of a paragraph change from the last to the
  first (`WordRunText.Replace`), so that replacing one moves none of the others, also when the spell checker split one
  into several runs. A text box whose placeholders change loses its copy in the older markup of shapes, which would
  still show them. Where a placeholder can stand, `WordPlaceholderLayout` tells, for the AI task and for the export
  without it alike.
- **A running head is a field which Word fills.** `{{chapter.title}}` and `{{section.title}}` become a field STYLEREF
  within their sentence (`WordGeneratedPlaceholders`), wherever a value may stand but in a row which repeats, e.g., in
  a header of a novel. The field names the heading by its level, never by the name of its style, which Word shows in
  its own language. The chapters are the headings below the title of the content, as for a title box, and the
  sections stand one level below them (`WordRunningHeads`). Until Word updates the field, it shows the first heading of
  its level in the content; without one, the place stays empty, since Word would show an error.
- **A prepared template keeps its structure without the AI task, too.** Whenever an export writes without a plan, e.g.,
  because the AI task is switched off, no model may see the content, or the model gave no usable answer,
  `WordDocumentFile` puts the whole content into `{{content}}`, or else into the first placeholder of the body which takes
  blocks, outside a text box when there is one, and today's date into `{{date}}` (`WordPlaceholderFallback`); every
  other placeholder stays unfilled. Only a
  template without such a placeholder gets the content in place of its body, which would otherwise wipe out what the
  author prepared. Its other placeholders, e.g., the date in a header, are filled first, in the same way
  (`WordPlaceholderFallback.ValuesOf`), and only then does `WordDocumentWriter` write the content, so that no text of the
  content which looks like a placeholder becomes one. The running heads learn from `WordDocumentWriter.RunningHeadsOf`
  where the writer puts the headings.
- **A row of a collection repeats for each entry.** The fields of a collection, e.g., `{{agendaItem.title}}` and
  `{{agendaItem.actions}}`, stand in one row of a table of the body, which may also lie within content controls which
  hold no other table, e.g., one which groups it (`WordTemplateOutlineReader.RowTableOf`); reader and filler find the
  table alike, and in a block of several tables no row repeats. Each entry fills a copy of the row with its
  formatting and its fixed text, a field which the entry leaves out stays empty, and the row itself goes; every other
  row of the table stays, e.g., one which names the columns or one with a sum (`WordTemplateFiller.Rows.cs`). A copy
  gives its drawings, e.g., a picture, IDs of their own (`WordDrawingIds`), since Word refuses a document in which two
  drawings share one. The rows
  repeat last, so that a placeholder of no collection in the row shows its value in every copy. Unlike the table of
  `WordTableRows`, nothing guesses which rows are samples. A copy fills only the fields which the layout gives the
  collection of its row (`WordCollectionFill.FieldSlots`), found before anything changes; every other placeholder of a
  collection stays as the check reports it, e.g., a field of another collection or a second field of the same blocks,
  which would write them twice. What lies in a table within the row counts toward the row, so that the check reports
  a placeholder there which would repeat blocks or a table of contents with it, or a field which would repeat the row
  around its table.
- **The same file gives the same IDs.** The reader walks the body first, then the headers and footers in
  the order of the sections which show them. It never depends on the order of a hash set or on the culture
  of the computer. Each slot has a fingerprint; when they differ, a stored analysis no longer fits the file.
- **Reading changes nothing.** So the reader reads a template opened for reading as well as one opened for
  editing, before the first change.
- **Labels come from where things lie, not from their names.** Templates often place a label apart from its
  value, e.g., as a text box in the header right above a frame in the body. `WordOutlineGeometry` finds the
  label above or left of a slot on the same pages, line by line for frames of several lines. A slot whose
  position follows a paragraph has no known position. Within a line, the text since the value before a slot labels it.
  The labels of columns come from a line of labels in a header which gives each column one label at most: headers
  of minutes, for example, also hold a line of labels of the fields of the meeting, several above one column, which
  often ends nearer to the text than the labels of the columns.
- **Hidden text stays out of the outline,** because instructions to a model hide there: text hidden by its own
  properties, its character style, or the style of its paragraph, with the styles they are based on
  (`WordOutlineText.IsHidden`), and text which tracked changes deleted or moved away. So does every
  field instruction but the kind of the field and its name. The texts of the outline still come from the
  template, so they pass the prompt injection filter before a model reads them.
- **A shape counts once.** A text box of Word 2010 and later comes with a copy in the older markup (VML) for
  older versions; only the newer one is read.
- **Several fields of one value are one slot:** fields of the same document property, and content controls
  bound to the same property. REF fields, and fields which name only a bookmark, repeat a bookmark and are
  no slot of their own; the outline counts them in `RepeatedBy`. A bookmark, a cell, a frame, a text box, or a content
  control around a placeholder of AI Studio is no slot either, so that no other value meets the one of the placeholder
  in its text, and neither is a bookmark around paragraphs which hold another slot, e.g., a field within an address:
  filling or clearing the bookmark would take the value of the field along. A control which showed the placeholder as
  its placeholder text shows its content once the placeholder took its value.
- **The filler knows every change before it makes the first one.** `WordTemplateFiller` works out the change of
  each slot of a plan, then changes the document. A slot whose markup it cannot fill, e.g., a field whose result
  spans several parents or a bookmark which ends within a link, is never half filled: it stays as an unfilled one,
  as far as its sample allows `UnfilledFields`, and so do the placeholders of a paragraph which another value
  changed in a way they no longer fit. The result names these places (`WordFillResult.UnwrittenPlaces`), so that the
  user hears about them. The SDK saves a document as it is when it closes, so a caller which falls back to another
  way of writing starts with a new skeleton.
- **A filled slot looks like its sample.** `WordSlotText` takes the run properties of the first visible run of the
  sample, or else those of the mark of the paragraph, but not what only marks the sample: hidden text, the style
  "Placeholder Text", found by its name, a highlight, and the marks of tracked changes.
- **Bound content controls write their store first.** Word shows the value of the store in every control bound to
  it whenever it opens the document, so `WordBoundValue` writes the core or extended properties or the custom XML
  part, then every control of the binding. A binding whose store or node is missing goes, since Word would show
  its empty value instead. A fill reads each store once and writes it once, at the end, through `WordStores`; the
  DOCPROPERTY fields write the core and extended properties there as well. Two values in one store, each written
  as a copy of its own, would bring back the sample of the other one.
- **Ranges keep covering what they marked.** A bookmark, e.g., the target of REF fields in the headers, gets its new
  text between its start and its end, also one within a content control, whose fields then repeat what the control
  shows. `WordParagraphText` writes the lines of a frame, a cell, a text box, or a
  bookmark around paragraphs line by line; marks which start a range stay before the text, those which end one
  follow it, and the end of a section moves to the last paragraph. A frame keeps lines left over, empty, for its
  height. A text box loses its copy in the older markup of shapes, which would still show the sample.
- **Fields keep what Word recomputes, the rest becomes text.** A DOCPROPERTY field gets its property written
  first, `WordDocumentProperties`, a missing one as a custom property, then its result with the switch `\*`
  (`WordFieldResults`). A DATE field which holds the value of the document, FILLIN, ASK, and MERGEFIELD become
  text, since Word would update them or ask again. Fields which repeat a filled bookmark show its new text; one
  whose bookmark is missing becomes text, since Word would show an error.
- **Unfilled slots follow the setting `UnfilledFields`.** The plan lists the slots of the role VALUE without a value
  and those of the role SAMPLE. `HIGHLIGHT_SAMPLE` marks their runs in yellow, `CLEAR` empties them, with five
  spaces of the width of an n in a text form field as Word writes it, and `KEEP_SAMPLE` leaves them. Fields stay,
  as Word updates them anyway, and so do check boxes, lists, and controls which show their placeholder.
- **Comments and unused notes go, also from a filled template.** `WordPackageCleanup` removes the marks of
  comments in the whole document before their parts, and a footnote or endnote only when no text calls it.
- **Dates take the format of their place.** A form field, a date control, or a DATE field states a picture of
  Word, which `WordDates.Write` turns into a format of .NET: a slash or a colon stays itself there, unlike in .NET.
- **Everything around a region stays.** Unlike `WordDocumentWriter`, the filler keeps the sections, the cover page,
  the shapes, and the text outside the regions: `WordRegions` replaces only the blocks of a region. The marks of
  bookmarks and permissions within it wrap the new content, shapes placed in relation to the page or its margins
  move to its first paragraph, and the section in which the region starts runs on to its last paragraph. New content
  which ends with a table gets an empty paragraph after it for what only a paragraph carries, e.g., such a shape from a
  sample row, while a shape in a row which stays keeps its place. The section
  after the region states the headers and footers which it inherited from the sections within. A region which runs
  to the end of the body hands its first section to the end of the body, since Word would show an empty page for
  an empty last section. Where a region breaks a page before its first text or after its last one, e.g., at the end
  of a page kept free, its content does the same, so that what follows the region keeps its page: a floating table,
  placed from the top of its page, would otherwise slide under the heading above it.
- **A list which Word generates belongs to no region.** A table of contents, a list of figures, or an index stays in
  every document, and Word fills it anew from the headings, captions, and entries of the content. The analysis refuses
  a region which holds a block of such a list (`DocumentStructureAnalysisOperation.ReadAnswer`), also one of its
  entries without any mark of the field. A filled template keeps its field without the entries of the sample text
  (`WordTemplatePages.EmptyGeneratedLists`), and Word updates the fields when it opens the document, after asking
  (`WordSettings.HoldsOutdatedFields`). A paragraph within the list which ends a section stays without its text,
  since Word places an index in a section of columns of its own.
- **A slot within a region goes with it.** The filler leaves such a slot out of the plan, since filling it first
  could even add to the document, e.g., the further lines of a frame. Fields which repeat a bookmark within a region
  keep what they show, as text (`WordFieldResults.KeepResultEditOf`), because the bookmark wraps all of the new
  content then.
- **A slot takes the content only where it holds paragraphs:** a bookmark around paragraphs or in an otherwise empty
  paragraph, a content control of rich text, a cell, or a text box. Any other slot which a plan gives blocks of the
  content, and regions which overlap, make the export fall back.
- **Aligned columns become a table without borders.** In a section of columns whose text belongs together line by
  line, e.g., entries and the notes on them, Word lets the text of one column flow into the next, so a note keeps
  the height of its entry only until somebody changes the text above it. `WordAlignedColumns` writes the rows as a
  table instead, and the section switches to a single column (`WordSections.SwitchToOneColumn`). The table is the
  one exception to the rule that new content carries no formatting of its own, since no style of the template
  describes it: it has no style, no borders, no indentation, and no margins of its cells on the left and right,
  and its cells lie exactly where the columns did, each as wide as its column and the space after it, which its
  margin on the right keeps free. Their paragraphs take the style which the sample uses in their column. The checker
  lets a model fill aligned columns only when they make up their section, so that no other text changes its columns.
- **A table with sample rows takes the content row by row.** Aligned columns may also be a single table whose rows
  show samples of entries side by side, maybe with a row of "…". The analysis names how many rows at its top stay,
  e.g., a row which names the columns, and how many at its end, e.g., a row with a sum, which the outline shows for
  a longer table as well (`WordOutlineTable.LastRows`); it accepts the table only when the row below those at the top
  has a cell for each column of the grid, none of them merged (`WordTableRows.IsUniform`): it is the pattern.
  `WordTableRows` writes a copy of the table with the rows which stay and, between them, a copy of the pattern row for
  each row of the content, with the properties of the row and its cells; every other row goes. The text of a cell takes the style of the first paragraph of its
  pattern cell, and a row of an exact height grows with its text instead. Unlike the table of the columns of a
  section, this one keeps all of its own formatting. The cells of such a table are no slots of their own. When the
  table is wider than the widest column of its section, the section switches to a single column, as the columns
  would cut the table off.
- **Markdown which a model writes refers to the content.** The Markdown of a cell of aligned columns and a block
  written anew come from the model, which may refer to a footnote or to the target of a reference link of the content. `WordContent.ParseWritten` reads it
  together with those definitions, so that a footnote shows the number it has in the content. The footnotes follow
  the last region which takes blocks, or else the last slot which does, or else the last aligned columns.
- **The notice that AI generated the content is no block.** When the user switched it on
  (`AIGeneratedContentDisclosureService`), an export keeps it apart from the text which the AI task reads
  (`WordContent.Disclosure`), so that the AI neither places it nor leaves it out. The writer puts it where the
  footnotes go, before them, also when the plan left every block out; without such a place, e.g., in a form whose
  slots take values only, it ends the body, before the properties of its last section. An export which does not
  fill the template writes it at the end of the whole text (`WordContent.Markdown`).

## Tests

The tests in `app/Tests/Tools/Word/` build their templates in code with `TestWordTemplate`, so no binary
template is checked in. `TestWordFormulas` stands in for the formulas which Pandoc converts; only one test of
`WordFormulaConverterTests` needs Pandoc itself, and is skipped without it, as in the pipeline. A test which
writes a document also runs the `OpenXmlValidator` over it, see `ValidationErrorsOf`. `TestWordFormTemplate` builds a template of forms with the places an export may fill.
Its names and texts are made up: never take those of the template of an organization, not even in a test.