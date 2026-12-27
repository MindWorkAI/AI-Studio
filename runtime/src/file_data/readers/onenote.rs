//! Reading OneNote sections page by page as Markdown, see `onenote_markdown`.

use crate::onenote_markdown;
use crate::file_data::chunk::{Base64Image, Chunk, ChunkStream, Metadata, readable_character_count_outside_comments, ReadUnit, Result};
use crate::file_data::error::{classify_io_error, ExtractionError, ExtractionErrorCode};
use crate::file_data::range::{facts_chunk, ReadRange};
use crate::file_data::readers::image::for_each_base64_segment;
use log::{debug, warn};
use onenote_parser::Parser as OneNoteParser;
use tokio::sync::mpsc;
use tokio_stream::wrappers::ReceiverStream;
use typed_path::{PathType, TypedPath};

/// A page of a OneNote section next to a part, which the filter reads as context, see
/// `filtered_events`.
fn onenote_context_page(page: &onenote_parser::page::Page, page_number: usize) -> Chunk {
    Chunk::new(onenote_markdown::page_to_markdown(page), Metadata::Document { page_number: Some(page_number), page_is_exact: true, image: None })
}

/// Opens a section of a OneNote notebook, whose pages the parser reads on demand.
pub(in crate::file_data) fn open_onenote_section(path: &str) -> std::result::Result<onenote_parser::section::Section, ExtractionError> {
    //
    // The parser keeps the cause of a failure to itself: its error tells only what went wrong as
    // text. Opening the file first is what still tells a file out of reach, e.g., one another
    // program holds open, apart from a broken section, which fails the same way on every run.
    //
    if let Err(e) = std::fs::File::open(path) {
        return Err(ExtractionError::new(
            classify_io_error(&e),
            format!("The file could not be read: {e}"),
        ));
    }

    //
    // The path comes from this system, so it follows its rules. Letting the parser guess them
    // would read a Windows path such as C:\Notes\Work.one as a Unix path.
    //
    let path_type = if cfg!(windows) { PathType::Windows } else { PathType::Unix };
    let section = OneNoteParser::new().parse_section(TypedPath::new(path, path_type)).map_err(|e| ExtractionError::new(
        //
        // A section protected with a password fails here as well: the parser cannot decrypt it,
        // and reports it like a damaged file.
        //
        ExtractionErrorCode::NotAValidDocument,
        format!("The OneNote section could not be read. It may be damaged or protected with a password: {e}"),
    ))?;

    for warning in section.report().warnings() {
        match warning.page() {
            Some((_, page_title)) => warn!("OneNote section '{path}', page '{page_title}': {message}", message = warning.message()),
            None => warn!("OneNote section '{path}': {message}", message = warning.message()),
        }
    }

    Ok(section)
}

/// Reads a section of a OneNote notebook, one chunk per page, followed by the images of the page.
///
/// A page is numbered by its place in the page list of the section, subpages included, which is
/// where the user finds it in OneNote. The parser reads the file on demand rather than as a whole,
/// and the images are read the same way, one segment at a time.
pub(in crate::file_data) async fn stream_onenote_section(file_path: &str, extract_images: bool, stream_id: &str, range: &ReadRange) -> Result<ChunkStream> {
    let path = file_path.to_owned();
    let stream_id = stream_id.to_owned();
    let range = range.clone();
    let (tx, rx) = mpsc::channel(32);
    let worker_error_tx = tx.clone();

    // Parsing reads the file and resolves its objects synchronously, so the complete producer must
    // stay outside Tokio's asynchronous workers.
    let worker = tokio::task::spawn_blocking(move || {
        let section = match open_onenote_section(&path) {
            Ok(section) => section,
            Err(e) => {
                let _ = tx.blocking_send(Err(e.into()));
                return;
            },
        };

        //
        // The parser read the whole section, so the number of its pages is known, and a part reads
        // its own pages only.
        //
        let page_count = section.page_series().iter().map(|series| series.pages().len()).sum();
        if tx.blocking_send(Ok(facts_chunk("onenote", ReadUnit::Page, Some(page_count)))).is_err() {
            return;
        }

        //
        // The metadata of the section comes in front of its first page. A part further on goes
        // without it.
        //
        let mut metadata_md = onenote_markdown::section_metadata_to_markdown(&section).filter(|_| range.first_unit() == 1);
        let mut number_of_pages = 0;
        let mut number_of_characters = 0;

        for (page_index, page) in section.page_series().iter().flat_map(|series| series.pages()).enumerate() {
            let page_number = page_index + 1;

            if range.is_behind(page_number) {
                break;
            }

            //
            // The page right in front of the part is context for the filter, see `filtered_events`,
            // without its images.
            //
            if range.is_before(page_number) {
                if !range.is_before(page_number + 1) && tx.blocking_send(Ok(onenote_context_page(page, page_number))).is_err() {
                    return;
                }

                continue;
            }

            let mut content = onenote_markdown::page_to_markdown(page);

            //
            // Counted without the comments: the metadata of a page, which every page carries, would
            // make a page of nothing but drawings or pictures look readable.
            //
            number_of_pages += 1;
            number_of_characters += readable_character_count_outside_comments(&content);

            if let Some(metadata) = metadata_md.take() {
                content = format!("{metadata}\n\n{content}");
            }

            if tx.blocking_send(Ok(Chunk::new(content, Metadata::Document {
                page_number: Some(page_number),
                page_is_exact: true,
                image: None,
            }))).is_err() {
                return;
            }

            if !extract_images {
                continue;
            }

            for (index, image) in onenote_markdown::page_images(page).into_iter().enumerate() {
                let Some((reader, media_type)) = onenote_markdown::image_data_for_models(image) else {
                    continue;
                };

                //
                // The image ID carries the stream it belongs to, like the other readers do it. The app
                // removes the segments of a finished extraction by that prefix:
                //
                let image_id = format!("{stream_id}-{page_number}-{index}");
                let mut receiver_is_gone = false;
                let reading = for_each_base64_segment(reader, |content, segment, is_end| {
                    let base64_image = Base64Image::new(image_id.clone(), content, segment, is_end, Some(media_type.to_string()));
                    receiver_is_gone = tx.blocking_send(Ok(Chunk::new(String::new(), Metadata::Document {
                        page_number: Some(page_number),
                        page_is_exact: true,
                        image: Some(base64_image),
                    }))).is_err();

                    !receiver_is_gone
                });

                if receiver_is_gone {
                    return;
                }

                //
                // A missing image costs the page a picture, not its text. The segments sent so far
                // never complete, and the app drops them with the stream.
                //
                if let Err(e) = reading {
                    warn!("Image {index} on page {page_number} of '{path}' could not be read: {e}");
                }
            }
        }

        debug!("Extracted {number_of_characters} readable character(s) from {number_of_pages} page(s) of '{path}'.");

        //
        // Without this marker, a section without any text and a broken extraction both arrive as an
        // empty document, and the AI would answer as if the file had no content at all.
        //
        if range.reports_missing_text(number_of_pages, number_of_characters) {
            warn!("No text could be extracted from '{path}': {number_of_pages} page(s).");

            let _ = tx.blocking_send(Ok(Chunk::from_error(&ExtractionError::new(
                ExtractionErrorCode::NoTextExtracted,
                format!("No text could be extracted from {number_of_pages} page(s) of the OneNote section."),
            ))));
        }

        // The page right behind the part is context for the filter as well:
        if let Some(to) = range.to
            && let Some(page) = section.page_series().iter().flat_map(|series| series.pages()).nth(to.get())
        {
            let _ = tx.blocking_send(Ok(onenote_context_page(page, to.get() + 1)));
        }
    });

    tokio::spawn(async move {
        if let Err(e) = worker.await {
            let _ = worker_error_tx.send(Err(ExtractionError::new(
                ExtractionErrorCode::Internal,
                format!("The OneNote parser task failed: {e}"),
            ).into())).await;
        }
    });

    Ok(Box::pin(ReceiverStream::new(rx)))
}

#[cfg(test)]
mod tests {
    use std::path::Path;
    use crate::file_data::test_support::{events_of_part, extracted_events, onenote_fixture, summary_of, unit};

    /// The parser reads a OneNote section whole, so the number of its pages is known.
    #[tokio::test]
    async fn a_range_of_pages_of_a_onenote_section_knows_where_the_section_ends() {
        let path = onenote_fixture("OneWithoutFileData.one");

        let events = events_of_part(&path, |query| query.from = unit(1)).await;
        assert_eq!(summary_of(&events), vec!["Facts onenote page 1", "Page 1", "PartEnd complete=true resume=null more=false last=1"]);

        let events = events_of_part(&path, |query| query.from = unit(2)).await;
        assert_eq!(summary_of(&events), vec!["Facts onenote page 1", "Error RANGE_OUT_OF_BOUNDS", "PartEnd complete=true resume=null more=false last=1"]);
    }

    /// Reads a OneNote section through `extract_data` and splits what arrives into its pages, each
    /// with its number, and the codes of the notices and errors.
    async fn extract_onenote_section(path: &Path) -> (Vec<(usize, String)>, Vec<String>) {
        let mut pages = Vec::new();
        let mut codes = Vec::new();
        for event in extracted_events(path, false).await {
            let metadata = &event["metadata"];
            if let Some(document) = metadata.get("Document") {
                let page_number = document["page_number"].as_u64().expect("a page must carry its number") as usize;
                pages.push((page_number, event["content"].as_str().expect("a page must carry text").to_string()));
            } else if let Some(error) = metadata.get("Error") {
                codes.push(error["code"].as_str().expect("an error must carry its code").to_string());
            } else {
                panic!("unexpected event for a OneNote section: {event}");
            }
        }

        (pages, codes)
    }

    /// The section is named in front of the first page, and each page starts with its title, then
    /// its metadata, then its text.
    #[tokio::test]
    async fn a_page_of_a_onenote_section_arrives_with_its_title_metadata_and_text() {
        let (pages, codes) = extract_onenote_section(&onenote_fixture("OneWithoutFileData.one")).await;
        assert!(codes.is_empty(), "got: {codes:?}");
        assert_eq!(pages.len(), 1, "got: {pages:?}");

        let (page_number, content) = &pages[0];
        assert_eq!(*page_number, 1);
        assert!(content.starts_with("<!-- Section Metadata\nTitle: OneWithoutFileData\n-->\n\n# The OneNote file without file data\n\n<!-- Page Metadata\n"), "got: {content}");
        assert!(content.contains("\nCreated: 2019-01-14T06:59:10Z\nModified: 2019-01-14T06:59:44Z\n-->"), "got: {content}");
        assert!(content.ends_with("-->\n\nThis is a test file which does not contain the file data."), "got: {content}");
    }

    /// A page of a OneNote section is a page the file knows, not one estimated from page breaks.
    #[tokio::test]
    async fn the_pages_of_a_onenote_section_are_exact() {
        let events = extracted_events(&onenote_fixture("OneWithoutFileData.one"), false).await;
        let flags: Vec<_> = events.iter()
            .filter_map(|event| event["metadata"].get("Document"))
            .map(|document| document["page_is_exact"].clone())
            .collect();

        assert_eq!(flags, vec![serde_json::Value::Bool(true)]);
    }

    /// OneDrive hands out a section in a packaging of its own, cf. MS-ONESTORE 2.8.
    #[tokio::test]
    async fn a_onenote_section_downloaded_from_onedrive_is_read_as_well() {
        let (pages, codes) = extract_onenote_section(&onenote_fixture("AlternativePackaging.one")).await;
        assert!(codes.is_empty(), "got: {codes:?}");
        assert_eq!(pages.len(), 1, "got: {pages:?}");
        assert!(pages[0].1.contains("# Test Suite Sample\n"), "got: {}", pages[0].1);
        assert!(pages[0].1.ends_with("-->\n\nTest Suite Sample"), "got: {}", pages[0].1);
    }

    /// An attached file is named, but its name is no text of the page: a page with nothing else on
    /// it has no text the AI could work with.
    #[tokio::test]
    async fn a_file_attached_to_a_onenote_page_is_named_without_counting_as_text() {
        let (pages, codes) = extract_onenote_section(&onenote_fixture("OneWithFileData.one")).await;
        assert_eq!(pages.len(), 1, "got: {pages:?}");
        assert!(pages[0].1.ends_with("<!-- Attached file: testing.docx -->"), "got: {}", pages[0].1);
        assert_eq!(codes, vec!["NO_TEXT_EXTRACTED"]);
    }

    /// The parser cannot decrypt a section protected with a password. Such a section must be
    /// refused rather than arrive as a section without pages.
    #[tokio::test]
    async fn a_onenote_section_protected_with_a_password_is_refused() {
        let (pages, codes) = extract_onenote_section(&onenote_fixture("Encryption.one")).await;
        assert!(pages.is_empty(), "got: {pages:?}");
        assert_eq!(codes, vec!["NOT_A_VALID_DOCUMENT"]);
    }

    /// The parser does not say why a section fails, cf. `stream_onenote_section`. A file which is
    /// readable but no section is a property of that file, though.
    #[tokio::test]
    async fn a_file_which_is_no_onenote_section_is_reported_as_an_invalid_document() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("notes.one");
        std::fs::write(&path, "This is no OneNote section.").expect("the file must be writable");

        let (pages, codes) = extract_onenote_section(&path).await;
        assert!(pages.is_empty(), "got: {pages:?}");
        assert_eq!(codes, vec!["NOT_A_VALID_DOCUMENT"]);
    }
}