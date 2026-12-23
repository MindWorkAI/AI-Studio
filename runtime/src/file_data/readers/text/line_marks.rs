//! Marks where the lines of large text files start, so that a part of such a file starts near
//! itself instead of at the start of the file, see `LineMarks`.
//!
//! Without them, every part of a text file reads all lines in front of it. An agent which reads
//! or searches a large file part by part would read the start of the file again with every part,
//! which takes time that grows with the square of the size of the file.

use std::collections::VecDeque;
use std::io::{Seek, SeekFrom};
use std::sync::{LazyLock, Mutex};
use crate::file_data::readers::text::read_up_to;
use crate::file_data::readers::text::encoding::TextFileVersion;
use crate::prompt_injection::CONTEXT_BYTES;
use encoding_rs::Encoding;

/// How far apart the marks of a file lie at least, in bytes of the file. Starting at the mark in
/// front of the last one ahead of a part, a reader reads at most twice as much in front of the
/// part, and always enough for the prompt-injection filter, see `CONTEXT_BYTES`.
const LINE_MARK_SPACING: u64 = 64 * 1024;

const _: () = assert!(LINE_MARK_SPACING as usize >= 4 * CONTEXT_BYTES);

/// How many marks the runtime keeps of one file. Beyond, it keeps marks twice as far apart, so
/// that the marks of a file of any size take at most 256 KiB.
const MAX_LINE_MARKS: usize = 16_384;

/// How many files the runtime keeps the marks of, enough for several agents which read files at
/// the same time. Only a file larger than `LINE_MARK_SPACING` has marks. The file read least
/// recently goes first.
const REMEMBERED_LINE_MARK_FILES: usize = 128;

/// How many bytes the marks of all files take at most, enough for about 128 files of 256 MiB or 32
/// files of 1 GiB and more. Beyond, the file read least recently goes first.
const MAX_LINE_MARK_BYTES: usize = 8 * 1024 * 1024;

/// Where a line of a text file starts.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(in crate::file_data) struct LineMark {
    /// The number of the line, counted from 1.
    pub(super) line: usize,

    /// The byte of the file at which the line starts, right behind the line break in front of it.
    pub(super) byte: u64,
}

/// The marks of one version of a text file, in the order of the file.
#[derive(Debug)]
struct LineMarks {
    marks: Vec<LineMark>,

    /// How far apart the marks lie at least, see `LINE_MARK_SPACING`.
    spacing: u64,
}

impl Default for LineMarks {
    fn default() -> Self {
        Self { marks: Vec::new(), spacing: LINE_MARK_SPACING }
    }
}

impl LineMarks {
    /// The mark a reader starts at for a part which begins with the given line: the mark in front
    /// of the last one ahead of the line, which lies at least `spacing` bytes ahead of it. `None`
    /// when the reader has to start at the start of the file.
    fn ahead_of(&self, line: usize) -> Option<LineMark> {
        let count = self.marks.partition_point(|mark| mark.line < line);
        count.checked_sub(2).map(|index| self.marks[index])
    }

    /// Adds a mark a reader learned, unless a known mark lies closer to it than `spacing`. Beyond
    /// `max_marks`, the marks lie twice as far apart.
    ///
    /// Every reader starts at the start of the file or at a known mark, so the marks cover the file
    /// from its start without a gap: a reader which goes through lines whose marks are known adds
    /// nothing, and one which goes beyond them adds its marks behind the last one.
    fn add(&mut self, mark: LineMark, max_marks: usize) {
        let index = self.marks.partition_point(|known| known.byte < mark.byte);
        let in_front = index.checked_sub(1).map_or(0, |in_front| self.marks[in_front].byte);
        let behind = self.marks.get(index).map(|behind| behind.byte);
        if mark.byte < in_front + self.spacing || behind.is_some_and(|behind| behind < mark.byte + self.spacing) {
            return;
        }

        self.marks.insert(index, mark);
        if self.marks.len() > max_marks {
            while self.marks.len() > max_marks {
                self.spacing *= 2;
                self.thin_out();
            }

            self.marks.shrink_to(max_marks);
        }
    }

    /// How many bytes the marks take, see `MAX_LINE_MARK_BYTES`.
    fn bytes(&self) -> usize {
        self.marks.capacity() * size_of::<LineMark>()
    }

    /// Keeps only marks which lie at least `spacing` apart, counted from the start of the file.
    fn thin_out(&mut self) {
        let spacing = self.spacing;
        let mut last_kept = 0;
        self.marks.retain(|mark| {
            let keep = mark.byte >= last_kept + spacing;
            if keep {
                last_kept = mark.byte;
            }

            keep
        });
    }
}

/// The marks of the text files read last.
struct LineMarkMemory {
    entries: VecDeque<(TextFileVersion, LineMarks)>,

    /// See `REMEMBERED_LINE_MARK_FILES`.
    max_files: usize,

    /// See `MAX_LINE_MARK_BYTES`.
    max_bytes: usize,
}

impl Default for LineMarkMemory {
    fn default() -> Self {
        Self { entries: VecDeque::new(), max_files: REMEMBERED_LINE_MARK_FILES, max_bytes: MAX_LINE_MARK_BYTES }
    }
}

impl LineMarkMemory {
    /// The marks of the given version of a file, which then counts as read most recently.
    fn recall(&mut self, version: &TextFileVersion) -> Option<&LineMarks> {
        let index = self.entries.iter().position(|(known, _)| known == version)?;
        let entry = self.entries.remove(index)?;
        self.entries.push_back(entry);
        self.entries.back().map(|(_, marks)| marks)
    }

    /// Adds the marks a reader learned of a file, in place of those of an older version of it.
    fn learn(&mut self, version: TextFileVersion, learned: impl IntoIterator<Item = LineMark>) {
        let mut marks = match self.entries.iter().position(|(known, _)| known.path == version.path) {
            Some(index) => match self.entries.remove(index) {
                Some((known, marks)) if known == version => marks,
                _ => LineMarks::default(),
            },

            None => LineMarks::default(),
        };

        for mark in learned {
            marks.add(mark, MAX_LINE_MARKS);
        }

        // The file just read stays, even when its marks alone take more than the bytes allowed:
        self.entries.push_back((version, marks));
        while self.entries.len() > self.max_files || (self.entries.len() > 1 && self.bytes() > self.max_bytes) {
            self.entries.pop_front();
        }
    }

    fn bytes(&self) -> usize {
        self.entries.iter().map(|(_, marks)| marks.bytes()).sum()
    }

    fn forget(&mut self, version: &TextFileVersion) {
        self.entries.retain(|(known, _)| known != version);
    }
}

static LINE_MARKS: LazyLock<Mutex<LineMarkMemory>> = LazyLock::new(Mutex::default);

/// How a reader goes through a text file: from which mark on, if any, and learning which marks.
pub(in crate::file_data) struct LineMarkPlan {
    /// The version of the file, or `None` when the reader learns no marks, see `plan`.
    version: Option<TextFileVersion>,

    /// The mark the reader may start at for its part.
    pub(super) start: Option<LineMark>,

    spacing: u64,
}

impl LineMarkPlan {
    /// What a reader learns about the lines of the file, starting at the given mark or at the start
    /// of the file.
    pub(in crate::file_data) fn learner(&self, start: Option<LineMark>) -> Option<LineMarkLearner> {
        let version = self.version.clone()?;
        Some(LineMarkLearner { version, scanner: LineMarkScanner::new(start, self.spacing) })
    }

    /// Forgets the marks of the file, whose mark turned out not to start a line, see
    /// `still_starts_a_line`. The file changed without changing its size or the time it changed.
    pub(super) fn forget_marks(&self) {
        if let Some(version) = &self.version
            && let Ok(mut memory) = LINE_MARKS.lock()
        {
            memory.forget(version);
        }
    }
}

/// Finds out how a reader goes through a text file for a part which starts with `first_line`.
///
/// Only an encoding which keeps ASCII as it is has marks: in all of them, the byte of a line break
/// is never part of another character, and nothing which comes before a line break changes how
/// the text behind it decodes. UTF-16 and ISO-2022-JP are read from the start of the file. So is
/// a file whose version is unknown, see `TextFileVersion::of`.
pub(in crate::file_data) fn plan(version: Option<TextFileVersion>, encoding: &'static Encoding, first_line: usize) -> LineMarkPlan {
    let Some(version) = version.filter(|_| encoding.is_ascii_compatible()) else {
        return LineMarkPlan { version: None, start: None, spacing: LINE_MARK_SPACING };
    };

    let (start, spacing) = match LINE_MARKS.lock() {
        Ok(mut memory) => match memory.recall(&version) {
            Some(marks) => (marks.ahead_of(first_line), marks.spacing),
            None => (None, LINE_MARK_SPACING),
        },

        Err(_) => (None, LINE_MARK_SPACING),
    };

    LineMarkPlan { version: Some(version), start, spacing }
}

/// Whether the byte in front of a mark is a line break, as it is when the file did not change
/// since the mark was learned. Leaves the file at an unknown position.
pub(super) fn still_starts_a_line(file: &mut std::fs::File, mark: LineMark) -> std::io::Result<bool> {
    let Some(byte_in_front) = mark.byte.checked_sub(1) else {
        return Ok(false);
    };

    file.seek(SeekFrom::Start(byte_in_front))?;
    let mut byte = [0];
    Ok(read_up_to(file, &mut byte)? == 1 && byte[0] == b'\n')
}

/// Notes where the lines of a text start while it is read, as marks at least `spacing` bytes
/// apart.
#[derive(Debug)]
struct LineMarkScanner {
    /// How many line breaks lie in front of what the scanner sees next.
    line_breaks: usize,

    /// The first byte at which the next mark may lie.
    next_mark_at: u64,

    spacing: u64,
    learned: Vec<LineMark>,
}

impl LineMarkScanner {
    fn new(start: Option<LineMark>, spacing: u64) -> Self {
        let (line_breaks, start_byte) = start.map_or((0, 0), |mark| (mark.line - 1, mark.byte));
        Self { line_breaks, next_mark_at: start_byte + spacing, spacing, learned: Vec::new() }
    }

    /// Looks at the next bytes of the text, which start at the given byte of the file.
    fn scan(&mut self, start_byte: u64, bytes: &[u8]) {
        let end_byte = start_byte + bytes.len() as u64;
        let mut rest = bytes;
        let mut rest_start = start_byte;
        while self.next_mark_at < end_byte {
            let search_from = self.next_mark_at.saturating_sub(rest_start) as usize;
            let Some(found) = rest[search_from..].iter().position(|&byte| byte == b'\n') else {
                break;
            };

            let line_break = search_from + found;
            self.line_breaks += count_line_breaks(&rest[..line_break]) + 1;

            let mark = LineMark { line: self.line_breaks + 1, byte: rest_start + line_break as u64 + 1 };
            self.learned.push(mark);
            self.next_mark_at = mark.byte + self.spacing;

            rest = &rest[line_break + 1..];
            rest_start = mark.byte;
        }

        self.line_breaks += count_line_breaks(rest);
    }
}

fn count_line_breaks(bytes: &[u8]) -> usize {
    bytes.iter().filter(|&&byte| byte == b'\n').count()
}

/// The marks a reader learns of a version of a text file.
///
/// The runtime remembers each mark as soon as the reader found it, before the lines behind it
/// leave the reader. Once a part ends, the app may ask for the next one right away, while the
/// reader of the last part still decodes a block nobody waits for any more.
pub(in crate::file_data) struct LineMarkLearner {
    version: TextFileVersion,
    scanner: LineMarkScanner,
}

impl LineMarkLearner {
    /// Looks at the next bytes of the file, which start at the given byte.
    pub(super) fn scan(&mut self, start_byte: u64, bytes: &[u8]) {
        self.scanner.scan(start_byte, bytes);
        if self.scanner.learned.is_empty() {
            return;
        }

        let learned = std::mem::take(&mut self.scanner.learned);
        if let Ok(mut memory) = LINE_MARKS.lock() {
            memory.learn(self.version.clone(), learned);
        }
    }
}

#[cfg(test)]
pub(super) mod tests {
    use super::*;
    use std::path::{Path, PathBuf};
    use std::time::SystemTime;

    /// The marks the runtime knows of a file, as a test sees them.
    pub(in crate::file_data) fn marks_of(path: &Path) -> Vec<LineMark> {
        let file = std::fs::File::open(path).expect("the file must be readable");
        let version = TextFileVersion::of(&path.to_string_lossy(), &file).expect("the version of the file must be known");
        LINE_MARKS.lock().expect("the memory must be usable").recall(&version).map(|marks| marks.marks.clone()).unwrap_or_default()
    }

    /// Lets the runtime know a mark of a file which may be wrong, as when the file changed in place.
    pub(in crate::file_data) fn remember_marks(path: &Path, marks: Vec<LineMark>) {
        let file = std::fs::File::open(path).expect("the file must be readable");
        let version = TextFileVersion::of(&path.to_string_lossy(), &file).expect("the version of the file must be known");
        LINE_MARKS.lock().expect("the memory must be usable").learn(version, marks);
    }

    /// Lines in several scripts, of different lengths, some blank, and one with a lone `\r`.
    fn text_of_lines(count: usize) -> Vec<u8> {
        (1..=count)
            .map(|number| match number % 7 {
                0 => String::from("\n"),
                1 => format!("{number} Ärger ß € é ø ş ł ж 日本 한 a\u{0308}\r\n"),
                2 => format!("{number}\rnoch\n"),
                _ => format!("{number} {}\n", "x".repeat(number % 53)),
            })
            .collect::<String>()
            .into_bytes()
    }

    /// Scans a text in blocks of the given sizes, one after the other and then again from the start.
    fn marks_of_text(text: &[u8], block_sizes: &[usize], spacing: u64) -> Vec<LineMark> {
        let mut scanner = LineMarkScanner::new(None, spacing);
        let mut position = 0;
        for &size in block_sizes.iter().cycle() {
            if position >= text.len() {
                break;
            }

            let end = (position + size).min(text.len());
            scanner.scan(position as u64, &text[position..end]);
            position = end;
        }

        scanner.learned
    }

    #[test]
    fn every_mark_starts_its_line_however_the_text_is_cut_into_blocks() {
        let text = text_of_lines(3_000);
        let expected = marks_of_text(&text, &[text.len()], 256);
        assert!(expected.len() > 100, "the text must hold many marks: {}", expected.len());

        for block_sizes in [&[1][..], &[7, 1, 300], &[255, 256, 257], &[4_096]] {
            assert_eq!(marks_of_text(&text, block_sizes, 256), expected, "blocks of {block_sizes:?}");
        }

        let mut last_byte = 0;
        for mark in &expected {
            let byte = mark.byte as usize;
            assert_eq!(text[byte - 1], b'\n', "{mark:?}");
            assert_eq!(count_line_breaks(&text[..byte]) + 1, mark.line, "{mark:?}");
            assert!(mark.byte >= last_byte + 256, "the marks must lie far enough apart: {mark:?}");
            last_byte = mark.byte;
        }
    }

    #[test]
    fn a_reader_which_starts_at_a_mark_learns_the_same_marks_behind_it() {
        let text = text_of_lines(3_000);
        let all = marks_of_text(&text, &[1_000], 256);
        let start = all[10];

        let mut scanner = LineMarkScanner::new(Some(start), 256);
        scanner.scan(start.byte, &text[start.byte as usize..]);
        assert_eq!(scanner.learned.first(), all.get(11), "the reader goes on as one which started at the start of the file");
        for mark in &scanner.learned {
            assert_eq!(count_line_breaks(&text[..mark.byte as usize]) + 1, mark.line, "{mark:?}");
        }
    }

    #[test]
    fn a_part_starts_at_the_mark_in_front_of_the_last_one_ahead_of_it() {
        let mut marks = LineMarks::default();
        for mark in [
            LineMark { line: 100, byte: LINE_MARK_SPACING },
            LineMark { line: 250, byte: 2 * LINE_MARK_SPACING },
            LineMark { line: 400, byte: 3 * LINE_MARK_SPACING },
        ] {
            marks.add(mark, MAX_LINE_MARKS);
        }

        assert_eq!(marks.ahead_of(1), None);
        assert_eq!(marks.ahead_of(250), None, "a single mark ahead of the part may lie right in front of it");
        assert_eq!(marks.ahead_of(251), Some(LineMark { line: 100, byte: LINE_MARK_SPACING }));
        assert_eq!(marks.ahead_of(400), Some(LineMark { line: 100, byte: LINE_MARK_SPACING }));
        assert_eq!(marks.ahead_of(401), Some(LineMark { line: 250, byte: 2 * LINE_MARK_SPACING }));
        assert_eq!(marks.ahead_of(usize::MAX), Some(LineMark { line: 250, byte: 2 * LINE_MARK_SPACING }));
    }

    #[test]
    fn marks_learned_twice_count_once_and_too_many_lie_further_apart() {
        let learned: Vec<LineMark> = (1..=100).map(|index| LineMark { line: index * 10, byte: index as u64 * LINE_MARK_SPACING }).collect();

        let mut marks = LineMarks::default();
        for &mark in learned.iter().chain(&learned[40..60]) {
            marks.add(mark, 1_000);
        }

        assert_eq!(marks.marks, learned);

        let mut few = LineMarks::default();
        for &mark in &learned {
            few.add(mark, 30);
        }

        assert!(few.marks.len() <= 30, "got {} marks", few.marks.len());
        assert_eq!(few.spacing, 4 * LINE_MARK_SPACING);
        assert_eq!(few.marks.last(), learned.last(), "the marks still reach as far as the reader went");
        assert!(few.marks.windows(2).all(|pair| pair[1].byte - pair[0].byte >= few.spacing && pair[0].line < pair[1].line));
    }

    #[test]
    fn a_mark_closer_to_a_known_one_than_the_spacing_adds_nothing() {
        let mut marks = LineMarks::default();
        for mark in [LineMark { line: 10, byte: LINE_MARK_SPACING }, LineMark { line: 30, byte: 3 * LINE_MARK_SPACING }] {
            marks.add(mark, MAX_LINE_MARKS);
        }

        for byte in [LINE_MARK_SPACING / 2, LINE_MARK_SPACING + 1, 2 * LINE_MARK_SPACING + 1, 3 * LINE_MARK_SPACING + 1] {
            marks.add(LineMark { line: 0, byte }, MAX_LINE_MARKS);
        }

        assert_eq!(marks.marks, [LineMark { line: 10, byte: LINE_MARK_SPACING }, LineMark { line: 30, byte: 3 * LINE_MARK_SPACING }]);

        marks.add(LineMark { line: 20, byte: 2 * LINE_MARK_SPACING }, MAX_LINE_MARKS);
        assert_eq!(marks.marks.len(), 3, "a mark which keeps the spacing on both sides fills the gap");
    }

    #[test]
    fn a_mark_is_known_as_soon_as_the_reader_found_it() {
        let version = TextFileVersion { path: PathBuf::from("/line-marks-test/a reader still at work.txt"), size: 1, modified: SystemTime::UNIX_EPOCH };
        let text = text_of_lines(20_000);
        let mut learner = plan(Some(version.clone()), encoding_rs::WINDOWS_1252, 1).learner(None).expect("an encoding which keeps ASCII must have marks");
        learner.scan(0, &text[..3 * LINE_MARK_SPACING as usize]);

        let known = LINE_MARKS.lock().expect("the memory must be usable").recall(&version).map(|marks| marks.marks.len());
        assert_eq!(known, Some(2), "the reader goes on, but the marks it found count already");
        drop(learner);
    }

    #[test]
    fn another_version_of_a_file_starts_without_marks() {
        let version = |size| TextFileVersion { path: PathBuf::from("/line-marks-test/notes.txt"), size, modified: SystemTime::UNIX_EPOCH };
        let mut memory = LineMarkMemory::default();
        memory.learn(version(1_000), vec![LineMark { line: 2, byte: LINE_MARK_SPACING }]);
        assert!(memory.recall(&version(1_000)).is_some());

        memory.learn(version(2_000), vec![LineMark { line: 5, byte: 2 * LINE_MARK_SPACING }]);
        assert!(memory.recall(&version(1_000)).is_none());
        assert_eq!(memory.recall(&version(2_000)).map(|marks| marks.marks.clone()), Some(vec![LineMark { line: 5, byte: 2 * LINE_MARK_SPACING }]));
    }

    #[test]
    fn the_memory_keeps_the_files_read_last() {
        let version = |number: usize| TextFileVersion { path: PathBuf::from(format!("/line-marks-test/{number}.txt")), size: 1, modified: SystemTime::UNIX_EPOCH };
        let mut memory = LineMarkMemory::default();
        for number in 0..REMEMBERED_LINE_MARK_FILES {
            memory.learn(version(number), vec![LineMark { line: 2, byte: LINE_MARK_SPACING }]);
        }

        assert!(memory.recall(&version(0)).is_some());
        memory.learn(version(REMEMBERED_LINE_MARK_FILES), vec![LineMark { line: 2, byte: LINE_MARK_SPACING }]);
        assert!(memory.recall(&version(0)).is_some(), "the file read last stays");
        assert!(memory.recall(&version(1)).is_none(), "the file read least recently goes");
    }

    #[test]
    fn the_memory_lets_files_go_once_their_marks_take_too_many_bytes() {
        let version = |number: usize| TextFileVersion { path: PathBuf::from(format!("/line-marks-test/large {number}.txt")), size: 1, modified: SystemTime::UNIX_EPOCH };
        let marks = || (1..=100).map(|index| LineMark { line: index * 10, byte: index as u64 * LINE_MARK_SPACING });
        let mut memory = LineMarkMemory { max_bytes: usize::MAX, ..LineMarkMemory::default() };
        memory.learn(version(0), marks());
        let bytes_of_one_file = memory.bytes();
        assert!(bytes_of_one_file >= 100 * size_of::<LineMark>(), "got {bytes_of_one_file} bytes");

        memory.max_bytes = 2 * bytes_of_one_file;
        memory.learn(version(1), marks());
        memory.learn(version(2), marks());
        assert!(memory.recall(&version(0)).is_none(), "the file read least recently goes");
        assert!(memory.recall(&version(1)).is_some() && memory.recall(&version(2)).is_some());

        memory.max_bytes = 1;
        memory.learn(version(3), marks());
        assert_eq!(memory.entries.len(), 1, "only the file read last stays");
        assert!(memory.recall(&version(3)).is_some(), "the file read last stays, however many bytes its marks take");
    }

    #[test]
    fn the_marks_of_a_file_of_any_size_take_at_most_256_kib() {
        let mut marks = LineMarks::default();
        for index in 1..=3 * MAX_LINE_MARKS as u64 {
            marks.add(LineMark { line: index as usize * 10, byte: index * LINE_MARK_SPACING }, MAX_LINE_MARKS);
        }

        assert!(marks.bytes() <= 256 * 1024, "got {} bytes", marks.bytes());
    }
}