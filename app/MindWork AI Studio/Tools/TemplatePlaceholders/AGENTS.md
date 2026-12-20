# AGENTS.md

These instructions cover the placeholders of AI Studio in `app/MindWork AI Studio/Tools/TemplatePlaceholders/`, which
authors write into their document templates, e.g., `{{meeting.date}}`. They add to the `AGENTS.md` in the repository
root and to `app/AGENTS.md`, which apply here as well.

## What the placeholders are for

A template which holds placeholders of the catalog tells what these places mean, so nothing has to guess about them,
and the AI task which fills it learns the meaning of each one from the catalog. When they also tell where the content
goes, through a placeholder of the content such as `{{content}}` or the fields of a row which repeats, the template is
prepared for AI Studio, and the AI task which analyzes the structure of a Word template skips it. When they take only
values, e.g., a date and a name, the analysis still finds out what the rest of the template means, e.g., its sample
text, while the placeholders stay fixed. The placeholders work in every format which takes templates, Word and
PowerPoint today, and LibreOffice, LaTeX, or Typst later. Templates without placeholders still go through the analysis.

`PlaceholderCatalog` lists them, `PlaceholderMarkers` finds them in a text, and each format reads and writes them in
its own area, see `Tools/Word/AGENTS.md` and `Tools/PowerPoint/AGENTS.md`. A text which only looks like a placeholder,
e.g., `{{meeting_date}}`, stays text of the template: `PlaceholderMarkers.FindLookalikes` finds it, so that the check of
a template reports it, but it becomes no place, and no model learns about it.

## Rules which are easy to break

- **A name never changes.** Organizations write the names into their templates and spread these templates for years.
  Add placeholders, but never rename or remove one. Should a name turn out wrong, keep it next to the better one.
- **The syntax works in every format.** A marker is `{{name}}`; a name is made of segments of ASCII letters and digits,
  each starting with a letter, separated by single dots. Never allow `_`, `#`, `$`, `<`, or `>`: LaTeX and Typst read
  them in a special way, and Typst takes `<name>` for a label.
- **General placeholders have no prefix, those of a field have one.** "date" or "content" serve every document, while
  "meeting.start" or "invoice.number" belong to one kind. The singular of a prefix in `ROW_COLLECTIONS`, e.g.,
  "agendaItem", names the fields of a table row which repeats for each entry; the plural, e.g., "actionItems", stands for
  the whole list as one block.
- **The descriptions are for the model.** They stay in English, are never translated, and say in a few words what the
  placeholder holds, with an example where a model could mistake it. The help which shows the catalog to users,
  `PlaceholderHelp`, has descriptions of its own, which the language plugins translate; it describes related
  placeholders of one kind in one row, and its parts follow those of the catalog.
- **Fields of a country go into a general placeholder.** The template labels a field in its own language, e.g., "Sort
  code: {{payment.routingCode}}", and the description names the codes of several countries, so that the model takes the
  right value. A placeholder of a single country is the exception, e.g., the IBAN, which many countries share.
- **A new placeholder needs** its entry in the catalog, its row in `PlaceholderHelp`, its row on the page of
  the wiki which lists the catalog, and the tests in `app/Tests/Tools/TemplatePlaceholders/`. One of the kind
  GENERATED, which AI Studio makes itself, also needs its form in Word, `WordGeneratedPlaceholders`: paragraphs of its
  own, as a table of contents, or a field within a sentence, as a running head. PowerPoint refuses such placeholders.