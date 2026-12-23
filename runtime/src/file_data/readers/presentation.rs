//! Reading PowerPoint and OpenDocument presentations slide by slide as Markdown.

use std::cmp::min;
use std::path::Path;
use crate::file_data::chunk::{Base64Image, Chunk, ChunkStream, IMAGE_SEGMENT_SIZE_IN_CHARS, Metadata, readable_character_count_outside_comments, ReadUnit, Result};
use crate::file_data::error::{classify_io_error, ExtractionError, ExtractionErrorCode};
use crate::file_data::range::{facts_chunk, ReadRange};
use log::{debug, error, warn};
use pptx_to_md::{DiagnosticSeverity, Error as PresentationError, ImageHandlingMode, MarkdownOptions, ParserConfig, PptxContainer, PresentationContainer, PresentationFormat, PresentationMetadata, ReadingOrder, Slide};
use tokio::sync::mpsc;
use tokio_stream::wrappers::ReceiverStream;

/// Classifies a failure of the presentation reader. Same reasoning as for documents, see
/// `classify_document_error`.
pub(in crate::file_data) fn classify_presentation_error(error: &PresentationError) -> ExtractionErrorCode {
    match error {
        PresentationError::Io(io_error) => classify_io_error(io_error),

        PresentationError::Zip(_)
        | PresentationError::Xml { .. }
        | PresentationError::Utf8(_)
        | PresentationError::ParseError(_)
        | PresentationError::SlideNotFound
        | PresentationError::RelationshipNotFound => ExtractionErrorCode::NotAValidDocument,

        _ => ExtractionErrorCode::Internal,
    }
}

/// A presentation which is open for reading.
pub(in crate::file_data) enum OpenPresentation {
    /// A PowerPoint file keeps every slide in a part of its own, so a part of the presentation skips
    /// the slides in front of it unread.
    Pptx(PptxContainer),

    /// An OpenDocument presentation keeps all slides in one part, which the reader parses as a
    /// whole anyway.
    Odp(PresentationContainer),
}

/// Opens a presentation, whose slides the reader reads one after another.
pub(in crate::file_data) fn open_presentation(path: &Path, format: PresentationFormat, parser_config: ParserConfig) -> std::result::Result<OpenPresentation, ExtractionError> {
    let presentation = match format {
        PresentationFormat::Pptx => PptxContainer::open(path, parser_config).map(OpenPresentation::Pptx),
        _ => PresentationContainer::open_as(path, parser_config, format).map(OpenPresentation::Odp),
    };

    presentation.map_err(|e| ExtractionError::new(
        classify_presentation_error(&e),
        format!("The presentation could not be read: {e}"),
    ))
}

impl OpenPresentation {
    fn metadata(&self) -> &PresentationMetadata {
        match self {
            OpenPresentation::Pptx(container) => container.metadata(),
            OpenPresentation::Odp(container) => container.metadata(),
        }
    }

    /// The number of the last slide, where the reader knows it before reading the slides. The
    /// slides of a PowerPoint file are numbered by the names of their parts.
    pub(in crate::file_data) fn slide_count(&self) -> Option<usize> {
        match self {
            OpenPresentation::Pptx(container) => Some(container.slide_paths.iter().map(|path| slide_number_of(path)).max().unwrap_or(0)),
            OpenPresentation::Odp(_) => None,
        }
    }

    /// The slides of the part of the presentation, in order. A PowerPoint file yields only the
    /// slides of the part, and the slides right in front of it and behind it, which the filter
    /// reads as context, see `filtered_events`. An OpenDocument presentation yields them all.
    pub(in crate::file_data) fn slides(&mut self, range: &ReadRange) -> Box<dyn Iterator<Item = std::result::Result<Slide, PresentationError>> + '_> {
        match self {
            OpenPresentation::Pptx(container) => {
                let paths: Vec<String> = container.slide_paths.iter()
                    .filter(|path| !range.is_before(slide_number_of(path) + 1) && !range.is_behind(slide_number_of(path).saturating_sub(1)))
                    .cloned()
                    .collect();

                Box::new(paths.into_iter().filter_map(|path| container.load_slide(&path).transpose()))
            },

            OpenPresentation::Odp(container) => Box::new(container.iter_slides()),
        }
    }
}

/// The number of a slide of a PowerPoint file, as its reader numbers it: by the name of its part.
fn slide_number_of(path: &str) -> usize {
    Slide::extract_slide_number(path).map_or(0, |number| number as usize)
}

pub(in crate::file_data) async fn stream_presentation(file_path: &str, extract_images: bool, format: PresentationFormat, stream_id: &str, range: &ReadRange) -> Result<ChunkStream> {
    let path = Path::new(file_path).to_owned();
    let stream_id = stream_id.to_owned();
    let range = range.clone();

    // The path itself is moved into the task which opens the presentation, so the diagnostics of
    // the worker below keep their own copy:
    let log_path = file_path.to_owned();

    let parser_config = ParserConfig::builder()
        .extract_images(extract_images)
        .compress_images(true)
        .quality(75)
        .image_handling_mode(ImageHandlingMode::Manually)
        .include_presentation_metadata(true)
        .build();

    let markdown_options = MarkdownOptions {
        reading_order: ReadingOrder::Spatial,
        include_slide_number_as_comment: true,
        include_speaker_notes: true,
        include_comments: true,
        render_unsupported_comments: true,
    };

    let mut streamer = tokio::task::spawn_blocking(move || open_presentation(&path, format, parser_config)).await??;

    let (tx, rx) = mpsc::channel(32);
    let worker_error_tx = tx.clone();

    // Slide iteration performs synchronous ZIP/XML work and image compression,
    // so the complete producer must stay outside Tokio's asynchronous workers.
    let worker = tokio::task::spawn_blocking(move || {
        let format_name = if matches!(streamer, OpenPresentation::Pptx(_)) { "pptx" } else { "odp" };
        if tx.blocking_send(Ok(facts_chunk(format_name, ReadUnit::Slide, streamer.slide_count()))).is_err() {
            return;
        }

        //
        // The metadata of the presentation, such as its title, comes in front of its first slide. A
        // part further on goes without it.
        //
        let mut metadata_md = presentation_metadata_to_markdown(streamer.metadata()).filter(|_| range.first_unit() == 1);
        let mut number_of_slides = 0;
        let mut number_of_characters = 0;

        // Whether the reader left the part, behind which it only looks whether content follows:
        let mut left_part = false;

        //
        // The last slide in front of the part goes ahead of it, as context for the filter, see
        // `filtered_events`. When the presentation ends before the part, it tells where it ends.
        //
        let mut slide_in_front: Option<Slide> = None;

        for slide_result in streamer.slides(&range) {
            let slide = match slide_result {
                Ok(slide) => slide,

                // Behind the part, a failure is none of the app's business:
                Err(e) if left_part => {
                    warn!("The presentation '{log_path}' could not be read behind the part the app asked for: {e}");
                    return;
                },

                Err(e) => {
                    let _ = tx.blocking_send(Err(ExtractionError::new(
                        classify_presentation_error(&e),
                        format!("A slide of the presentation could not be read: {e}"),
                    ).into()));
                    return;
                },
            };

            // Of the slides in front of the part, only the last one is converted:
            let slide_number = slide.slide_number as usize;
            if range.is_before(slide_number) {
                slide_in_front = Some(slide);
                continue;
            }

            if let Some(previous) = slide_in_front.take() {
                match previous.to_markdown(&markdown_options) {
                    Ok(content) => if tx.blocking_send(Ok(Chunk::new(content, Metadata::Presentation { slide_number: previous.slide_number, image: None }))).is_err() {
                        return;
                    },

                    Err(e) => warn!("Slide {slide_number} of '{log_path}' could not be converted to read next to a part: {e}", slide_number = previous.slide_number),
                }
            }

            if range.is_behind(slide_number) && !left_part {
                left_part = true;
                if range.reports_missing_text(number_of_slides, number_of_characters) {
                    let _ = tx.blocking_send(Ok(no_text_in_presentation_notice(number_of_slides)));
                }
            }

            for diagnostic in &slide.diagnostics {
                let source = diagnostic.source.as_deref().unwrap_or("presentation");
                match diagnostic.severity {
                    DiagnosticSeverity::Warning => warn!(
                        "Presentation slide {} warning in '{}': {}",
                        slide.slide_number,
                        source,
                        diagnostic.message
                    ),
                    DiagnosticSeverity::Error => error!(
                        "Presentation slide {} error in '{}': {}",
                        slide.slide_number,
                        source,
                        diagnostic.message
                    ),
                }
            }

            let mut content = match slide.to_markdown(&markdown_options) {
                Ok(content) => content,

                // Behind the part, a failure is none of the app's business:
                Err(e) if left_part => {
                    warn!("Slide {slide_number} of '{log_path}' could not be converted behind the part the app asked for: {e}", slide_number = slide.slide_number);
                    return;
                },

                Err(e) => {
                    let _ = tx.blocking_send(Err(ExtractionError::new(
                        classify_presentation_error(&e),
                        format!("Slide {slide_number} of the presentation could not be converted: {e}", slide_number = slide.slide_number),
                    ).into()));
                    return;
                },
            };

            //
            // Behind the part, the first slide with text tells the app that content follows the
            // part, and reading stops there. The filter reads it as context for the end of the
            // part. Its images are of no use to the app.
            //
            if left_part {
                let carries_text = readable_character_count_outside_comments(&content) > 0;
                if tx.blocking_send(Ok(Chunk::new(content, Metadata::Presentation { slide_number: slide.slide_number, image: None }))).is_err() || carries_text {
                    return;
                }

                continue;
            }

            //
            // Counted here, before the metadata of the presentation is put in front of the first
            // slide: its title and author belong to the file, not to the slides, and a deck of
            // scanned images would look readable through them alone.
            //
            number_of_slides += 1;
            number_of_characters += readable_character_count_outside_comments(&content);

            if let Some(metadata) = metadata_md.take() {
                content = format!("{metadata}\n\n{content}");
            }

            let chunk = Chunk::new(
                content,
                Metadata::Presentation {
                    slide_number: slide.slide_number,
                    image: None,
                }
            );

            if tx.blocking_send(Ok(chunk)).is_err() {
                return;
            }

            if let Some(images) = slide.load_images_manually() {
                for image in images.iter() {
                    //
                    // The image ID carries the stream it belongs to, exactly like the document
                    // route does above. The app removes the segments of a finished extraction by
                    // that prefix, so an ID without it would stay in memory forever:
                    //
                    let image_id = format!("{stream_id}-{}-{}", slide.slide_number, image.img_ref.id);
                    let base64_data = &image.base64_content;
                    let total_length = base64_data.len();
                    let mut offset = 0;
                    let mut segment_index = 0;

                    while offset < total_length {
                        let end = min(offset + IMAGE_SEGMENT_SIZE_IN_CHARS, total_length);
                        let segment_content = &base64_data[offset..end];
                        let is_end = end == total_length;

                        let base64_image = Base64Image::new(
                        image_id.clone(),
                        segment_content.to_string(),
                        segment_index,
                        is_end,
                        None,
                        );

                        let chunk = Chunk::new(
                            String::new(),
                            Metadata::Presentation {
                                slide_number: slide.slide_number,
                                image: Some(base64_image),
                            }
                        );

                        if tx.blocking_send(Ok(chunk)).is_err() {
                            return;
                        }

                        offset = end;
                        segment_index += 1;
                    }
                }
            }
        }

        debug!("Extracted {number_of_characters} readable character(s) from {number_of_slides} slide(s) of '{log_path}'.");

        //
        // A presentation which ends before the part tells where it ends, so the app learns it. The
        // slide goes without its content, which the app did not ask for.
        //
        if number_of_slides == 0 && !left_part && let Some(previous) = slide_in_front {
            let _ = tx.blocking_send(Ok(Chunk::new(String::new(), Metadata::Presentation { slide_number: previous.slide_number, image: None })));
        }

        //
        // Without this marker, a presentation of nothing but pictures arrives as a row of slide
        // number comments, and the AI would answer as if that were the content of the file.
        //
        if !left_part && range.reports_missing_text(number_of_slides, number_of_characters) {
            warn!("No text could be extracted from '{log_path}': {number_of_slides} slide(s). The presentation may consist of images only.");
            let _ = tx.blocking_send(Ok(no_text_in_presentation_notice(number_of_slides)));
        }
    });

    tokio::spawn(async move {
        if let Err(e) = worker.await {
            let _ = worker_error_tx.send(Err(format!("Presentation parser task failed: {e}").into())).await;
        }
    });

    Ok(Box::pin(ReceiverStream::new(rx)))
}

/// The notice that the slides of a presentation which the reader read hold no text.
fn no_text_in_presentation_notice(number_of_slides: usize) -> Chunk {
    Chunk::from_error(&ExtractionError::new(
        ExtractionErrorCode::NoTextExtracted,
        format!("No text could be extracted from {number_of_slides} slide(s). The presentation may consist of images only."),
    ))
}

fn presentation_metadata_to_markdown(metadata: &PresentationMetadata) -> Option<String> {
    let mut fields = Vec::new();
    push_presentation_metadata_field(&mut fields, "Title", metadata.title.as_deref());
    push_presentation_metadata_field(&mut fields, "Author", metadata.author.as_deref());
    push_presentation_metadata_field(&mut fields, "Last Modified By", metadata.last_modified_by.as_deref());
    push_presentation_metadata_field(&mut fields, "Subject", metadata.subject.as_deref());
    push_presentation_metadata_field(&mut fields, "Description", metadata.description.as_deref());
    if !metadata.keywords.is_empty() {
        fields.push(format!(
            "Keywords: {}",
            sanitize_presentation_metadata_value(&metadata.keywords.join("; "))
        ));
    }
    push_presentation_metadata_field(&mut fields, "Created", metadata.created_at.as_deref());
    push_presentation_metadata_field(&mut fields, "Modified", metadata.modified_at.as_deref());

    if fields.is_empty() {
        None
    } else {
        Some(format!(
            "<!-- Presentation Metadata\n{}\n-->",
            fields.join("\n")
        ))
    }
}

pub(crate) fn push_presentation_metadata_field(fields: &mut Vec<String>, label: &str, value: Option<&str>) {
    if let Some(value) = value {
        fields.push(format!(
            "{label}: {}",
            sanitize_presentation_metadata_value(value)
        ));
    }
}

pub(super) fn sanitize_presentation_metadata_value(value: &str) -> String {
    value
        .split_whitespace()
        .collect::<Vec<_>>()
        .join(" ")
        .replace("--", "&#45;&#45;")
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::file_data::test_support::{assert_noisy_image_arrived, embedded_image_of, events_of_part, noisy_png, relationships_to_image, slide_shape, summary_of, unit, unit_texts_of, write_open_document_presentation, write_presentation, write_presentation_with_parts};

    /// A presentation knows how many slides it holds, so a part reads its own slides only, and the
    /// title of the presentation comes with the first slide alone.
    #[tokio::test]
    async fn a_range_of_slides_reads_its_own_slides_only() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("deck.pptx");
        write_presentation(&path, "Quartalsbericht", &["Ärger ß €", "é ø ş ł", "ж 日本 한", "a\u{0308}"]);

        let events = events_of_part(&path, |query| {
            query.from = unit(2);
            query.to = unit(3);
        }).await;

        assert_eq!(summary_of(&events), vec![
            "Facts pptx slide 4",
            "Slide 2",
            "Slide 3",
            "PartEnd complete=true resume=null more=true last=4",
        ]);

        let texts = unit_texts_of(&events);
        assert!(texts[0].contains("é ø ş ł") && texts[1].contains("ж 日本 한"), "got: {texts:?}");
        assert!(texts.iter().all(|text| !text.contains("Quartalsbericht")), "the title belongs in front of the first slide: {texts:?}");

        let events = events_of_part(&path, |query| query.to = unit(1)).await;
        assert_eq!(summary_of(&events), vec!["Facts pptx slide 4", "Slide 1", "PartEnd complete=true resume=null more=true last=4"]);
        assert!(unit_texts_of(&events)[0].contains("Quartalsbericht"), "got: {events:?}");

        let events = events_of_part(&path, |query| query.from = unit(4)).await;
        assert_eq!(summary_of(&events), vec!["Facts pptx slide 4", "Slide 4", "PartEnd complete=true resume=null more=false last=4"]);
        assert!(unit_texts_of(&events)[0].contains("a\u{0308}"), "got: {events:?}");

        let events = events_of_part(&path, |query| query.from = unit(6)).await;
        assert_eq!(summary_of(&events), vec!["Facts pptx slide 4", "Error RANGE_OUT_OF_BOUNDS", "PartEnd complete=true resume=null more=false last=4"]);
    }

    /// Only a line or a row heads what follows it: a part of a presentation which asks for the
    /// first line gets no slide in front of its own, neither the first one nor the one the filter
    /// reads ahead of the part.
    #[tokio::test]
    async fn a_range_of_slides_brings_no_first_line_along() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("deck.pptx");
        write_presentation(&path, "Quartalsbericht", &["Ärger ß €", "é ø ş ł", "ж 日本 한", "a\u{0308}"]);

        let events = events_of_part(&path, |query| {
            query.from = unit(3);
            query.to = unit(3);
            query.with_first_line = true;
        }).await;

        assert_eq!(summary_of(&events), vec!["Facts pptx slide 4", "Slide 3", "PartEnd complete=true resume=null more=true last=4"]);
        assert!(unit_texts_of(&events)[0].contains("ж 日本 한"), "got: {events:?}");
    }

    /// An OpenDocument presentation does not tell how many slides it holds before they are read, so
    /// a part reads on to the next slide with text, and a part behind its end learns where it ends.
    #[tokio::test]
    async fn a_range_of_slides_of_an_open_document_presentation_tells_whether_more_follows() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("deck.odp");
        write_open_document_presentation(&path, &["Ärger ß €", "é ø ş ł", "ж 日本 한"]);

        let events = events_of_part(&path, |query| query.to = unit(1)).await;
        assert_eq!(summary_of(&events), vec!["Facts odp slide null", "Slide 1", "PartEnd complete=true resume=null more=true last=null"]);
        assert!(unit_texts_of(&events)[0].contains("Ärger ß €"), "got: {events:?}");

        let events = events_of_part(&path, |query| query.from = unit(3)).await;
        assert_eq!(summary_of(&events), vec!["Facts odp slide null", "Slide 3", "PartEnd complete=true resume=null more=false last=3"]);

        let events = events_of_part(&path, |query| query.from = unit(5)).await;
        assert_eq!(summary_of(&events), vec!["Facts odp slide null", "Error RANGE_OUT_OF_BOUNDS", "PartEnd complete=true resume=null more=false last=3"]);
    }

    #[tokio::test]
    async fn an_image_of_a_presentation_arrives_only_when_the_app_asks_for_images() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("deck.pptx");
        let picture = r#"<p:pic><p:nvPicPr><p:cNvPr id="3" name="Bild"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" r:embed="rId1"/></p:blipFill><p:spPr><a:xfrm><a:off x="0" y="900"/><a:ext cx="100" cy="100"/></a:xfrm></p:spPr></p:pic>"#;
        write_presentation_with_parts(&path, "Bericht", &[format!("{}{picture}", slide_shape(2, "Ärger ß €", false))], &[
            ("ppt/slides/_rels/slide1.xml.rels", relationships_to_image("../media/image1.png").as_bytes()),
            ("ppt/media/image1.png", &noisy_png()),
        ]);

        let embedded = embedded_image_of(&path, true).await.expect("the image must arrive");
        assert_noisy_image_arrived(&embedded, None);
        assert!(embedded_image_of(&path, false).await.is_none());
    }

    /// A failure of the file system keeps its own code, and a failure of an image says nothing about
    /// the presentation.
    #[test]
    fn the_failures_of_the_presentation_reader_get_their_codes() {
        let not_found = std::io::Error::from(std::io::ErrorKind::NotFound);
        assert_eq!(classify_presentation_error(&PresentationError::Io(not_found)), ExtractionErrorCode::FileNotFound);
        assert_eq!(classify_presentation_error(&PresentationError::SlideNotFound), ExtractionErrorCode::NotAValidDocument);
        assert_eq!(classify_presentation_error(&PresentationError::ImageNotFound), ExtractionErrorCode::Internal);
    }
}