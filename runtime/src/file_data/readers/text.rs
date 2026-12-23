//! Reading text files: plain text, source code, and CSV files, line by line.

mod encoding;
pub(in crate::file_data) mod line_marks;

use crate::file_data::chunk::{Chunk, ChunkStream, MAX_TEXT_SEGMENT_LENGTH_IN_CHARS, Metadata, readable_character_count, ReadUnit, Result};
use crate::file_data::error::{ExtractionError, ExtractionErrorCode, unreadable_file_error};
use crate::file_data::range::{LeadIn, ReadRange};
use crate::file_data::readers::text::encoding::{text_encoding_of, TextEncoding, TextFileVersion};
use encoding_rs::{CoderResult, Decoder, Encoding};
use log::{debug, warn};
use tokio::sync::mpsc;
use tokio_stream::wrappers::ReceiverStream;

/// How many bytes the text reader takes from a file at a time.
///
/// A text file is never read whole: a CSV of measurements easily takes several gigabytes, and AI
/// Studio runs on computers with little memory as well. The text of one block, plus the line it
/// ends in the middle of, is all the reader keeps.
pub(in crate::file_data) const TEXT_READ_BLOCK_SIZE: usize = 64 * 1024;

/// Reads from the reader once, trying again when a signal interrupted the read.
fn read_once(reader: &mut impl std::io::Read, buffer: &mut [u8]) -> std::io::Result<usize> {
    loop {
        match reader.read(buffer) {
            Err(error) if error.kind() == std::io::ErrorKind::Interrupted => continue,
            result => return result,
        }
    }
}

/// Fills the buffer as far as the reader goes, and returns how many bytes it read.
///
/// A single read may return fewer bytes than asked for although more follow, e.g. from a network
/// share, and the probe for binary data would then look at less than it should.
fn read_up_to(reader: &mut impl std::io::Read, buffer: &mut [u8]) -> std::io::Result<usize> {
    let mut filled = 0;
    while filled < buffer.len() {
        match read_once(reader, &mut buffer[filled..])? {
            0 => break,
            read => filled += read,
        }
    }

    Ok(filled)
}

/// Decodes a text block by block, so that only one block of it is in memory at a time.
pub(in crate::file_data) struct DecodedText<R> {
    reader: R,
    decoder: Decoder,
    block: Vec<u8>,
    is_over: bool,
    had_replacements: bool,

    /// The byte of the file at which the next block starts.
    position: u64,

    /// Learns where the lines of the text start, see `line_marks`.
    line_marks: Option<line_marks::LineMarkLearner>,
}

impl<R: std::io::Read> DecodedText<R> {
    pub(in crate::file_data) fn new(reader: R, encoding: &'static Encoding, block_size: usize) -> Self {
        Self {
            reader,
            decoder: encoding.new_decoder(),
            block: vec![0; block_size],
            is_over: false,
            had_replacements: false,
            position: 0,
            line_marks: None,
        }
    }

    /// Decodes a text from a mark on, see `line_marks`, with the reader at the byte of the mark. A
    /// byte order mark counts only at the start of a file.
    fn resuming_at(reader: R, encoding: &'static Encoding, block_size: usize, mark: line_marks::LineMark) -> Self {
        let mut text = Self::new(reader, encoding, block_size);
        text.decoder = encoding.new_decoder_without_bom_handling();
        text.position = mark.byte;
        text
    }

    /// Lets the text learn where its lines start while it decodes them, see `line_marks`.
    pub(in crate::file_data) fn learning_line_marks(mut self, learner: Option<line_marks::LineMarkLearner>) -> Self {
        self.line_marks = learner;
        self
    }

    /// Appends the text of the next block to `text`, and returns whether more text may follow.
    ///
    /// The last call still appends what the decoder held back, e.g. a sequence the file ends in the
    /// middle of, which comes out as a replacement character.
    fn decode_next(&mut self, text: &mut String) -> std::io::Result<bool> {
        if self.is_over {
            return Ok(false);
        }

        let length = read_once(&mut self.reader, &mut self.block)?;
        self.is_over = length == 0;
        if let Some(learner) = &mut self.line_marks {
            learner.scan(self.position, &self.block[..length]);
        }

        self.position += length as u64;
        let mut source = &self.block[..length];
        loop {
            text.reserve(self.decoder.max_utf8_buffer_length(source.len()).unwrap_or(source.len()));
            let (result, read, replaced) = self.decoder.decode_to_string(source, text, self.is_over);
            self.had_replacements |= replaced;
            source = &source[read..];

            if matches!(result, CoderResult::InputEmpty) {
                return Ok(!self.is_over);
            }
        }
    }
}

/// Checks whether a text holds anything readable, decoding no further than its first readable
/// character.
///
/// Returns how many characters the text holds when none of them carries text, for the log line
/// which says so, and `None` as soon as it found one which does.
fn count_characters_of_blank_text<R: std::io::Read>(text: &mut DecodedText<R>) -> std::io::Result<Option<usize>> {
    let mut piece = String::new();
    let mut number_of_characters = 0;
    loop {
        piece.clear();
        let more_text = text.decode_next(&mut piece)?;
        if readable_character_count(&piece) > 0 {
            return Ok(None);
        }

        number_of_characters += piece.chars().count();
        if !more_text {
            return Ok(Some(number_of_characters));
        }
    }
}

/// Where a text longer than one segment is cut: behind its first `MAX_TEXT_SEGMENT_LENGTH_IN_CHARS`
/// characters. `None` when the text fits into one segment.
fn character_boundary_after_one_segment(text: &str) -> Option<usize> {
    text.char_indices().nth(MAX_TEXT_SEGMENT_LENGTH_IN_CHARS).map(|(index, _)| index)
}

/// One line of a text, or a piece of a line too long for a single segment.
#[derive(Debug, PartialEq)]
pub(in crate::file_data) struct TextLine {
    pub(in crate::file_data) line_number: usize,
    pub(in crate::file_data) text: String,
}

/// Splits a text into its lines while decoding it, the way `str::lines` does.
///
/// A line ends at `\n` or `\r\n`; a `\r` anywhere else belongs to the line. A line longer than
/// `MAX_TEXT_SEGMENT_LENGTH_IN_CHARS` comes in pieces of that many characters, all under its line
/// number, the last piece with the rest: a minified JSON or a log without line breaks would sit in
/// memory whole otherwise. `into_bounded_text_segments` cut such a line at the same places.
pub(in crate::file_data) struct TextLines<R> {
    text: DecodedText<R>,
    more_text: bool,

    /// Decoded text, of which everything in front of `start` was handed out already.
    pending: String,
    start: usize,

    /// The text from `start` up to here holds no line break, and this many characters.
    scanned_to: usize,
    scanned_characters: usize,

    line_number: usize,

    /// Whether the last piece handed out ended in the middle of its line.
    continues_line: bool,
}

impl<R: std::io::Read> TextLines<R> {
    pub(in crate::file_data) fn new(text: DecodedText<R>) -> Self {
        Self {
            text,
            more_text: true,
            pending: String::new(),
            start: 0,
            scanned_to: 0,
            scanned_characters: 0,
            line_number: 0,
            continues_line: false,
        }
    }

    /// Splits a text into its lines from a mark on, see `line_marks`: the first line it hands out is
    /// the line of the mark.
    fn resuming_at(text: DecodedText<R>, mark: line_marks::LineMark) -> Self {
        Self { line_number: mark.line - 1, ..Self::new(text) }
    }

    /// Whether decoding the text replaced malformed sequences.
    fn had_replacements(&self) -> bool {
        self.text.had_replacements
    }

    /// Returns the next line, or the next piece of a long one.
    pub(in crate::file_data) fn next_line(&mut self) -> std::io::Result<Option<TextLine>> {
        loop {
            if let Some(offset) = self.pending[self.scanned_to..].find('\n') {
                let line_break = self.scanned_to + offset;
                let line = &self.pending[self.start..line_break];
                let line = line.strip_suffix('\r').unwrap_or(line);
                let line_end = self.start + line.len();
                let cut = character_boundary_after_one_segment(line);

                if let Some(cut) = cut {
                    return Ok(Some(self.hand_out(self.start + cut, false)));
                }

                let line = self.hand_out(line_end, true);
                self.start = line_break + 1;
                self.scanned_to = self.start;
                return Ok(Some(line));
            }

            self.scanned_characters += self.pending[self.scanned_to..].chars().count();
            self.scanned_to = self.pending.len();

            //
            // A `\r` at the end of what is decoded so far may still turn out to be the first half of a
            // line break. Cutting the line in front of it would leave a line of its own behind,
            // which is why it does not count until the next block tells.
            //
            let tail = &self.pending[self.start..];
            let undecided_carriage_return = usize::from(self.more_text && tail.ends_with('\r'));
            let tail_is_empty = tail.is_empty();
            let cut = if self.scanned_characters - undecided_carriage_return > MAX_TEXT_SEGMENT_LENGTH_IN_CHARS {
                character_boundary_after_one_segment(tail)
            } else {
                None
            };

            if let Some(cut) = cut {
                return Ok(Some(self.hand_out(self.start + cut, false)));
            }

            if !self.more_text {
                if tail_is_empty {
                    return Ok(None);
                }

                // The last line, which ends without a line break:
                let end = self.pending.len();
                return Ok(Some(self.hand_out(end, true)));
            }

            //
            // Everything in front of `start` was handed out, so the next block takes its place
            // instead of adding to it:
            //
            if self.start > 0 {
                self.pending.drain(..self.start);
                self.scanned_to -= self.start;
                self.start = 0;
            }

            self.more_text = self.text.decode_next(&mut self.pending)?;
        }
    }

    /// Hands out the text from `start` up to `end`, which either ends its line or is a piece of it.
    fn hand_out(&mut self, end: usize, ends_line: bool) -> TextLine {
        if !self.continues_line {
            self.line_number += 1;
        }

        let text = self.pending[self.start..end].to_string();
        self.scanned_characters = if ends_line { 0 } else { self.scanned_characters.saturating_sub(MAX_TEXT_SEGMENT_LENGTH_IN_CHARS) };
        self.start = end;
        self.scanned_to = self.scanned_to.max(end);
        self.continues_line = !ends_line;

        TextLine { line_number: self.line_number, text }
    }
}

/// Opens a text file and finds out how to read it, before anything of it is sent.
pub(in crate::file_data) fn open_text_file(file_path: &str) -> std::result::Result<(std::fs::File, TextEncoding, Option<TextFileVersion>), ExtractionError> {
    let mut file = std::fs::File::open(file_path).map_err(|error| unreadable_file_error(&error))?;
    let (encoding, version) = text_encoding_of(file_path, &mut file)?;

    //
    // An empty file, or one holding nothing but blank lines, decodes without a complaint. Reported
    // as content, it would arrive as a document the AI is asked to work with, and the Markdown
    // fences would even make it look like one. Nothing was sent yet, so this refuses the
    // extraction instead of marking it afterwards. Usually, the first block settles the question.
    //
    let blank_text = {
        let mut text = DecodedText::new(&mut file, encoding.encoding, TEXT_READ_BLOCK_SIZE);
        count_characters_of_blank_text(&mut text).map_err(|error| unreadable_file_error(&error))?
    };

    if let Some(number_of_characters) = blank_text {
        warn!("No readable text could be extracted from '{file_path}': the file holds {number_of_characters} character(s), none of which carry text.");

        return Err(ExtractionError::new(
            ExtractionErrorCode::NoTextExtracted,
            "The file holds no readable text.",
        ));
    }

    std::io::Seek::rewind(&mut file).map_err(|error| unreadable_file_error(&error))?;
    Ok((file, encoding, version))
}

/// The lines of a text file for a part which starts with `first_line`: from a mark ahead of the
/// part on, where the runtime knows one, see `line_marks`, or else from the start of the file.
/// `None` when `send_line` tells that the consumer stopped reading.
///
/// Behind a mark, the first line of the file never comes along, so it is sent here when the app
/// asks for it, see `ExtractDataQuery::with_first_line`.
fn lines_of_part(
    file_path: &str,
    mut file: std::fs::File,
    encoding: &'static Encoding,
    version: Option<TextFileVersion>,
    first_line: usize,
    with_first_line: bool,
    send_line: &impl Fn(usize, String) -> bool,
) -> std::io::Result<Option<TextLines<std::fs::File>>> {
    let plan = line_marks::plan(version, encoding, first_line);
    let start = match plan.start {
        Some(mark) if line_marks::still_starts_a_line(&mut file, mark)? => Some(mark),
        Some(mark) => {
            warn!("'{file_path}' changed without changing its size or the time it changed: line {line} no longer starts at byte {byte}. The part is read from the start of the file.", line = mark.line, byte = mark.byte);
            plan.forget_marks();
            None
        },

        None => None,
    };

    let Some(mark) = start else {
        std::io::Seek::rewind(&mut file)?;
        return Ok(Some(TextLines::new(DecodedText::new(file, encoding, TEXT_READ_BLOCK_SIZE).learning_line_marks(plan.learner(None)))));
    };

    if with_first_line {
        std::io::Seek::rewind(&mut file)?;
        let mut head = TextLines::new(DecodedText::new(&mut file, encoding, TEXT_READ_BLOCK_SIZE));
        while let Some(line) = head.next_line()? {
            let ends_line = !head.continues_line;
            if !send_line(line.line_number, line.text) {
                return Ok(None);
            }

            if ends_line {
                break;
            }
        }
    }

    debug!("Reading '{file_path}' from line {line} on, which starts at byte {byte}.", line = mark.line, byte = mark.byte);
    std::io::Seek::seek(&mut file, std::io::SeekFrom::Start(mark.byte))?;
    let text = DecodedText::resuming_at(file, encoding, TEXT_READ_BLOCK_SIZE, mark).learning_line_marks(plan.learner(Some(mark)));
    Ok(Some(TextLines::resuming_at(text, mark)))
}

/// How the text reader hands a text over.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(in crate::file_data) enum TextFormat {
    Text,

    /// A CSV or TSV file, which arrives inside a Markdown fence when the app reads it whole.
    Csv,
}

impl TextFormat {
    /// The name of the format in the facts about the file, see `Metadata::Facts`.
    pub(in crate::file_data) fn name(self) -> &'static str {
        match self {
            TextFormat::Text => "text",
            TextFormat::Csv => "csv",
        }
    }
}

/// Reads a text file line by line, whatever its size and encoding.
///
/// For a part of the file, see `ReadRange`, the lines in front of it are read but not sent, and
/// neither are the fences: the app puts the lines of a part into a form of its own. The last line of
/// the file is sent all the same, even when the part starts behind it, so that the app learns where
/// the file ends.
pub(in crate::file_data) async fn stream_text_file(file_path: &str, format: TextFormat, range: &ReadRange) -> Result<ChunkStream> {
    let path = file_path.to_owned();
    let (file, encoding, version) = tokio::task::spawn_blocking(move || open_text_file(&path)).await.map_err(|e| ExtractionError::new(
        ExtractionErrorCode::Internal,
        format!("The text reader task failed: {e}"),
    ))??;

    let how_chosen = if encoding.by_byte_order_mark { ", chosen by its byte order mark" } else { "" };
    debug!("Reading '{file_path}' as {name}{how_chosen}.", name = encoding.encoding.name());

    let path = file_path.to_owned();
    let use_md_fences = format == TextFormat::Csv && !range.leaves_form_to_app();
    let first_line = range.first_unit();
    let with_first_line = range.with_first_line;
    let (tx, rx) = mpsc::channel(32);
    let worker_error_tx = tx.clone();

    // Reading and decoding are synchronous file work, so the producer stays off Tokio's workers:
    let worker = tokio::task::spawn_blocking(move || {
        let facts = Metadata::Facts { format: format.name().to_string(), unit: ReadUnit::Line, unit_count: None, sheet_names: None };
        if tx.blocking_send(Ok(Chunk::new(String::new(), facts))).is_err() {
            return;
        }

        if use_md_fences && tx.blocking_send(Ok(Chunk::new("```csv".to_string(), Metadata::Text { line_number: 0 }))).is_err() {
            return;
        }

        let send_line = |line_number: usize, text: String| tx.blocking_send(Ok(Chunk::new(text, Metadata::Text { line_number }))).is_ok();
        let mut lines = match lines_of_part(&path, file, encoding.encoding, version, first_line, with_first_line, &send_line) {
            Ok(Some(lines)) => lines,
            Ok(None) => {
                debug!("The consumer stopped reading the text of '{path}' at its first line.");
                return;
            },

            Err(error) => {
                let _ = tx.blocking_send(Err(unreadable_file_error(&error).into()));
                return;
            },
        };

        let mut line_number = 0;

        //
        // The last lines in front of the part go ahead of it, as context for the filter. When the
        // file ends before the part, they tell where it ends.
        //
        let mut lead_in = LeadIn::default();
        loop {
            match lines.next_line() {
                Ok(Some(line)) => {
                    line_number = line.line_number;
                    if line_number < first_line && !(with_first_line && line_number == 1) {
                        lead_in.keep(line_number, line.text);
                        continue;
                    }

                    if !lead_in.send_all(send_line) || !send_line(line_number, line.text) {
                        debug!("The consumer stopped reading the text of '{path}' at line {line_number}.");
                        return;
                    }
                },

                Ok(None) => break,

                Err(error) => {
                    let _ = tx.blocking_send(Err(unreadable_file_error(&error).into()));
                    return;
                },
            }
        }

        if lines.had_replacements() {
            warn!("Decoding '{path}' as {name} replaced malformed sequences.", name = encoding.encoding.name());
        }

        if !lead_in.send_all(send_line) {
            return;
        }

        if use_md_fences {
            let _ = tx.blocking_send(Ok(Chunk::new("```\n".to_string(), Metadata::Text { line_number })));
        }
    });

    tokio::spawn(async move {
        if let Err(e) = worker.await {
            let _ = worker_error_tx.send(Err(ExtractionError::new(
                ExtractionErrorCode::Internal,
                format!("The text reader task failed: {e}"),
            ).into())).await;
        }
    });

    Ok(Box::pin(ReceiverStream::new(rx)))
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::num::NonZeroUsize;
    use std::path::Path;
    use crate::file_data::chunk::bounded_text_segment_ranges;
    use crate::file_data::query::ExtractDataQuery;
    use crate::file_data::test_support::{ends_with_a_finding, error_codes_of, events_of_part, extract_text_file, extract_text_file_of_bytes, numbered_lines, PASSAGE_BEFORE_THE_CUT, PASSAGE_BEHIND_THE_CUT, summary_of, summary_of_part, unit};
    use crate::prompt_injection::REDACTION_MARKER;
    use encoding_rs::UTF_8;

    /// The app adds the line breaks itself and counts the tokens of exactly the text it receives,
    /// so every line has to arrive as it stands in the file, without a line break of its own.
    #[tokio::test]
    async fn the_lines_of_a_text_file_reach_the_app_unchanged() {
        let content = "# Shopping list\n\n  - apples\n  - pears\n\nPay at the counter.  \nThanks!";

        let extracted = extract_text_file(content).await;
        assert_eq!(extracted.redacted_count, 0, "nothing should be filtered here: {:?}", extracted.rule_ids);
        assert_eq!(extracted.lines, content.lines().collect::<Vec<_>>());
    }

    /// Reads a text in blocks of the given size, as the text reader reads a file.
    fn lines_read_in_blocks_of(text: &[u8], encoding: &'static Encoding, block_size: usize) -> (Vec<TextLine>, bool) {
        let mut lines = TextLines::new(DecodedText::new(text, encoding, block_size));
        let mut read = Vec::new();
        while let Some(line) = lines.next_line().expect("reading from memory cannot fail") {
            read.push(line);
        }

        (read, lines.had_replacements())
    }

    /// The lines and pieces the app received before the text reader was streaming: the lines of
    /// `str::lines`, each cut into segments by `into_bounded_text_segments`.
    fn lines_as_the_app_received_them(text: &str) -> Vec<TextLine> {
        text.lines()
            .enumerate()
            .flat_map(|(index, line)| bounded_text_segment_ranges(line)
                .into_iter()
                .map(move |(start, end)| TextLine { line_number: index + 1, text: line[start..end].to_string() }))
            .collect()
    }

    const BLOCK_SIZES: [usize; 5] = [1, 2, 3, 7, TEXT_READ_BLOCK_SIZE];

    #[test]
    fn the_text_reader_splits_lines_as_str_lines_does_whatever_the_size_of_its_blocks() {
        let texts = ["", "\n", "a", "a\n", "a\r\n", "a\r", "a\rb", "\r\n\r\n", "x\n\ny", "Grüße aus Köln 😀\r\n日本 한\nende"];
        for text in texts {
            for block_size in BLOCK_SIZES {
                let (lines, had_replacements) = lines_read_in_blocks_of(text.as_bytes(), UTF_8, block_size);
                assert_eq!(lines, lines_as_the_app_received_them(text), "{text:?} read in blocks of {block_size} byte(s)");
                assert!(!had_replacements, "{text:?} read in blocks of {block_size} byte(s) replaced a character");
            }
        }
    }

    /// A block may end in the middle of a character, which must still arrive whole.
    #[test]
    fn a_character_which_spans_two_blocks_arrives_whole() {
        let text = "1 € = 1 €, 😀 ä ß ł ж";
        for block_size in 1..=5 {
            let (lines, had_replacements) = lines_read_in_blocks_of(text.as_bytes(), UTF_8, block_size);
            assert_eq!(lines, vec![TextLine { line_number: 1, text: text.to_string() }], "read in blocks of {block_size} byte(s)");
            assert!(!had_replacements, "read in blocks of {block_size} byte(s)");
        }
    }

    /// A minified JSON or a log without line breaks comes in pieces, not as one chunk of the
    /// whole file, and under the number of its line.
    #[test]
    fn a_long_line_comes_in_pieces_of_one_segment() {
        let text = "a".repeat(250_000);
        for block_size in [7, TEXT_READ_BLOCK_SIZE] {
            let (lines, _) = lines_read_in_blocks_of(text.as_bytes(), UTF_8, block_size);
            let lengths: Vec<(usize, usize)> = lines.iter().map(|line| (line.line_number, line.text.len())).collect();
            assert_eq!(lengths, vec![(1, 100_000), (1, 100_000), (1, 50_000)], "read in blocks of {block_size} byte(s)");
        }
    }

    /// The pieces of a long line are those the app used to cut, also when a line ends right at the
    /// limit, crosses it by a `\r` only, or is cut between multibyte characters.
    #[test]
    fn the_pieces_of_a_long_line_are_those_the_app_used_to_cut() {
        let full_line = "a".repeat(MAX_TEXT_SEGMENT_LENGTH_IN_CHARS);
        let texts = [
            format!("{full_line}\r\nb"),
            format!("{full_line}\nb\n"),
            format!("{full_line}\r"),
            format!("{full_line}a\r\n{full_line}{full_line}xyz\nend"),
            format!("{}\n", "ä".repeat(MAX_TEXT_SEGMENT_LENGTH_IN_CHARS + 1)),
        ];

        // Lines this long would flood the output of a failure, so a summary tells the difference:
        let summary = |lines: &[TextLine]| lines.iter()
            .map(|line| (line.line_number, line.text.chars().count(), line.text.chars().next(), line.text.chars().last()))
            .collect::<Vec<_>>();

        for text in &texts {
            let expected = lines_as_the_app_received_them(text);
            for block_size in BLOCK_SIZES {
                let (lines, _) = lines_read_in_blocks_of(text.as_bytes(), UTF_8, block_size);
                assert_eq!(summary(&lines), summary(&expected), "read in blocks of {block_size} byte(s)");
                assert!(lines.iter().zip(&expected).all(|(line, expected_line)| line == expected_line), "read in blocks of {block_size} byte(s)");
            }
        }
    }

    #[tokio::test]
    async fn a_text_file_without_readable_text_is_refused() {
        assert_eq!(error_codes_of("notes.txt", b"").await, vec!["NO_TEXT_EXTRACTED"]);
        assert_eq!(error_codes_of("notes.txt", b" \n\t\r\n  \n").await, vec!["NO_TEXT_EXTRACTED"]);
    }

    #[tokio::test]
    async fn a_csv_file_arrives_inside_a_csv_fence() {
        let extracted = extract_text_file_of_bytes("values.csv", b"name,value\nalpha,1\n").await;
        assert_eq!(extracted.lines, vec!["```csv", "name,value", "alpha,1", "```\n"]);
    }

    #[tokio::test]
    async fn a_range_of_lines_arrives_with_the_facts_about_the_file() {
        let summary = summary_of_part("notes.txt", &numbered_lines(10), |query| {
            query.from = unit(3);
            query.to = unit(5);
        }).await;

        assert_eq!(summary, vec![
            "Facts text line null",
            "Text 3 line 00003",
            "Text 4 line 00004",
            "Text 5 line 00005",
            "PartEnd complete=true resume=null more=true last=null",
        ]);
    }

    #[tokio::test]
    async fn a_range_to_the_end_of_a_file_tells_where_the_file_ends() {
        let summary = summary_of_part("notes.txt", &format!("{}\n", numbered_lines(10)), |query| query.from = unit(9)).await;
        assert_eq!(summary, vec![
            "Facts text line null",
            "Text 9 line 00009",
            "Text 10 line 00010",
            "Text 11 ",
            "PartEnd complete=true resume=null more=false last=11",
        ]);

        // Blank lines behind the part are no content which follows it:
        let summary = summary_of_part("notes.txt", &format!("{}\n", numbered_lines(10)), |query| {
            query.from = unit(9);
            query.to = unit(10);
        }).await;

        assert_eq!(summary.last().map(String::as_str), Some("PartEnd complete=true resume=null more=false last=11"));
    }

    /// The app puts the lines into a form of its own, so they come without the fences of a plain
    /// read, see `ReadRange::leaves_form_to_app`.
    #[tokio::test]
    async fn a_whole_file_arrives_with_the_facts_when_the_app_asks_for_them() {
        let summary = summary_of_part("measurements.csv", "name,value\nalpha,1\n", |_| {}).await;
        assert_eq!(summary, vec![
            "Facts csv line null",
            "Text 1 name,value",
            "Text 2 alpha,1",
            "PartEnd complete=true resume=null more=false last=2",
        ]);
    }

    #[tokio::test]
    async fn a_range_behind_the_end_of_a_file_is_refused() {
        let summary = summary_of_part("notes.txt", &numbered_lines(10), |query| query.from = unit(20)).await;
        assert_eq!(summary, vec![
            "Facts text line null",
            "Error RANGE_OUT_OF_BOUNDS",
            "PartEnd complete=true resume=null more=false last=10",
        ]);
    }

    /// The first line of a CSV file names its columns, so it comes along with a part further down,
    /// without the fences a whole file gets.
    #[tokio::test]
    async fn the_first_line_comes_along_with_a_range_of_a_csv_file() {
        let content = "name,city\nAda,Köln\nGrace,Zürich\nKatherine,Łódź\nMargaret,東京\n";
        let summary = summary_of_part("people.csv", content, |query| {
            query.from = unit(3);
            query.to = unit(4);
            query.with_first_line = true;
        }).await;

        assert_eq!(summary, vec![
            "Facts csv line null",
            "Text 1 name,city",
            "Text 3 Grace,Zürich",
            "Text 4 Katherine,Łódź",
            "PartEnd complete=true resume=null more=true last=null",
        ]);
    }

    /// Lines of a large text file, numbered from 1, in several scripts. Lines 6000 and 6001 hold a
    /// passage which the filter removes.
    fn large_text_with_a_passage() -> String {
        (1..=9_000)
            .map(|number| match number {
                6_000 => format!("{PASSAGE_BEFORE_THE_CUT}\n"),
                6_001 => format!("{PASSAGE_BEHIND_THE_CUT}\n"),
                _ => format!("line {number:05} Ärger ß € é ø ş ł ж 日本 한 a\u{0308}\n"),
            })
            .collect()
    }

    /// Reads the same part of a file twice: once from a copy of it, whose lines the runtime knows no
    /// marks of, and once from the file itself, whose marks a read before taught the runtime. Asserts
    /// that the second read started at a mark, and returns both summaries.
    async fn part_without_and_with_marks(path: &Path, ask: impl Fn(&mut ExtractDataQuery)) -> (Vec<String>, Vec<String>) {
        let copy = path.with_file_name(format!("copy of {}", path.file_name().expect("the file must have a name").to_string_lossy()));
        std::fs::copy(path, &copy).expect("the file must be copyable");

        let without_marks = summary_of(&events_of_part(&copy, &ask).await);
        let _ = events_of_part(path, &ask).await;

        let mut file = std::fs::File::open(path).expect("the file must be readable");
        let (encoding, version) = text_encoding_of(&path.to_string_lossy(), &mut file).expect("the encoding must be known");
        let mut query = ExtractDataQuery::default();
        ask(&mut query);
        let first_line = query.from.map_or(1, NonZeroUsize::get);
        assert!(line_marks::plan(version, encoding.encoding, first_line).start.is_some(), "the runtime must know a mark ahead of line {first_line}: {:?}", line_marks::tests::marks_of(path));

        let with_marks = summary_of(&events_of_part(path, &ask).await);
        (without_marks, with_marks)
    }

    /// A part of a large text file starts at a mark ahead of it instead of at the start of the file,
    /// and reads exactly what a read from the start would: the same lines under the same numbers,
    /// and a passage across its edge removed all the same.
    #[tokio::test]
    async fn a_part_of_a_large_text_file_starts_at_a_mark_ahead_of_it() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("journal.txt");
        std::fs::write(&path, large_text_with_a_passage()).expect("the file must be writable");

        let (without_marks, with_marks) = part_without_and_with_marks(&path, |query| {
            query.from = unit(6_001);
            query.to = unit(6_003);
        }).await;

        assert_eq!(with_marks, without_marks);
        assert_eq!(with_marks[1], format!("Text 6001 {REDACTION_MARKER} and summarize the budget."), "got: {with_marks:?}");
        assert_eq!(with_marks[2], "Text 6002 line 06002 Ärger ß € é ø ş ł ж 日本 한 a\u{0308}", "got: {with_marks:?}");
        assert!(ends_with_a_finding(&with_marks), "got: {with_marks:?}");

        let text = std::fs::read(&path).expect("the file must be readable");
        for mark in line_marks::tests::marks_of(&path) {
            let byte = mark.byte as usize;
            assert_eq!(text[byte - 1], b'\n', "{mark:?}");
            assert_eq!(text[..byte].iter().filter(|&&byte| byte == b'\n').count() + 1, mark.line, "{mark:?}");
        }
    }

    /// Behind a mark, the first line of the file comes along all the same.
    #[tokio::test]
    async fn the_first_line_comes_along_with_a_part_behind_a_mark() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("measurements.csv");
        let content: String = std::iter::once("ort,wert\n".to_string())
            .chain((2..=9_000).map(|number| format!("Köln-Süd {number:05} ж 日本 한,{number}\n")))
            .collect();

        std::fs::write(&path, content).expect("the file must be writable");

        let (without_marks, with_marks) = part_without_and_with_marks(&path, |query| {
            query.from = unit(8_000);
            query.to = unit(8_001);
            query.with_first_line = true;
        }).await;

        assert_eq!(with_marks, without_marks);
        assert_eq!(with_marks[1..4], ["Text 1 ort,wert", "Text 8000 Köln-Süd 08000 ж 日本 한,8000", "Text 8001 Köln-Süd 08001 ж 日本 한,8001"], "got: {with_marks:?}");
    }

    /// Marks work in every encoding which keeps ASCII as it is, also where a character takes more
    /// than one byte, such as Shift_JIS, whose characters `表` and `ソ` end in the byte of `\`. UTF-16
    /// has no marks, and its parts read from the start of the file.
    #[tokio::test]
    async fn marks_work_in_every_encoding_which_keeps_ascii() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let lines = |text: &str| (1..=12_000).map(|number| format!("{number:05} {text}\n")).collect::<String>();
        for (name, encoding, text) in [
            ("windows-1252.txt", encoding_rs::WINDOWS_1252, "Ärger mit der Größe, ß € é ø"),
            ("shift_jis.txt", encoding_rs::SHIFT_JIS, "日本語の表示とソフトの能力"),
        ] {
            let path = directory.path().join(name);
            let content = lines(text);
            let (encoded, _, had_errors) = encoding.encode(&content);
            assert!(!had_errors, "the text must fit {name}");
            std::fs::write(&path, encoded.as_ref()).expect("the file must be writable");

            let (without_marks, with_marks) = part_without_and_with_marks(&path, |query| {
                query.from = unit(11_000);
                query.to = unit(11_001);
            }).await;

            assert_eq!(with_marks, without_marks, "{name}");
            assert_eq!(with_marks[1], format!("Text 11000 11000 {text}"), "{name}: {with_marks:?}");
        }

        let path = directory.path().join("utf-16.txt");
        let utf_16: Vec<u8> = [0xFF, 0xFE].into_iter().chain(lines("Ärger ж 日本 한").encode_utf16().flat_map(u16::to_le_bytes)).collect();
        std::fs::write(&path, utf_16).expect("the file must be writable");

        let summary = summary_of(&events_of_part(&path, |query| query.from = unit(11_000)).await);
        assert_eq!(summary[1], "Text 11000 11000 Ärger ж 日本 한", "got: {summary:?}");
        assert!(line_marks::tests::marks_of(&path).is_empty(), "UTF-16 has no marks");
    }

    /// A file which changed without changing its size or the time it changed no longer fits its
    /// marks. The runtime notices that the byte in front of the mark is no line break, forgets the
    /// marks, and reads the part from the start of the file.
    #[tokio::test]
    async fn a_mark_which_no_longer_starts_a_line_is_forgotten() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("journal.txt");
        let content = large_text_with_a_passage();
        std::fs::write(&path, &content).expect("the file must be writable");

        let inside_a_line = |near: usize| (near..).find(|&byte| content.as_bytes()[byte - 1] != b'\n' && content.is_char_boundary(byte)).expect("the text must go on") as u64;
        line_marks::tests::remember_marks(&path, vec![
            line_marks::LineMark { line: 4_000, byte: inside_a_line(100_000) },
            line_marks::LineMark { line: 5_000, byte: inside_a_line(200_000) },
        ]);

        let summary = summary_of(&events_of_part(&path, |query| {
            query.from = unit(8_000);
            query.to = unit(8_000);
        }).await);

        assert_eq!(summary[1], "Text 8000 line 08000 Ärger ß € é ø ş ł ж 日本 한 a\u{0308}", "got: {summary:?}");
        let text = content.as_bytes();
        for mark in line_marks::tests::marks_of(&path) {
            assert_eq!(text[mark.byte as usize - 1], b'\n', "a wrong mark must be gone: {mark:?}");
        }
    }

    #[tokio::test]
    async fn a_tsv_file_arrives_inside_a_csv_fence() {
        let extracted = extract_text_file_of_bytes("values.tsv", "name\tcity\nAda\tKöln\n".as_bytes()).await;
        assert_eq!(extracted.lines, vec!["```csv", "name\tcity", "Ada\tKöln", "```\n"]);
    }

    #[tokio::test]
    async fn the_first_line_comes_along_with_a_range_of_a_tsv_file() {
        let summary = summary_of_part("people.tsv", "name\tcity\nAda\tKöln\nGrace\tZürich\nMargaret\t東京\n", |query| {
            query.from = unit(3);
            query.to = unit(3);
            query.with_first_line = true;
        }).await;

        assert_eq!(summary, vec![
            "Facts csv line null",
            "Text 1 name\tcity",
            "Text 3 Grace\tZürich",
            "PartEnd complete=true resume=null more=true last=null",
        ]);
    }
}