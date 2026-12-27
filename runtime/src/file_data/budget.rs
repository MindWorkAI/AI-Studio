//! The number of characters the app takes at most, see `CharacterBudget`.

use std::num::NonZeroUsize;
use crate::file_data::chunk::{carries_content, Chunk, contains_readable_text, Metadata};
use crate::file_data::error::{ExtractionError, ExtractionErrorCode};
use crate::file_data::formulas::{FormulaCollector, RowFormulas};
use crate::file_data::range::ResumePoint;

/// How many characters of a document the app takes at most, counted as the app counts them.
///
/// The app puts every chunk of text on a line of its own, adds headings such as `# Page 3`, and
/// takes no more content once it reaches its limit. The budget counts each chunk of text with its
/// length in UTF-16 units, as .NET counts, plus its line break, and the headings not at all. That
/// is never more than the app counts, so reading never stops before the app has all it takes.
///
/// A chunk of nothing but whitespace counts nothing: the app skips one which no longer fits whole,
/// while a shorter chunk of text behind it may still fit.
///
/// A part of a file is different, see `keeps_to_limit`: the app takes it as it arrives, so the
/// budget counts the content alone, and the chunk which crosses the limit is cut there.
pub(super) struct CharacterBudget {
    /// The limit, or none to read the whole document.
    limit: Option<NonZeroUsize>,

    /// Whether the app takes no more than the limit, as for a part of a file, see
    /// `ExtractDataQuery::with_facts`. The app holds the part in memory as it arrives, without
    /// line breaks or headings of its own, and refuses a part beyond its limit. The budget then
    /// counts the length of every chunk of text in UTF-16 units, whitespace included, and cuts the
    /// chunk which crosses the limit, see `cut_index_within`. The rest of that chunk is left out,
    /// so the part goes on inside its unit.
    keeps_to_limit: bool,

    spent: usize,

    /// Whether a chunk with content found no room, see `carries_content`.
    pub(super) left_out_content: bool,

    /// Where the first chunk with content which found no room lies.
    pub(super) first_left_out: ResumePoint,

    /// The formulas of the rows which passed. They count as well, see `admit_formulas`.
    pub(super) formulas: FormulaCollector,
}

impl CharacterBudget {
    pub(super) fn new(limit: Option<NonZeroUsize>, keeps_to_limit: bool) -> Self {
        Self { limit, keeps_to_limit, spent: 0, left_out_content: false, first_left_out: ResumePoint::default(), formulas: FormulaCollector::default() }
    }

    /// Whether the app has all it takes. Never without a limit.
    pub(super) fn is_spent(&self) -> bool {
        self.limit.is_some_and(|limit| self.spent >= limit.get())
    }

    /// What a chunk costs, see the type.
    fn cost_of(chunk: &Chunk) -> usize {
        if !chunk.carries_filterable_text() || !contains_readable_text(&chunk.content) {
            return 0;
        }

        chunk.content.encode_utf16().count() + 1
    }

    /// Passes on the chunks the app still takes, in order, and counts them.
    ///
    /// Once the budget is spent, the chunks after are left out. Without a limit, all of them pass,
    /// and nothing is counted. A budget which keeps to its limit cuts the chunk which crosses it,
    /// see `keeps_to_limit`.
    pub(super) fn admit(&mut self, mut chunks: Vec<Chunk>) -> Vec<Chunk> {
        let Some(limit) = self.limit else {
            for chunk in &mut chunks {
                self.take_formulas_which_fit(chunk, usize::MAX);
            }

            return chunks;
        };

        let mut admitted = Vec::with_capacity(chunks.len());
        for mut chunk in chunks {
            if self.is_spent() {
                self.note_left_out(&chunk);
                continue;
            }

            if !self.keeps_to_limit || !chunk.carries_filterable_text() {
                self.spent = self.spent.saturating_add(Self::cost_of(&chunk));
                admitted.push(chunk);
                continue;
            }

            let room = limit.get() - self.spent;
            let length = chunk.content.encode_utf16().count();
            if length <= room {
                if self.admit_formulas(&mut chunk, room - length) {
                    self.spent += length;
                    admitted.push(chunk);
                } else {
                    self.spent = limit.get();
                }

                continue;
            }

            //
            // Nothing may follow the cut, not even a short chunk which would still fit: the app
            // goes on behind what it received of the unit of this chunk, and would miss the rest.
            // The formulas of a row which is cut come with its rest.
            //
            let rest = chunk.content.split_off(cut_index_within(&chunk.content, room));
            self.spent = limit.get();
            if contains_readable_text(&rest) {
                if !self.left_out_content {
                    self.left_out_content = true;
                    self.first_left_out = ResumePoint::of(&chunk);
                }
            } else {
                self.take_formulas_which_fit(&mut chunk, 0);
            }

            if !chunk.content.is_empty() {
                admitted.push(chunk);
            }
        }

        admitted
    }

    /// Counts the formulas of a row whose text fits, with the room the text leaves.
    ///
    /// Returns `false` when they do not fit. The part then ends in front of the row, so that the app
    /// receives the formulas of every row it receives. Only the first row of a part passes without them,
    /// and the app learns that some are missing: otherwise, no part could ever get past that row.
    fn admit_formulas(&mut self, chunk: &mut Chunk, room: usize) -> bool {
        if self.spent == 0 {
            self.spent = self.take_formulas_which_fit(chunk, room);
            return true;
        }

        let Some((sheet_name, _, formulas)) = formulas_of(chunk) else {
            return true;
        };

        if let Some(cost) = self.formulas.take(&sheet_name, formulas, room) {
            self.spent += cost;
            return true;
        }

        if !self.left_out_content {
            self.left_out_content = true;
            self.first_left_out = ResumePoint::of(chunk);
        }

        false
    }

    /// Takes the formulas of a row as far as they fit, and returns how many characters they take.
    fn take_formulas_which_fit(&mut self, chunk: &mut Chunk, room: usize) -> usize {
        formulas_of(chunk).map_or(0, |(sheet_name, row_number, formulas)| self.formulas.take_what_fits(&sheet_name, row_number, formulas, room))
    }

    /// Notes a chunk which the app does not receive, for the unit where the part goes on.
    fn note_left_out(&mut self, chunk: &Chunk) {
        if carries_content(chunk) && !self.left_out_content {
            self.left_out_content = true;
            self.first_left_out = ResumePoint::of(chunk);
        }
    }
}

/// Takes the formulas off a row, with the name of its sheet and its number, if it carries any.
fn formulas_of(chunk: &mut Chunk) -> Option<(String, usize, RowFormulas)> {
    let formulas = chunk.formulas.take()?;
    match &chunk.metadata {
        Metadata::Spreadsheet { sheet_name, row_number } => Some((sheet_name.clone(), *row_number, *formulas)),
        _ => None,
    }
}

/// Where a text which crosses the limit of a part is cut, as a byte index, within its first
/// `units` UTF-16 code units: behind the last line break there, or else behind the last
/// whitespace, as long as either keeps at least half of them, and otherwise right at the limit.
/// A character is never split, so a cut may keep less than `units`, even nothing.
fn cut_index_within(text: &str, units: usize) -> usize {
    let mut counted = 0;
    let mut limit_index = 0;
    for (index, character) in text.char_indices() {
        counted += character.len_utf16();
        if counted > units {
            break;
        }

        limit_index = index + character.len_utf8();
    }

    let head = &text[..limit_index];
    let keeps_enough = |index: usize| head[..index].encode_utf16().count() * 2 >= units;
    if let Some(index) = head.rfind('\n').map(|index| index + 1).filter(|&index| keeps_enough(index)) {
        return index;
    }

    if let Some(index) = head.char_indices().rev().find(|(_, character)| character.is_whitespace()).map(|(index, character)| index + character.len_utf8()).filter(|&index| keeps_enough(index)) {
        return index;
    }

    limit_index
}

/// The notice which tells the app that the file holds more content than it received.
pub(super) fn content_shortened_notice() -> ExtractionError {
    ExtractionError::new(ExtractionErrorCode::ContentShortened, "Reading stopped at the character limit of the app, before the end of the content.")
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The budget never counts more than the app does: UTF-16 units and a line break per chunk of
    /// text, and nothing for what is no text or nothing but whitespace.
    #[test]
    fn the_budget_counts_the_characters_as_the_app_does() {
        let line = |content: &str| Chunk::new(content.to_string(), Metadata::Text { line_number: 1 });

        assert_eq!(CharacterBudget::cost_of(&line("abc")), 4);
        assert_eq!(CharacterBudget::cost_of(&line("ä")), 2);
        assert_eq!(CharacterBudget::cost_of(&line("日本")), 3);
        assert_eq!(CharacterBudget::cost_of(&line("😀")), 3, "an emoji takes two UTF-16 units");

        assert_eq!(CharacterBudget::cost_of(&line("")), 0);
        assert_eq!(CharacterBudget::cost_of(&line(" \t\u{3000}")), 0, "the app may skip a chunk of whitespace");
        assert_eq!(CharacterBudget::cost_of(&Chunk::new("iVBORw0KGgo".to_string(), Metadata::Image {})), 0);
        assert_eq!(CharacterBudget::cost_of(&Chunk::from_error(&content_shortened_notice())), 0);
    }

    #[test]
    fn the_budget_passes_the_chunks_up_to_its_limit_and_notes_what_it_left_out() {
        let lines = |contents: &[&str]| contents.iter().map(|content| Chunk::new(content.to_string(), Metadata::Text { line_number: 1 })).collect::<Vec<_>>();
        let contents_of = |chunks: Vec<Chunk>| chunks.into_iter().map(|chunk| chunk.content).collect::<Vec<_>>();

        let mut unlimited = CharacterBudget::new(None, false);
        assert_eq!(unlimited.admit(lines(&["a"; 1_000])).len(), 1_000);
        assert!(!unlimited.is_spent());

        // "ab" and "c" cost 3 and 2 characters:
        let mut budget = CharacterBudget::new(NonZeroUsize::new(5), false);
        assert_eq!(contents_of(budget.admit(lines(&["ab", "c"]))), vec!["ab", "c"]);
        assert!(budget.is_spent());

        assert!(budget.admit(lines(&["", "  "])).is_empty());
        assert!(budget.admit(vec![Chunk::from_error(&content_shortened_notice())]).is_empty());
        assert!(!budget.left_out_content, "neither blank lines nor notices are content");

        assert!(budget.admit(lines(&["d"])).is_empty());
        assert!(budget.left_out_content);

        let mut budget = CharacterBudget::new(NonZeroUsize::new(1), false);
        assert_eq!(budget.admit(lines(&["a"])).len(), 1);
        assert!(budget.admit(vec![Chunk::new("iVBORw0KGgo".to_string(), Metadata::Image {})]).is_empty());
        assert!(budget.left_out_content, "an image is content");
    }

    /// A part of a file never goes beyond the limit of the app, which holds it in memory as it
    /// arrives: the chunk which crosses the limit, such as a long page, is cut there, and the part
    /// goes on inside its unit.
    #[test]
    fn the_budget_of_a_part_cuts_the_chunk_which_crosses_its_limit() {
        let page = |number: usize, content: &str| Chunk::new(content.to_string(), Metadata::Pdf { page_number: number });
        let contents_of = |chunks: &[Chunk]| chunks.iter().map(|chunk| chunk.content.clone()).collect::<Vec<_>>();

        // Whitespace counts as well, since the app receives it, but no line break of its own:
        let mut budget = CharacterBudget::new(NonZeroUsize::new(30), true);
        let admitted = budget.admit(vec![page(1, "Erste Seite ä ß"), page(2, "   "), page(3, "Köln und 東京\nzweite Zeile")]);
        assert_eq!(contents_of(&admitted), vec!["Erste Seite ä ß", "   ", "Köln und 東京\n"]);
        assert_eq!(admitted.iter().map(|chunk| chunk.content.encode_utf16().count()).sum::<usize>(), 15 + 3 + 12);
        assert!(budget.is_spent(), "nothing may follow the cut");
        assert!(budget.left_out_content);
        assert_eq!(budget.first_left_out.unit, Some(3), "the part goes on inside the page which was cut");

        assert!(budget.admit(vec![page(4, "d")]).is_empty());
        assert_eq!(budget.first_left_out.unit, Some(3));

        // A chunk which fits exactly is no cut, and the next one goes on at its own unit:
        let mut budget = CharacterBudget::new(NonZeroUsize::new(4), true);
        assert_eq!(contents_of(&budget.admit(vec![page(1, "abcd"), page(2, "e")])), vec!["abcd"]);
        assert_eq!(budget.first_left_out.unit, Some(2));

        // Whitespace left out of a cut is no content:
        let mut budget = CharacterBudget::new(NonZeroUsize::new(4), true);
        assert_eq!(contents_of(&budget.admit(vec![page(1, "abcd   ")])), vec!["abcd"]);
        assert!(!budget.left_out_content);
    }

    /// A cut keeps a line or a word whole where it can, and never splits a character.
    #[test]
    fn a_part_is_cut_behind_a_line_or_a_word() {
        let cut = |text: &str, units: usize| text[..cut_index_within(text, units)].to_string();

        assert_eq!(cut("first line\nsecond line", 15), "first line\n");
        assert_eq!(cut("Köln und 東京 liegen fern", 15), "Köln und 東京 ");
        assert_eq!(cut("unbreakable_words_only", 10), "unbreakabl");

        // A line break or a word too early would keep too little:
        assert_eq!(cut("a\nbcdefghijklmnop", 10), "a\nbcdefghi");
        assert_eq!(cut("a bcdefghijklmnop", 10), "a bcdefghi");

        // An emoji takes two UTF-16 units, and a decomposed ä two characters:
        assert_eq!(cut("ab😀", 3), "ab");
        assert_eq!(cut("ab😀", 4), "ab😀");
        assert_eq!(cut("a\u{0308}bc", 2), "a\u{0308}");
        assert_eq!(cut("😀", 1), "");
    }
}