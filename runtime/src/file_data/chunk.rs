//! The chunks every reader yields, and counting and cutting their text.

use std::pin::Pin;
use crate::file_data::error::{ExtractionError, ExtractionErrorCode};
use crate::file_data::formulas::{DefinedName, RowFormulas, SheetFormulas};
use crate::prompt_injection::Finding as PromptInjectionFinding;
use futures::Stream;
use serde::Serialize;
use tokenizers::tokenizer::Tokenizer;

#[derive(Debug, Serialize)]
pub struct Chunk {
    pub content: String,
    pub stream_id: String,
    pub metadata: Metadata,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub token_count: Option<usize>,

    /// The formulas of a row of a workbook, on their way through the runtime. The app receives the ones
    /// of all rows together, see `Metadata::Formulas`.
    #[serde(skip)]
    pub(super) formulas: Option<Box<RowFormulas>>,
}

impl Chunk {
    pub fn new(content: String, metadata: Metadata) -> Self {
        Chunk { content, stream_id: String::new(), metadata, token_count: None, formulas: None }
    }

    /// Creates a chunk which reports a failed extraction. Errors travel through the same
    /// schema as content chunks, so the .NET app is able to deserialize and surface them
    /// instead of silently treating a failure as empty file content.
    pub fn from_error(error: &ExtractionError) -> Self {
        Chunk::new(String::new(), Metadata::Error {
            code: error.code,
            message: error.message.clone(),
            page_number: error.page_number,
            detected_format: error.detected_format.clone(),
        })
    }

    pub fn set_stream_id(&mut self, stream_id: &str) { self.stream_id = stream_id.to_string(); }

    pub fn set_token_count(&mut self, tokenizer: &Tokenizer) -> std::result::Result<(), String> {
        self.token_count = Some(crate::tokenizer::get_segment_token_count(tokenizer, &self.content)?);
        Ok(())
    }

    /// Whether this chunk's content is prose a prompt injection could hide in.
    ///
    /// Image chunks carry base64 data, which must never reach the filter: it is not text, and
    /// the encoded-carrier scan would treat a photo as one enormous carrier. Chunks that only
    /// announce an error or an image carry nothing to filter either.
    pub(super) fn carries_filterable_text(&self) -> bool {
        !matches!(
            self.metadata,
            Metadata::Image { .. }
                | Metadata::Error { .. }
                | Metadata::PromptInjection { .. }
                | Metadata::Facts { .. }
                | Metadata::Formulas { .. }
                | Metadata::PartEnd { .. }
                | Metadata::Document { image: Some(_), .. }
                | Metadata::Presentation { image: Some(_), .. }
        )
    }

    /// Splits an oversized chunk into segments the embedding side can still handle.
    ///
    /// Only prose is split. Everything the filter leaves untouched -- image data, error notices --
    /// is passed on whole: cutting base64 in half would corrupt it, which is exactly the set
    /// `carries_filterable_text` describes.
    ///
    /// The formulas of a row go along with its last segment, so that a part which ends inside a long
    /// row leaves them to the one which reads on there.
    pub(super) fn into_bounded_text_segments(mut self) -> Vec<Self> {
        if !self.carries_filterable_text() {
            return vec![self];
        }

        let ranges = bounded_text_segment_ranges(&self.content);
        if ranges.len() == 1 {
            return vec![self];
        }

        let formulas = self.formulas.take();
        let mut segments: Vec<Self> = ranges
            .into_iter()
            .map(|(start, end)| {
                let mut segment = Chunk::new(self.content[start..end].to_string(), self.metadata.clone());
                segment.stream_id = self.stream_id.clone();
                segment
            })
            .collect();

        if let Some(last) = segments.last_mut() {
            last.formulas = formulas;
        }

        segments
    }
}

#[derive(Clone, Debug, Serialize)]
pub enum Metadata {
    Text {
        line_number: usize
    },
    
    Pdf {
        page_number: usize
    },
    
    Spreadsheet {
        sheet_name: String,
        row_number: usize,
    },
    
    Document {
        page_number: Option<usize>,

        /// Whether the page is one the file itself knows, such as a page of a OneNote section. The
        /// pages of a Word or OpenDocument file are only estimated from its page breaks, since such
        /// a file carries no fixed layout. The app tells the AI which of the two it reads.
        page_is_exact: bool,

        image: Option<Base64Image>,
    },

    Image {},
    
    Presentation {
        slide_number: u32,
        image: Option<Base64Image>,
    },

    Error {
        code: ExtractionErrorCode,
        message: String,
        page_number: Option<usize>,
        detected_format: Option<String>,
    },

    /// Reports that suspected prompt injections were filtered out of this document.
    ///
    /// This is a notice, not a failure: the document was read and the content around the
    /// filtered passages is intact. It travels as its own metadata variant rather than as an
    /// `ExtractionErrorCode`, because the app needs the findings themselves to tell the user
    /// what was removed, and a code carries no payload.
    PromptInjection {
        findings: Vec<PromptInjectionFinding>,

        /// How many passages were filtered. Can exceed the number of findings, which is
        /// capped, so the user still learns the true extent of the filtering.
        redacted_count: usize,
    },

    /// What the app learns about a file ahead of its content, so it can tell the AI how far the file
    /// goes and which part to read. Sent only when the app asks for it, see `ExtractDataQuery::with_facts`:
    /// an app which does not know this variant would take it for content.
    Facts {
        /// The format the runtime reads the file as, such as `csv`.
        format: String,

        /// What a range of the file counts, see `ReadUnit`.
        unit: ReadUnit,

        /// How many units the file holds, i.e., the number of its last unit, where the runtime knows
        /// that without reading the file to its end, as for the pages of a PDF. A reader which knows
        /// it stops at the end of the part.
        unit_count: Option<usize>,

        /// The names of the sheets of a workbook, as the prompt-injection filter left them.
        sheet_names: Option<Vec<String>>,
    },

    /// The formulas of the rows of a workbook which the app received, behind the last one of them. Sent
    /// only when the app asks for them, see `ExtractDataQuery::with_formulas`, and only when these rows
    /// hold any.
    Formulas {
        sheets: Vec<SheetFormulas>,

        /// The names which the formulas use, and those which stand behind these names in turn.
        names: Vec<DefinedName>,
    },

    /// Ends a part of a file, when the app asks for the facts, and tells the app how to go on.
    PartEnd {
        /// Whether the app received all of the part it asked for. When reading stopped at its
        /// character limit before, the part goes on at `resume_unit`.
        is_complete: bool,

        /// The unit at which the part goes on, when it is not complete. The app asks for the rest of
        /// the part from there, and leaves out what it received of that unit already, see
        /// `ExtractDataQuery::skip_characters`. `None` for a file without units, where the rest starts
        /// behind the characters the app received.
        resume_unit: Option<usize>,

        /// The sheet of a workbook in which the part goes on, by the name the facts give it, or
        /// `None` for any other file. Each sheet numbers its rows from 1, so the unit alone does not
        /// tell where a part which stopped at the end of one sheet goes on.
        resume_sheet: Option<String>,

        /// Whether the file holds more content behind what the app received, inside the part or
        /// behind it.
        more_follows: bool,

        /// The last unit of the file, once the runtime knows it: from the facts about the file, or
        /// once it read the file to its end.
        last_unit: Option<usize>,
    },
}

/// What the units of a range of a file count, which depends on its format.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Serialize)]
#[serde(rename_all = "snake_case")]
pub enum ReadUnit {
    /// The lines of a text, such as a CSV file or source code.
    Line,

    /// The pages of a PDF file or of a OneNote section.
    Page,

    /// The pages of a document such as a Word file, which the runtime estimates: the layout of a
    /// page depends on the program which shows the document.
    EstimatedPage,

    /// The slides of a presentation.
    Slide,

    /// The rows of a sheet of a workbook, numbered as the spreadsheet program numbers them.
    Row,

    /// A file without units, such as a web page, where a part can only start behind a number of
    /// characters, see `ExtractDataQuery::skip_characters`.
    Character,
}

#[derive(Clone, Debug, Serialize)]
pub struct Base64Image {
    pub id: String,
    pub content: String,
    pub segment: usize,
    pub is_end: bool,
    pub media_type: Option<String>,
}

impl Base64Image {
    pub(super) fn new(id: String, content: String, segment: usize, is_end: bool, media_type: Option<String>) -> Self {
        Self { id, content, segment, is_end, media_type }
    }
}

pub(super) const IMAGE_SEGMENT_SIZE_IN_CHARS: usize = 8_192; // equivalent to ~ 5500 token

pub(super) const MAX_TEXT_SEGMENT_LENGTH_IN_CHARS: usize = 100_000;

pub(super) type Result<T> = std::result::Result<T, Box<dyn std::error::Error + Send + Sync>>;
pub(super) type ChunkStream = Pin<Box<dyn Stream<Item = Result<Chunk>> + Send>>;

/// Whether a text holds a character other than whitespace.
pub(super) fn contains_readable_text(text: &str) -> bool {
    text.chars().any(|character| !character.is_whitespace())
}

/// Whether the app misses a part of the document without this chunk: readable text, or an image.
///
/// Failures and notices tell something about the document, but are no part of it.
pub(super) fn carries_content(chunk: &Chunk) -> bool {
    match chunk.metadata {
        Metadata::Error { .. } | Metadata::PromptInjection { .. } | Metadata::Facts { .. } | Metadata::Formulas { .. } | Metadata::PartEnd { .. } => false,
        _ if chunk.carries_filterable_text() => contains_readable_text(&chunk.content),
        _ => true,
    }
}

/// Counts the characters of a text which carry meaning for an embedding.
///
/// Whitespace says nothing, so the readers ask for this count instead of the length of their
/// output: a page which is left with nothing but blank lines is a page without text. Counting
/// the raw length would report a document of scanned images as readable, hand the whitespace to
/// the embedding provider, and leave the user without any hint that the file was never read.
pub(super) fn readable_character_count(text: &str) -> usize {
    text.chars().filter(|character| !character.is_whitespace()).count()
}

/// Counts the readable characters of content whose reader marks the structure it found with HTML
/// comments.
///
/// The presentation reader notes every slide number that way, which means a deck of scanned
/// slides consists of nothing but those markers. They are ours, not the author's, so they must
/// not make such a file look readable.
///
/// Only the readers which add markers of their own use this. In a file the user wrote, a comment
/// is their own text and counts like every other character.
pub(super) fn readable_character_count_outside_comments(text: &str) -> usize {
    const COMMENT_START: &str = "<!--";
    const COMMENT_END: &str = "-->";

    let mut count = 0;
    let mut remaining = text;

    loop {
        let (before_comment, rest) = match remaining.find(COMMENT_START) {
            Some(index) => (&remaining[..index], &remaining[index + COMMENT_START.len()..]),
            None => return count + readable_character_count(remaining),
        };

        count += readable_character_count(before_comment);

        //
        // An unterminated comment swallows the rest of the text, exactly as a Markdown reader
        // would render it: everything behind it is comment and therefore says nothing.
        //
        remaining = match rest.find(COMMENT_END) {
            Some(index) => &rest[index + COMMENT_END.len()..],
            None => return count,
        };
    }
}

/// Splits content into ranges no longer than the segment limit, cutting on character boundaries.
pub(super) fn bounded_text_segment_ranges(content: &str) -> Vec<(usize, usize)> {
    let mut ranges = Vec::new();
    let mut start = 0;

    while start < content.len() {
        let remaining = &content[start..];
        let Some(maximum_end_offset) = remaining
            .char_indices()
            .nth(MAX_TEXT_SEGMENT_LENGTH_IN_CHARS)
            .map(|(index, _)| index)
        else {
            ranges.push((start, content.len()));
            break;
        };

        let end = start + maximum_end_offset;
        ranges.push((start, end));
        start = end;
    }

    if ranges.is_empty() {
        ranges.push((0, 0));
    }

    ranges
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::Arc;
    use crate::file_data::formulas::{CellFormula, CellPosition, FormulaSource};

    /// Base64 image data must never reach the prompt-injection filter. It is not prose, and
    /// the filter's encoded-carrier scan would treat a photo as one enormous carrier and
    /// replace it with a marker, destroying the image.
    #[test]
    fn image_chunks_are_kept_away_from_the_filter() {
        let image = Chunk::new("iVBORw0KGgo".to_string(), Metadata::Image {});
        assert!(!image.carries_filterable_text());

        let base64_image = Base64Image::new("id".to_string(), "data".to_string(), 0, true, None);
        let slide_image = Chunk::new(String::new(), Metadata::Presentation {
            slide_number: 1,
            image: Some(base64_image),
        });

        assert!(!slide_image.carries_filterable_text());
    }

    #[test]
    fn text_chunks_go_through_the_filter() {
        let page = Chunk::new("Some page text.".to_string(), Metadata::Pdf { page_number: 1 });
        assert!(page.carries_filterable_text());

        let line = Chunk::new("Some line.".to_string(), Metadata::Text { line_number: 1 });
        assert!(line.carries_filterable_text());

        let row = Chunk::new("a,b,c".to_string(), Metadata::Spreadsheet {
            sheet_name: "Sheet1".to_string(),
            row_number: 1,
        });

        assert!(row.carries_filterable_text());
    }

    /// A slide's Markdown is text even though the same metadata variant also carries images.
    #[test]
    fn slide_text_without_an_image_goes_through_the_filter() {
        let slide = Chunk::new("# Slide title".to_string(), Metadata::Presentation {
            slide_number: 1,
            image: None,
        });

        assert!(slide.carries_filterable_text());
    }

    /// A part which ends inside a long row does not hold its formulas: they come with the end of it.
    #[test]
    fn the_formulas_of_a_long_row_stay_with_its_last_segment() {
        let mut row = Chunk::new("x".repeat(2 * MAX_TEXT_SEGMENT_LENGTH_IN_CHARS + 1), Metadata::Spreadsheet { sheet_name: "Daten".to_string(), row_number: 1 });
        row.formulas = Some(Box::new(RowFormulas {
            source: Arc::new(FormulaSource { first_column: 0, names: Arc::default() }),
            cells: vec![CellFormula { position: CellPosition { row: 0, column: 1 }, text: "A1*2".to_string() }],
            has_hidden: false,
        }));

        let segments = row.into_bounded_text_segments();
        assert_eq!(segments.iter().map(|segment| segment.formulas.is_some()).collect::<Vec<_>>(), vec![false, false, true]);
    }

    /// Notices are generated by the runtime itself and would only be scanned in circles.
    #[test]
    fn notices_are_kept_away_from_the_filter() {
        let error = Chunk::from_error(&ExtractionError::new(ExtractionErrorCode::Internal, "failed"));
        assert!(!error.carries_filterable_text());

        let notice = Chunk::new(String::new(), Metadata::PromptInjection {
            findings: Vec::new(),
            redacted_count: 1,
        });

        assert!(!notice.carries_filterable_text());
    }
}