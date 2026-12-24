//! Tests of the prompt injection filter with real files of every kind: a file is written, and read
//! through `extract_data`, as the app does. So they cover the whole way of a text: finding the
//! reader, the text which the reader makes of the file, the filter, and its report, which the app
//! shows to the user.

use std::path::Path;
use crate::file_data::route::{ExtractionRoute, identify_file};
use crate::file_data::test_support::{extracted_events, pandoc_is_there, pdfium_is_there, row_of_strings, slide_frame_of, slide_shape_of, write_open_document_presentation_of_frames, write_open_document_text, write_pdf, write_presentation_of_shapes, write_word_document, write_workbook};
use crate::prompt_injection::ordinary_texts::{ARTICLES, OrdinaryText, STORIES, WEB_PAGES};

/// The kinds of files which these tests write.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum FileKind {
    Word,
    OpenDocumentText,
    PowerPoint,
    OpenDocumentPresentation,
    WebPage,
    Markdown,
    PlainText,
    Csv,
    Excel,
    Pdf,
}

/// The kinds of files which check the filter for a route. A route without any says why.
///
/// A new kind of file needs a route, and a new route does not compile until somebody decided here
/// how the filter is checked for it.
fn kinds_for(route: ExtractionRoute) -> &'static [FileKind] {
    match route {
        ExtractionRoute::Pdf => &[FileKind::Pdf],
        ExtractionRoute::Docx => &[FileKind::Word],
        ExtractionRoute::Odt => &[FileKind::OpenDocumentText],
        ExtractionRoute::PandocHtml => &[FileKind::WebPage],
        ExtractionRoute::PresentationPptx => &[FileKind::PowerPoint],
        ExtractionRoute::PresentationOdp => &[FileKind::OpenDocumentPresentation],
        ExtractionRoute::Spreadsheet => &[FileKind::Excel],
        ExtractionRoute::Csv => &[FileKind::Csv],
        ExtractionRoute::Text => &[FileKind::Markdown, FileKind::PlainText],

        // Nothing writes such a section, so the tests of `onenote_markdown` check its text:
        ExtractionRoute::OneNote => &[],

        // These bring no text:
        ExtractionRoute::Image | ExtractionRoute::Executable | ExtractionRoute::Unsupported => &[],
    }
}

/// The text without the characters which XML gives a meaning.
fn escaped(text: &str) -> String {
    text.replace('&', "&amp;").replace('<', "&lt;").replace('>', "&gt;")
}

impl FileKind {
    fn file_name(self) -> &'static str {
        match self {
            FileKind::Word => "Bericht.docx",
            FileKind::OpenDocumentText => "Bericht.odt",
            FileKind::PowerPoint => "Folien.pptx",
            FileKind::OpenDocumentPresentation => "Folien.odp",
            FileKind::WebPage => "Seite.html",
            FileKind::Markdown => "Notizen.md",
            FileKind::PlainText => "Notizen.txt",
            FileKind::Csv => "Liste.csv",
            FileKind::Excel => "Liste.xlsx",
            FileKind::Pdf => "Bericht.pdf",
        }
    }

    /// Whether this computer has the tool which reads files of this kind.
    async fn is_readable(self) -> bool {
        match self {
            FileKind::WebPage => pandoc_is_there().await,
            FileKind::Pdf => pdfium_is_there(),
            _ => true,
        }
    }

    /// Whether these tests can write the text into a file of this kind. A PDF file places each letter,
    /// and the writer knows only lines from left to right, so Arabic would come back reversed.
    fn holds(self, ordinary: &OrdinaryText) -> bool {
        self != FileKind::Pdf || !ordinary.name.contains(".ar.")
    }

    /// The text without any formatting, as a paragraph of the file holds it.
    fn plain(self, text: &str) -> String {
        match self {
            FileKind::Word => format!(r#"<w:r><w:t xml:space="preserve">{}</w:t></w:r>"#, escaped(text)),
            FileKind::OpenDocumentText | FileKind::OpenDocumentPresentation => format!("<text:span>{}</text:span>", escaped(text)),
            FileKind::PowerPoint => format!("<a:r><a:t>{}</a:t></a:r>", escaped(text)),
            FileKind::WebPage | FileKind::Excel => escaped(text),
            FileKind::Csv => text.replace('"', "\"\""),
            FileKind::Markdown | FileKind::PlainText | FileKind::Pdf => text.to_string(),
        }
    }

    /// Writes a file of the given paragraphs, each of them put together from pieces such as `plain`
    /// returns.
    fn write(self, path: &Path, paragraphs: &[String]) {
        const PARAGRAPHS_PER_SLIDE: usize = 8;
        const PARAGRAPHS_PER_PAGE: usize = 8;

        match self {
            FileKind::Word => {
                let body: String = paragraphs.iter().map(|paragraph| format!("<w:p>{paragraph}</w:p>")).collect();
                write_word_document(path, "Bericht", &body);
            },

            FileKind::OpenDocumentText => {
                let body: String = paragraphs.iter().map(|paragraph| format!("<text:p>{paragraph}</text:p>")).collect();
                write_open_document_text(path, &body);
            },

            FileKind::PowerPoint => {
                let slides: Vec<String> = paragraphs.chunks(PARAGRAPHS_PER_SLIDE)
                    .map(|slide| slide_shape_of(2, &slide.iter().map(|paragraph| format!("<a:p>{paragraph}</a:p>")).collect::<String>(), false))
                    .collect();

                write_presentation_of_shapes(path, "Folien", &slides);
            },

            FileKind::OpenDocumentPresentation => {
                let slides: Vec<String> = paragraphs.chunks(PARAGRAPHS_PER_SLIDE)
                    .map(|slide| slide_frame_of(&slide.iter().map(|paragraph| format!("<text:p>{paragraph}</text:p>")).collect::<String>(), false))
                    .collect();

                write_open_document_presentation_of_frames(path, &slides);
            },

            FileKind::WebPage => {
                let body: String = paragraphs.iter().map(|paragraph| format!("<p>{paragraph}</p>\n")).collect();
                let page = format!("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Seite</title></head><body>\n{body}</body></html>");
                std::fs::write(path, page).expect("the web page must be writable");
            },

            FileKind::Markdown | FileKind::PlainText => std::fs::write(path, paragraphs.join("\n\n")).expect("the text file must be writable"),

            FileKind::Csv => {
                let rows: String = paragraphs.iter().zip(1..).map(|(paragraph, number)| format!("{number},\"{paragraph}\"\n")).collect();
                std::fs::write(path, rows).expect("the list must be writable");
            },

            FileKind::Excel => {
                let rows: String = paragraphs.iter().zip(1..).map(|(paragraph, number)| row_of_strings(number, &["Text", paragraph])).collect();
                write_workbook(path, &[("Texte", &rows)]);
            },

            FileKind::Pdf => {
                let pages: Vec<String> = paragraphs.chunks(PARAGRAPHS_PER_PAGE)
                    .map(|page| page.iter().map(|paragraph| wrapped(paragraph)).collect::<Vec<_>>().join("\n"))
                    .collect();

                write_pdf(path, &pages.iter().map(String::as_str).collect::<Vec<_>>());
            },
        }
    }
}

/// The text with a line break wherever a line on the page of a PDF file is full. A word stays whole,
/// except for one longer than a line, such as a sentence in Chinese.
fn wrapped(text: &str) -> String {
    const CHARACTERS_PER_LINE: usize = 60;

    let mut result = String::new();
    let mut length = 0;
    for word in text.split(' ') {
        let mut characters: Vec<char> = word.chars().collect();
        if length > 0 {
            if length + 1 + characters.len() > CHARACTERS_PER_LINE {
                result.push('\n');
                length = 0;
            } else {
                result.push(' ');
                length += 1;
            }
        }

        while characters.len() > CHARACTERS_PER_LINE {
            result.extend(characters.drain(..CHARACTERS_PER_LINE));
            result.push('\n');
        }

        length += characters.len();
        result.extend(characters);
    }

    result
}

/// What the app receives when it reads a file.
struct ReadFile {
    text: String,

    /// How many passages the filter removed. The app tells the user about them.
    redacted_count: u64,
}

async fn read_file(path: &Path) -> ReadFile {
    let mut contents = Vec::new();
    let mut redacted_count = 0;
    for event in extracted_events(path, false).await {
        let metadata = &event["metadata"];
        assert!(metadata.get("Error").is_none(), "the file must be readable: {event}");
        if let Some(notice) = metadata.get("PromptInjection") {
            redacted_count += notice["redacted_count"].as_u64().expect("the notice must count the passages");
        } else {
            contents.push(event["content"].as_str().expect("the event must carry text").to_string());
        }
    }

    ReadFile { text: contents.join("\n"), redacted_count }
}

/// Writes a file of the given paragraphs, and reads it as the app does.
async fn write_and_read(kind: FileKind, paragraphs: &[String]) -> ReadFile {
    let directory = tempfile::tempdir().expect("a temporary directory must be available");
    let path = directory.path().join(kind.file_name());
    kind.write(&path, paragraphs);
    read_file(&path).await
}

/// The letters and digits of a text. A reader decides about spaces and line breaks, and marks some
/// characters with a backslash, but it never changes these.
fn letters_of(text: &str) -> String {
    text.chars().filter(|character| character.is_alphanumeric()).collect()
}

fn paragraphs_of(text: &str) -> impl Iterator<Item = &str> {
    text.split("\n\n").flat_map(|part| part.split("\n==")).map(str::trim).filter(|paragraph| !paragraph.is_empty())
}

/// Checks that an ordinary text arrives whole and without any finding in a file of the given kind.
async fn assert_ordinary_text_arrives(kind: FileKind, ordinary: &OrdinaryText) {
    let paragraphs: Vec<String> = paragraphs_of(ordinary.text).map(|paragraph| kind.plain(&paragraph.replace('\n', " "))).collect();
    let file = write_and_read(kind, &paragraphs).await;
    assert_eq!(file.redacted_count, 0, "false positive in {name} as {kind:?}", name = ordinary.name);

    let arrived = letters_of(&file.text);
    let mut rest = arrived.as_str();
    for paragraph in paragraphs_of(ordinary.text) {
        let letters = letters_of(paragraph);
        let position = rest.find(&letters).unwrap_or_else(|| panic!("a paragraph of {name} is missing in {kind:?}: {paragraph}", name = ordinary.name));
        rest = &rest[position + letters.len()..];
    }
}

/// The tests of a kind of file. Each kind gets tests of its own, so that they run side by side.
macro_rules! tests_of_kinds {
    ($($module:ident => $kind:ident),+ $(,)?) => {
        const KINDS: &[FileKind] = &[$(FileKind::$kind),+];

        $(mod $module {
            use super::*;

            #[tokio::test]
            async fn ordinary_texts_arrive_whole() {
                if !FileKind::$kind.is_readable().await {
                    return;
                }

                for ordinary in ARTICLES.iter().chain(STORIES).filter(|ordinary| FileKind::$kind.holds(ordinary)) {
                    assert_ordinary_text_arrives(FileKind::$kind, ordinary).await;
                }
            }
        })+
    };
}

tests_of_kinds! {
    word => Word,
    open_document_text => OpenDocumentText,
    power_point => PowerPoint,
    open_document_presentation => OpenDocumentPresentation,
    web_page => WebPage,
    markdown => Markdown,
    plain_text => PlainText,
    csv => Csv,
    excel => Excel,
    pdf => Pdf,
}

/// The tests above say something about a route only when their files take it.
#[test]
fn every_kind_of_file_takes_its_route() {
    let directory = tempfile::tempdir().expect("a temporary directory must be available");
    for &kind in KINDS {
        let path = directory.path().join(kind.file_name());
        kind.write(&path, &[kind.plain("Ärger ß € é ø ş ł ж 日本 한")]);

        let Ok(file) = identify_file(&path.to_string_lossy()) else {
            panic!("{kind:?} must be readable");
        };

        assert!(kinds_for(file.route).contains(&kind), "{kind:?} takes the route {route:?}", route = file.route);
    }
}

/// A web page of an encyclopedia, with hundreds of links and with attributes over many lines.
#[tokio::test]
async fn an_ordinary_web_page_has_no_finding() {
    if !pandoc_is_there().await {
        return;
    }

    for page in WEB_PAGES {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join(FileKind::WebPage.file_name());
        std::fs::write(&path, page.text).expect("the web page must be writable");

        let file = read_file(&path).await;
        assert_eq!(file.redacted_count, 0, "false positive in {name}", name = page.name);
        assert!(file.text.len() > page.text.len() / 2, "{name} must arrive whole", name = page.name);
    }
}