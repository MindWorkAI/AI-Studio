//! Reading a part of a file: which units the app asked for, and where each chunk stands to them.

use std::collections::VecDeque;
use std::num::NonZeroUsize;
use crate::file_data::chunk::{carries_content, Chunk, Metadata, ReadUnit};
use crate::file_data::error::{ExtractionError, ExtractionErrorCode};
use crate::file_data::query::ExtractDataQuery;
use crate::prompt_injection::CONTEXT_BYTES;

/// The part of a file the app asks for, see `ExtractDataQuery`.
#[derive(Clone, Debug, Default)]
pub(super) struct ReadRange {
    pub(super) from: Option<NonZeroUsize>,
    pub(super) to: Option<NonZeroUsize>,
    pub(super) sheet: Option<String>,
    pub(super) skip_characters: usize,
    pub(super) with_first_line: bool,
    pub(super) with_facts: bool,
    pub(super) with_formulas: bool,
}

impl ReadRange {
    pub(super) fn of(query: &ExtractDataQuery) -> std::result::Result<Self, ExtractionError> {
        if let (Some(from), Some(to)) = (query.from, query.to) && from > to {
            return Err(ExtractionError::new(ExtractionErrorCode::InvalidRequest, format!("The part starts at {from}, behind its end at {to}.")));
        }

        if query.with_formulas && !query.with_facts {
            return Err(ExtractionError::new(ExtractionErrorCode::InvalidRequest, "The formulas of a workbook come only together with the facts about it."));
        }

        Ok(Self {
            from: query.from,
            to: query.to,
            sheet: query.sheet.clone(),
            skip_characters: query.skip_characters,
            with_first_line: query.with_first_line,
            with_facts: query.with_facts,
            with_formulas: query.with_formulas,
        })
    }

    /// Whether the app asks for a part of the file rather than for all of it.
    pub(super) fn is_part(&self) -> bool {
        self.from.is_some() || self.to.is_some() || self.sheet.is_some() || self.skip_characters > 0
    }

    /// Whether the app puts the units it receives into a form of its own, so that the readers send
    /// no fences around them: for a part of a file, and whenever the app asks for the facts. A
    /// fence which closes a sheet carries the number of its last row, and the app would take it for
    /// a piece of that row.
    pub(super) fn leaves_form_to_app(&self) -> bool {
        self.is_part() || self.with_facts
    }

    /// The first unit the app asks for.
    pub(super) fn first_unit(&self) -> usize {
        self.from.map_or(1, NonZeroUsize::get)
    }

    /// Whether the app asks for a range of units, rather than only for leaving out characters.
    pub(super) fn has_units(&self) -> bool {
        self.from.is_some() || self.to.is_some()
    }

    /// Whether a unit lies in front of the part. A reader leaves it out unread where it can.
    pub(super) fn is_before(&self, unit: usize) -> bool {
        self.from.is_some_and(|from| unit < from.get())
    }

    /// Whether a unit lies behind the part.
    ///
    /// A reader which knows how many units the file holds stops in front of it, see
    /// `Metadata::Facts`. Any other reader goes on to the first unit behind the part which carries
    /// text, so that the app learns whether content follows the part; blank units in between do
    /// not tell.
    pub(super) fn is_behind(&self, unit: usize) -> bool {
        self.to.is_some_and(|to| unit > to.get())
    }

    /// Whether a reader which read the given number of units of the part without finding any text
    /// tells the app so, see `ExtractionErrorCode::NoTextExtracted`. A part which starts behind the
    /// end of the file gets `ExtractionErrorCode::RangeOutOfBounds` instead.
    pub(super) fn reports_missing_text(&self, units_read: usize, characters_read: usize) -> bool {
        characters_read == 0 && !(self.has_units() && units_read == 0)
    }
}

/// The facts about a file ahead of its content, see `Metadata::Facts`.
pub(super) fn facts_chunk(format: &str, unit: ReadUnit, unit_count: Option<usize>) -> Chunk {
    Chunk::new(String::new(), Metadata::Facts { format: format.to_string(), unit, unit_count, sheet_names: None })
}

/// The last lines or rows in front of a part of a file, which a reader sends right ahead of the
/// part, so that the prompt-injection filter reads across the edge of the part, see
/// `filtered_events`. Holds at least `CONTEXT_BYTES` of text, as far as the file goes, and not much
/// more: a single line may be long, so the first one kept loses its start.
#[derive(Default)]
pub(super) struct LeadIn {
    /// The number of each line or row, with its text.
    units: VecDeque<(usize, String)>,
    bytes: usize,
}

impl LeadIn {
    pub(super) fn keep(&mut self, unit: usize, text: String) {
        self.bytes += text.len();
        self.units.push_back((unit, text));

        while self.units.front().is_some_and(|(_, first)| self.bytes - first.len() >= CONTEXT_BYTES) {
            if let Some((_, first)) = self.units.pop_front() {
                self.bytes -= first.len();
            }
        }

        if self.bytes > 2 * CONTEXT_BYTES && let Some((_, first)) = self.units.front_mut() {
            let mut cut = self.bytes - CONTEXT_BYTES;
            while !first.is_char_boundary(cut) {
                cut += 1;
            }

            first.drain(..cut);
            self.bytes -= cut;
        }
    }

    pub(super) fn is_empty(&self) -> bool {
        self.units.is_empty()
    }

    /// Hands the lines or rows kept to `send`, in order, and stops once it returns `false`.
    pub(super) fn send_all(&mut self, mut send: impl FnMut(usize, String) -> bool) -> bool {
        self.bytes = 0;
        self.units.drain(..).all(|(unit, text)| send(unit, text))
    }
}

/// Where a chunk lies, compared with the part of the file the app asked for.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(super) enum Placement {
    Before,

    /// The first line of the file, which comes along although the part starts later, see
    /// `ExtractDataQuery::with_first_line`.
    Header,

    Inside,
    After,
}

/// The unit a chunk belongs to, see `ReadUnit`. `None` for a chunk of no particular unit, such as a
/// notice about the whole file.
pub(super) fn unit_of(chunk: &Chunk) -> Option<usize> {
    match &chunk.metadata {
        Metadata::Text { line_number } => Some(*line_number),
        Metadata::Pdf { page_number } => Some(*page_number),
        Metadata::Spreadsheet { row_number, .. } => Some(*row_number),
        Metadata::Document { page_number, .. } => *page_number,
        Metadata::Presentation { slide_number, .. } => Some(*slide_number as usize),
        Metadata::Error { page_number, .. } => *page_number,
        Metadata::Image { .. } | Metadata::PromptInjection { .. } | Metadata::Facts { .. } | Metadata::Formulas { .. } | Metadata::PartEnd { .. } => None,
    }
}

/// Whether a chunk is a line of a text or a row of a sheet, the only units which can head a part,
/// see `ExtractDataQuery::with_first_line`.
fn is_line_or_row(chunk: &Chunk) -> bool {
    matches!(chunk.metadata, Metadata::Text { .. } | Metadata::Spreadsheet { .. })
}

/// Where a part goes on which the app did not receive whole, see `Metadata::PartEnd`.
#[derive(Clone, Debug, Default, PartialEq)]
pub(super) struct ResumePoint {
    /// The unit of the chunk, see `unit_of`.
    pub(super) unit: Option<usize>,

    /// The sheet of a row, as the facts name it, or `None` for any other chunk.
    pub(super) sheet: Option<String>,
}

impl ResumePoint {
    /// The point at which a chunk lies.
    pub(super) fn of(chunk: &Chunk) -> Self {
        let sheet = match &chunk.metadata {
            Metadata::Spreadsheet { sheet_name, .. } => Some(sheet_name.clone()),
            _ => None,
        };

        Self { unit: unit_of(chunk), sheet }
    }
}

/// The byte index in a text behind its first `units` UTF-16 code units. A count which ends inside a
/// character takes the whole character.
pub(super) fn byte_index_after_utf16_units(text: &str, units: usize) -> usize {
    let mut counted = 0;
    for (index, character) in text.char_indices() {
        if counted >= units {
            return index;
        }

        counted += character.len_utf16();
    }

    text.len()
}

/// Follows the chunks of a file through the part the app asked for, see `ReadRange`.
///
/// Every chunk names the unit it belongs to in its metadata, which is how a part works for every
/// format alike: the readers may leave out what lies before a part to save time, but whatever
/// they send is placed here.
pub(super) struct RangeTracker {
    pub(super) range: ReadRange,

    /// The highest unit any chunk of the file named so far.
    last_unit: Option<usize>,

    /// The unit of the first chunk of the file, see `ExtractDataQuery::with_first_line`.
    first_unit: Option<usize>,

    /// How many units the file holds, where its reader knows that, see `Metadata::Facts`.
    unit_count: Option<usize>,

    /// Whether a chunk inside the part carried content.
    found_content: bool,

    /// How many characters at the start of the part are still to be left out, see
    /// `ExtractDataQuery::skip_characters`.
    characters_to_skip: usize,
}

impl RangeTracker {
    pub(super) fn new(range: ReadRange) -> Self {
        let characters_to_skip = range.skip_characters;
        Self { range, last_unit: None, first_unit: None, unit_count: None, found_content: false, characters_to_skip }
    }

    /// Notes what the facts about the file tell about its units.
    pub(super) fn learn(&mut self, facts: &Metadata) {
        if let Metadata::Facts { unit_count: Some(count), .. } = facts {
            self.unit_count = Some(*count);
        }
    }

    /// The last unit of the file, as far as the tracker knows it. The reader may know how many
    /// units the file holds; otherwise, only a source which came to its end tells.
    pub(super) fn last_unit_of_file(&self, source_ended: bool) -> Option<usize> {
        match (self.unit_count, self.last_unit.filter(|_| source_ended)) {
            (Some(count), Some(last)) => Some(count.max(last)),
            (count, last) => count.or(last),
        }
    }

    /// Whether the file holds units behind the part, which a reader that knows how many units the
    /// file holds left unread.
    pub(super) fn has_units_behind_the_part(&self) -> bool {
        self.range.to.is_some_and(|to| self.unit_count.is_some_and(|count| to.get() < count))
    }

    /// Decides where a chunk lies, and notes how far the file goes.
    pub(super) fn place(&mut self, chunk: &Chunk) -> Placement {
        let Some(unit) = unit_of(chunk) else {
            return Placement::Inside;
        };

        // A failure names the page it concerns, but it is no part of the file:
        let is_first_unit = if matches!(chunk.metadata, Metadata::Error { .. }) {
            false
        } else {
            self.last_unit = Some(self.last_unit.map_or(unit, |last| last.max(unit)));
            *self.first_unit.get_or_insert(unit) == unit
        };

        let placement = if self.range.is_before(unit) {
            if self.range.with_first_line && is_first_unit && is_line_or_row(chunk) { Placement::Header } else { Placement::Before }
        } else if self.range.is_behind(unit) {
            Placement::After
        } else {
            Placement::Inside
        };

        if placement == Placement::Inside && carries_content(chunk) {
            self.found_content = true;
        }

        placement
    }

    /// Passes on the released chunks which the app receives: those inside the part, without the
    /// characters it received already, and the first line which comes along.
    pub(super) fn select(&mut self, released: Vec<(Chunk, Placement)>) -> Vec<Chunk> {
        let mut selected = Vec::with_capacity(released.len());
        for (mut chunk, placement) in released {
            match placement {
                Placement::Before | Placement::After => continue,
                Placement::Header => {},
                Placement::Inside if self.characters_to_skip > 0 && chunk.carries_filterable_text() => {
                    let length = chunk.content.encode_utf16().count();
                    if length <= self.characters_to_skip {
                        self.characters_to_skip -= length;
                        continue;
                    }

                    let cut = byte_index_after_utf16_units(&chunk.content, self.characters_to_skip);
                    chunk.content.drain(..cut);
                    self.characters_to_skip = 0;
                },

                Placement::Inside => {},
            }

            selected.push(chunk);
        }

        selected
    }

    /// Whether the part the app asked for starts behind the end of the file. Only known once the
    /// file was read to its end.
    pub(super) fn starts_behind_the_end(&self) -> bool {
        self.range.from.is_some() && !self.found_content && self.last_unit_of_file(true).is_none_or(|last| last < self.range.first_unit())
    }
}