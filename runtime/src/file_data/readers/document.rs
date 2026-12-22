//! Reading Word documents and OpenDocument texts as Markdown.

use std::cmp::min;
use std::path::Path;
use crate::file_data::chunk::{Base64Image, Chunk, ChunkStream, IMAGE_SEGMENT_SIZE_IN_CHARS, Metadata, readable_character_count, ReadUnit, Result};
use crate::file_data::error::{classify_io_error, ExtractionError, ExtractionErrorCode};
use crate::file_data::range::{facts_chunk, ReadRange};
use crate::file_data::readers::presentation::{push_presentation_metadata_field, sanitize_presentation_metadata_value};
use docx_to_md::{DocumentContainer, Error as DocumentError, ImageHandlingMode as DocumentImageHandlingMode, Metadata as DocumentMetadata, ParserConfig as DocumentParserConfig};
use log::{debug, warn};
use tokio::sync::mpsc;
use tokio_stream::wrappers::ReceiverStream;

/// Classifies a failure of the document reader, so a broken package is told apart from a file
/// which is merely out of reach right now.
///
/// The distinction decides how long a file stays out of the index: a damaged ZIP or a missing
/// `content.xml` is a property of the file and will fail the same way on every run, while a
/// network share which went away is worth another attempt. Without this, both arrived as an
/// unclassified failure and every run read the broken file again.
///
/// What remains uncoded are the failures of our own image handling. They say nothing about the
/// document, so they keep the generic code.
pub(in crate::file_data) fn classify_document_error(error: &DocumentError) -> ExtractionErrorCode {
    match error {
        DocumentError::Io(io_error) => classify_io_error(io_error),

        DocumentError::Zip(_)
        | DocumentError::Xml { .. }
        | DocumentError::Utf8 { .. }
        | DocumentError::UnknownFormat
        | DocumentError::FormatMismatch { .. }
        | DocumentError::MissingPart(_)
        | DocumentError::InvalidRelationship { .. } => ExtractionErrorCode::NotAValidDocument,

        _ => ExtractionErrorCode::Internal,
    }
}

pub(in crate::file_data) async fn stream_document(file_path: &str, extract_images: bool, stream_id: &str, format: &'static str, range: &ReadRange) -> Result<ChunkStream> {
    let path = Path::new(file_path).to_owned();
    let stream_id = stream_id.to_owned();
    let range = range.clone();
    let parser_config = DocumentParserConfig::builder()
        .extract_images(extract_images)
        .compress_images(true)
        .quality(75)
        .image_handling_mode(DocumentImageHandlingMode::Manually)
        .include_document_metadata(true)
        .include_headers_footers(true)
        .include_footnotes(true)
        .include_endnotes(true)
        .include_comments(true)
        .include_page_number_as_comment(false)
        .build();
    let (tx, rx) = mpsc::channel(32);
    let worker_error_tx = tx.clone();

    // Page iteration performs synchronous ZIP/XML work and image compression,
    // so the complete producer must stay outside Tokio's asynchronous workers.
    let worker = tokio::task::spawn_blocking(move || {
        //
        // Failures travel through the error channel, which logs them with the file path and the
        // classified code once they arrive. Logging them here as well would only duplicate that.
        //
        let document = match DocumentContainer::open(&path, parser_config) {
            Ok(document) => document,
            Err(e) => {
                let _ = tx.blocking_send(Err(ExtractionError::new(
                    classify_document_error(&e),
                    format!("The document could not be read: {e}"),
                ).into()));
                return;
            },
        };
        //
        // The metadata of the document, such as its title, comes in front of its first page. A part
        // further on goes without it.
        //
        let mut metadata_md = document_metadata_to_markdown(document.metadata()).filter(|_| range.first_unit() == 1);
        let pages = match document.iter_pages() {
            Ok(pages) => pages,
            Err(e) => {
                let _ = tx.blocking_send(Err(ExtractionError::new(
                    classify_document_error(&e),
                    format!("The pages of the document could not be read: {e}"),
                ).into()));
                return;
            },
        };

        if tx.blocking_send(Ok(facts_chunk(format, ReadUnit::EstimatedPage, None))).is_err() {
            return;
        }

        let mut number_of_pages = 0;
        let mut number_of_characters = 0;

        // Whether the reader left the part, behind which it only looks whether content follows:
        let mut left_part = false;

        //
        // The last page in front of the part goes ahead of it, as context for the filter, see
        // `filtered_events`. When the document ends before the part, it tells where it ends.
        //
        let mut page_in_front = None;

        //
        // A failing page ends the whole document here, unlike a PDF page: the page iterator gives
        // up for good once it hit an error, so everything behind that page is lost as well. This
        // is why neither failure below reports `PageExtractionFailed`. That code means that a
        // single page is missing while the rest stays usable, and the app would hand the truncated
        // document to the AI on those grounds.
        //
        for page_result in pages {
            let page = match page_result {
                Ok(page) => page,

                // Behind the part, a failure is none of the app's business:
                Err(e) if left_part => {
                    warn!("The document '{path}' could not be read behind the part the app asked for: {e}", path = path.display());
                    return;
                },

                Err(e) => {
                    let _ = tx.blocking_send(Err(ExtractionError::new(
                        classify_document_error(&e),
                        format!("A page of the document could not be read: {e}"),
                    ).into()));
                    return;
                },
            };

            // Of the pages in front of the part, only the last one is converted:
            if range.is_before(page.page_number) {
                page_in_front = Some(page);
                continue;
            }

            if let Some(previous) = page_in_front.take() {
                match previous.to_markdown() {
                    Ok(content) => if tx.blocking_send(Ok(Chunk::new(content, Metadata::Document { page_number: Some(previous.page_number), page_is_exact: false, image: None }))).is_err() {
                        return;
                    },

                    Err(e) => warn!("Page {page_number} of '{path}' could not be converted to read next to a part: {e}", page_number = previous.page_number, path = path.display()),
                }
            }

            if range.is_behind(page.page_number) && !left_part {
                left_part = true;
                if range.reports_missing_text(number_of_pages, number_of_characters) {
                    let _ = tx.blocking_send(Ok(no_text_in_document_notice(number_of_pages)));
                }
            }

            let mut content = match page.to_markdown() {
                Ok(content) => content,

                // Behind the part, a failure is none of the app's business:
                Err(e) if left_part => {
                    warn!("Page {page_number} of '{path}' could not be converted behind the part the app asked for: {e}", page_number = page.page_number, path = path.display());
                    return;
                },

                Err(e) => {
                    let _ = tx.blocking_send(Err(ExtractionError::new(
                        classify_document_error(&e),
                        format!("Page {page_number} of the document could not be converted: {e}", page_number = page.page_number),
                    ).into()));
                    return;
                },
            };

            //
            // Behind the part, the first page with text tells the app that content follows the
            // part, and reading stops there. The filter reads it as context for the end of the
            // part. Its images are of no use to the app.
            //
            if left_part {
                let carries_text = readable_character_count(&content) > 0;
                if tx.blocking_send(Ok(Chunk::new(content, Metadata::Document { page_number: Some(page.page_number), page_is_exact: false, image: None }))).is_err() || carries_text {
                    return;
                }

                continue;
            }

            number_of_pages += 1;
            number_of_characters += readable_character_count(&content);

            if let Some(metadata) = metadata_md.take() {
                content = format!("{metadata}\n\n{content}");
            }
            if tx.blocking_send(Ok(Chunk::new(content, Metadata::Document {
                page_number: Some(page.page_number),
                page_is_exact: false,
                image: None,
            }))).is_err() {
                return;
            }

            for image in page.images.values() {
                let base64_data = image.base64();
                let image_id = format!("{stream_id}-{}-{}", page.page_number, image.id);
                let mut offset = 0;
                let mut segment_index = 0;
                while offset < base64_data.len() {
                    let end = min(offset + IMAGE_SEGMENT_SIZE_IN_CHARS, base64_data.len());
                    let base64_image = Base64Image::new(image_id.clone(), base64_data[offset..end].to_string(), segment_index, end == base64_data.len(), Some(image.media_type.clone()));
                    if tx.blocking_send(Ok(Chunk::new(String::new(), Metadata::Document {
                        page_number: Some(page.page_number),
                        page_is_exact: false,
                        image: Some(base64_image),
                    }))).is_err() {
                        return;
                    }
                    offset = end;
                    segment_index += 1;
                }
            }
        }

        debug!("Extracted {number_of_characters} readable character(s) from {number_of_pages} page(s) of '{path}'.", path = path.display());

        //
        // A document which ends before the part tells where it ends, so the app learns it. The
        // page goes without its content, which the app did not ask for.
        //
        if number_of_pages == 0 && !left_part && let Some(previous) = page_in_front {
            let _ = tx.blocking_send(Ok(Chunk::new(String::new(), Metadata::Document { page_number: Some(previous.page_number), page_is_exact: false, image: None })));
        }

        //
        // Without this marker, a document without any text and a broken extraction both arrive as
        // an empty document, and the AI would answer as if the file had no content at all.
        //
        if !left_part && range.reports_missing_text(number_of_pages, number_of_characters) {
            warn!("No text could be extracted from '{path}': {number_of_pages} page(s).", path = path.display());
            let _ = tx.blocking_send(Ok(no_text_in_document_notice(number_of_pages)));
        }
    });

    tokio::spawn(async move {
        if let Err(e) = worker.await {
            let _ = worker_error_tx.send(Err(ExtractionError::new(
                ExtractionErrorCode::Internal,
                format!("The document parser task failed: {e}"),
            ).into())).await;
        }
    });

    Ok(Box::pin(ReceiverStream::new(rx)))
}

/// The notice that the pages of a document which the reader read hold no text.
fn no_text_in_document_notice(number_of_pages: usize) -> Chunk {
    Chunk::from_error(&ExtractionError::new(
        ExtractionErrorCode::NoTextExtracted,
        format!("No text could be extracted from {number_of_pages} page(s) of the document."),
    ))
}

fn document_metadata_to_markdown(metadata: &DocumentMetadata) -> Option<String> {
    let mut fields = Vec::new();
    push_presentation_metadata_field(&mut fields, "Title", metadata.title.as_deref());
    push_presentation_metadata_field(&mut fields, "Subject", metadata.subject.as_deref());
    push_presentation_metadata_field(&mut fields, "Author", metadata.author.as_deref());
    push_presentation_metadata_field(&mut fields, "Last Modified By", metadata.last_modified_by.as_deref());
    push_presentation_metadata_field(&mut fields, "Description", metadata.description.as_deref());
    if !metadata.keywords.is_empty() {
        fields.push(format!("Keywords: {}", sanitize_presentation_metadata_value(&metadata.keywords.join("; "))));
    }
    push_presentation_metadata_field(&mut fields, "Created", metadata.created_at.as_deref());
    push_presentation_metadata_field(&mut fields, "Modified", metadata.modified_at.as_deref());

    //
    // The custom properties of the document are left out. Most of them are internal properties of
    // document libraries such as SharePoint, e.g., content type and document ids, which tell the
    // AI nothing and would only add noise to the first chunk, where the search finds them. A
    // sensitivity label, which does matter, consists of several such properties and needs reading
    // of its own.
    //
    if fields.is_empty() { None } else { Some(format!("<!-- Document Metadata\n{}\n-->", fields.join("\n"))) }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::file_data::test_support::{assert_noisy_image_arrived, embedded_image_of, events_of_part, noisy_png, relationships_to_image, summary_of, unit, unit_texts_of, write_word_document_with_parts, write_word_file};

    /// A Word file does not know how many pages it holds, so a part reads on to the next page with
    /// text, which tells that more follows, without passing it on.
    #[tokio::test]
    async fn a_range_of_estimated_pages_tells_whether_more_follows() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("report.docx");
        write_word_file(&path, "Jahresbericht", &["Ärger ß €", "é ø ş ł", "ж 日本 한"]);

        let events = events_of_part(&path, |query| {
            query.from = unit(2);
            query.to = unit(2);
        }).await;

        assert_eq!(summary_of(&events), vec![
            "Facts docx estimated_page null",
            "Page 2",
            "PartEnd complete=true resume=null more=true last=null",
        ]);

        let texts = unit_texts_of(&events);
        assert!(texts[0].contains("é ø ş ł") && !texts[0].contains("Jahresbericht"), "got: {texts:?}");

        let events = events_of_part(&path, |query| query.to = unit(1)).await;
        assert!(unit_texts_of(&events)[0].contains("Jahresbericht"), "the title belongs in front of the first page: {events:?}");

        let events = events_of_part(&path, |query| query.from = unit(3)).await;
        assert_eq!(summary_of(&events), vec!["Facts docx estimated_page null", "Page 3", "PartEnd complete=true resume=null more=false last=3"]);

        let events = events_of_part(&path, |query| query.from = unit(5)).await;
        assert_eq!(summary_of(&events), vec!["Facts docx estimated_page null", "Error RANGE_OUT_OF_BOUNDS", "PartEnd complete=true resume=null more=false last=3"]);
    }

    /// The metadata comment in front of the first page keeps what tells the AI about the document,
    /// but none of its custom properties: content type and document ids of a library such as
    /// SharePoint would only add noise to the first chunk.
    #[test]
    fn the_custom_properties_of_a_document_stay_out_of_its_metadata() {
        let metadata = DocumentMetadata {
            title: Some("REST API".to_string()),
            custom: std::collections::BTreeMap::from([
                ("ContentTypeId".to_string(), "0x0101002586".to_string()),
                ("Order".to_string(), "48800".to_string()),
            ]),
            ..DocumentMetadata::default()
        };

        let comment = document_metadata_to_markdown(&metadata).expect("the title makes a comment");
        assert!(comment.contains("Title: REST API"), "got: {comment}");
        assert!(!comment.contains("Custom") && !comment.contains("48800"), "got: {comment}");
    }

    #[tokio::test]
    async fn an_image_of_a_word_file_arrives_only_when_the_app_asks_for_images() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("report.docx");
        let body = r#"<w:p><w:r><w:t>Ärger ß €</w:t></w:r></w:p><w:p><w:r><w:drawing><a:blip xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" r:embed="rId1"/></w:drawing></w:r></w:p>"#;
        write_word_document_with_parts(&path, "Bericht", body, &[
            ("word/_rels/document.xml.rels", relationships_to_image("media/image1.png").as_bytes()),
            ("word/media/image1.png", &noisy_png()),
        ]);

        let embedded = embedded_image_of(&path, true).await.expect("the image must arrive");
        assert_noisy_image_arrived(&embedded, Some("image/jpeg"));
        assert!(embedded_image_of(&path, false).await.is_none());
    }

    /// A failure of the file system keeps its own code, and a failure of an image says nothing about
    /// the document.
    #[test]
    fn the_failures_of_the_document_reader_get_their_codes() {
        let not_found = std::io::Error::from(std::io::ErrorKind::NotFound);
        assert_eq!(classify_document_error(&DocumentError::Io(not_found)), ExtractionErrorCode::FileNotFound);

        let timed_out = std::io::Error::from(std::io::ErrorKind::TimedOut);
        assert_eq!(classify_document_error(&DocumentError::Io(timed_out)), ExtractionErrorCode::FileNotReadable);
        assert_eq!(classify_document_error(&DocumentError::MissingPart("content.xml".to_string())), ExtractionErrorCode::NotAValidDocument);
        assert_eq!(classify_document_error(&DocumentError::ImageConversion("broken".to_string())), ExtractionErrorCode::Internal);
    }
}