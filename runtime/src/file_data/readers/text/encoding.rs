//! Finding the encoding of a text file, see `detect_text_encoding`, and remembering it.

use std::cmp::min;
use std::collections::VecDeque;
use std::path::PathBuf;
use std::sync::{LazyLock, Mutex};
use std::time::SystemTime;
use crate::file_data::error::{ExtractionError, ExtractionErrorCode, unreadable_file_error};
use crate::file_data::readers::text::{read_once, read_up_to, TEXT_READ_BLOCK_SIZE};
use chardetng::{EncodingDetector, Iso2022JpDetection, Utf8Detection};
use encoding_rs::{Encoding, UTF_8};

/// How many bytes we inspect for NUL bytes to tell binary content from text.
///
/// The .NET app reads the same number of bytes before it takes a file without a known extension for
/// text, cf. `ReadableTextDetection.PROBE_SIZE`. Change both together, so that both agree on what is
/// binary.
const BINARY_PROBE_SIZE: usize = 8_192;

// The probe for binary data looks into the first block only:
const _: () = assert!(TEXT_READ_BLOCK_SIZE >= BINARY_PROBE_SIZE);

/// The encoding a text file is read with.
#[derive(Clone, Copy, Debug)]
pub(in crate::file_data) struct TextEncoding {
    pub(in crate::file_data) encoding: &'static Encoding,

    /// Whether a byte order mark chose the encoding, rather than a guess from the content.
    pub(super) by_byte_order_mark: bool,
}

/// How many text files the runtime remembers the encoding of, see `TextEncodingMemory`.
const REMEMBERED_TEXT_ENCODINGS: usize = 256;

/// A text file as it was when its encoding was detected. Once the file changed, its size or the
/// time it changed differs, and it counts as another file.
#[derive(Clone, Debug, PartialEq, Eq)]
pub(in crate::file_data) struct TextFileVersion {
    pub(super) path: PathBuf,
    pub(super) size: u64,
    pub(super) modified: SystemTime,
}

impl TextFileVersion {
    /// The version of the open file, or `None` when the file system does not tell when it changed.
    pub(super) fn of(file_path: &str, file: &std::fs::File) -> Option<Self> {
        let metadata = file.metadata().ok()?;
        Some(Self {
            path: std::fs::canonicalize(file_path).ok()?,
            size: metadata.len(),
            modified: metadata.modified().ok()?,
        })
    }
}

/// The encodings of the text files read last.
///
/// An agent reads a large file in many parts, and each part would detect the encoding of the file
/// anew. The detection reads all of the file: a gigabyte takes a second in UTF-8, and about 50
/// seconds in Windows-1252. The memory keeps the least recently used file the shortest.
#[derive(Default)]
struct TextEncodingMemory {
    entries: VecDeque<(TextFileVersion, TextEncoding)>,
}

impl TextEncodingMemory {
    fn recall(&mut self, version: &TextFileVersion) -> Option<TextEncoding> {
        let index = self.entries.iter().position(|(known, _)| known == version)?;
        let entry = self.entries.remove(index)?;
        let encoding = entry.1;
        self.entries.push_back(entry);
        Some(encoding)
    }

    /// Remembers the encoding of a file, in place of the one of an older version of it.
    fn remember(&mut self, version: TextFileVersion, encoding: TextEncoding) {
        self.entries.retain(|(known, _)| known.path != version.path);
        if self.entries.len() >= REMEMBERED_TEXT_ENCODINGS {
            self.entries.pop_front();
        }

        self.entries.push_back((version, encoding));
    }
}

static TEXT_ENCODINGS: LazyLock<Mutex<TextEncodingMemory>> = LazyLock::new(Mutex::default);

/// Finds out which encoding the open text file uses, see `detect_text_encoding`, unless the runtime
/// remembers it from an earlier read of the same version of the file. Returns that version as well,
/// see `TextFileVersion::of`.
pub(super) fn text_encoding_of(file_path: &str, file: &mut std::fs::File) -> std::result::Result<(TextEncoding, Option<TextFileVersion>), ExtractionError> {
    let version = TextFileVersion::of(file_path, file);
    if let Some(known) = &version
        && let Ok(mut memory) = TEXT_ENCODINGS.lock()
        && let Some(encoding) = memory.recall(known)
    {
        return Ok((encoding, version.clone()));
    }

    let encoding = detect_text_encoding(file)?;
    if let Some(known) = version.clone()
        && let Ok(mut memory) = TEXT_ENCODINGS.lock()
    {
        memory.remember(known, encoding);
    }

    Ok((encoding, version))
}

/// Finds out which encoding a text file uses, no matter which one it is, and leaves the reader at
/// the start of the file again.
///
/// Insisting on UTF-8 is not enough in practice: text files written on Windows are frequently
/// encoded in Windows-1252, where umlauts are single bytes which UTF-8 rejects. Such a file used
/// to look like it was not text at all.
fn detect_text_encoding<R: std::io::Read + std::io::Seek>(reader: &mut R) -> std::result::Result<TextEncoding, ExtractionError> {
    let mut block = vec![0; TEXT_READ_BLOCK_SIZE];
    let length = read_up_to(reader, &mut block).map_err(|error| unreadable_file_error(&error))?;
    let first_block = &block[..length];

    //
    // A byte order mark is authoritative and also covers UTF-16, which the detector below does not
    // recognize. We therefore check it first; the decoder acts on it by itself.
    //
    if let Some((encoding, _)) = Encoding::for_bom(first_block) {
        reader.rewind().map_err(|error| unreadable_file_error(&error))?;
        return Ok(TextEncoding { encoding, by_byte_order_mark: true });
    }

    //
    // Without a byte order mark, every byte sequence decodes into *something*, so the decoder can
    // no longer tell us that a file is binary. NUL bytes do: they do not occur in text, and after
    // the check above no UTF-16 file can reach this point.
    //
    let probe_length = min(first_block.len(), BINARY_PROBE_SIZE);
    if first_block[..probe_length].contains(&0) {
        return Err(ExtractionError::new(
            ExtractionErrorCode::NotTextContent,
            "The file contains binary data and is not a text file.",
        ));
    }

    //
    // Most text files are UTF-8, and for those the detector below needs no guess: it takes a file
    // for UTF-8 exactly when all of it is valid UTF-8. The check of the standard library comes to
    // the same answer at the speed of the disk, while the detector reads about 20 MiB per second,
    // and 1.4 MiB in a development build: a CSV of measurements with 1 GB took 49 seconds, or 12
    // minutes, just to find out its encoding.
    //
    if is_utf8_for_the_detector(reader, first_block).map_err(|error| unreadable_file_error(&error))? {
        reader.rewind().map_err(|error| unreadable_file_error(&error))?;
        return Ok(TextEncoding { encoding: UTF_8, by_byte_order_mark: false });
    }

    reader.seek(std::io::SeekFrom::Start(length as u64)).map_err(|error| unreadable_file_error(&error))?;

    //
    // Both options are about untrusted web content which may run scripts, which is not what we
    // read here: these are local files the user picked, so allowing both guesses gives the better
    // detection.
    //
    // The detector sees the whole file, block by block, which leads to the very same guess as
    // seeing it at once. A file whose first umlaut comes late would be taken for UTF-8 otherwise.
    //
    let mut detector = EncodingDetector::new(Iso2022JpDetection::Allow);
    detector.feed(first_block, false);
    loop {
        let length = read_once(reader, &mut block).map_err(|error| unreadable_file_error(&error))?;
        if length == 0 {
            break;
        }

        detector.feed(&block[..length], false);
    }

    detector.feed(&[], true);
    reader.rewind().map_err(|error| unreadable_file_error(&error))?;
    Ok(TextEncoding { encoding: detector.guess(None, Utf8Detection::Allow), by_byte_order_mark: false })
}

/// The byte which starts an escape sequence, such as those of ISO-2022-JP.
const ESCAPE: u8 = 0x1B;

/// Whether the encoding detector would take a text for UTF-8, which it does exactly when all of
/// the text is valid UTF-8; reads the text on from its first block, which was read already.
///
/// The one exception is a text of ASCII only with escape sequences, which the detector may take
/// for ISO-2022-JP. Such a text counts as not UTF-8 here, so that the detector decides.
fn is_utf8_for_the_detector<R: std::io::Read>(reader: &mut R, first_block: &[u8]) -> std::io::Result<bool> {
    // A block may end in the middle of a character, whose at most three bytes go to the next one:
    let mut buffer = vec![0; TEXT_READ_BLOCK_SIZE + 3];
    buffer[..first_block.len()].copy_from_slice(first_block);

    let mut filled = first_block.len();
    let mut has_non_ascii = false;
    let mut has_escape = false;
    loop {
        let bytes = &buffer[..filled];
        let valid_length = match std::str::from_utf8(bytes) {
            Ok(_) => filled,

            // The block ends in the middle of a character:
            Err(error) if error.error_len().is_none() => error.valid_up_to(),

            Err(_) => return Ok(false),
        };

        if !has_non_ascii {
            has_non_ascii = !bytes[..valid_length].is_ascii();
            has_escape |= bytes[..valid_length].contains(&ESCAPE);
        }

        let unfinished = filled - valid_length;
        buffer.copy_within(valid_length..filled, 0);

        let read = read_once(reader, &mut buffer[unfinished..])?;
        if read == 0 {
            // A file which ends in the middle of a character is not valid UTF-8:
            return Ok(unfinished == 0 && (has_non_ascii || !has_escape));
        }

        filled = unfinished + read;
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::file_data::test_support::{error_codes_of, events_of_part, extract_text_file_of_bytes, summary_of, unit};

    /// The encoding is guessed from the whole file, not from its first block: a CSV written on
    /// Windows often has its first umlaut far down.
    #[tokio::test]
    async fn the_encoding_of_a_text_file_is_guessed_from_all_of_it() {
        let ascii_lines = "Ordinary line of measurements, 1.0, 2.0, 3.0\n".repeat(2 * TEXT_READ_BLOCK_SIZE / 40);
        let last_line = "Grüße aus Köln, schöne Straße";
        let text = format!("{ascii_lines}{last_line}");
        let (encoded, _, had_errors) = encoding_rs::WINDOWS_1252.encode(&text);
        assert!(!had_errors);
        assert!(encoded[..TEXT_READ_BLOCK_SIZE].is_ascii(), "the first block must hold no umlaut");

        let extracted = extract_text_file_of_bytes("notes.txt", &encoded).await;
        assert_eq!(extracted.lines.last().map(String::as_str), Some(last_line));
    }

    /// What the encoding detector alone guesses for a whole text, as the reader did before it
    /// checked for UTF-8 itself.
    fn guess_of_the_detector(bytes: &[u8]) -> &'static Encoding {
        let mut detector = EncodingDetector::new(Iso2022JpDetection::Allow);
        detector.feed(bytes, true);
        detector.guess(None, Utf8Detection::Allow)
    }

    /// The check for UTF-8 only saves the time of the detector: every text gets the encoding the
    /// detector would have guessed, also when a character spans two blocks, the text ends in the
    /// middle of one, or the first invalid byte comes after the first block.
    #[test]
    fn the_check_for_utf_8_chooses_the_encoding_the_detector_would_guess() {
        let ascii_block = "a".repeat(TEXT_READ_BLOCK_SIZE);
        let windows_1252 = |text: &str| encoding_rs::WINDOWS_1252.encode(text).0.into_owned();
        let texts: Vec<(&str, Vec<u8>)> = vec![
            ("an empty text", Vec::new()),
            ("ASCII", b"name,value\nalpha,1\n".to_vec()),
            ("UTF-8 of several scripts", "Grüße aus Köln: ä ß € é ø ş ł ж 日本 한 😀".as_bytes().to_vec()),
            ("a decomposed umlaut", "a\u{308}".as_bytes().to_vec()),
            ("ISO-2022-JP", b"\x1B$B$3$s$K$A$O\x1B(B".to_vec()),
            ("ASCII with a color code", b"\x1B[31mred\x1B[0m".to_vec()),
            ("UTF-8 with an escape byte", "\x1B$B Grüße".as_bytes().to_vec()),
            ("Windows-1252", windows_1252("Grüße aus Köln")),
            ("an invalid byte", b"ab\xFFcd".to_vec()),
            ("an unfinished character at the end", b"abc\xC3".to_vec()),
            ("an umlaut across two blocks", format!("{}ä", &ascii_block[1..]).into_bytes()),
            ("an emoji across two blocks", format!("{}😀 end", &ascii_block[2..]).into_bytes()),
            ("an unfinished character after the first block", format!("{ascii_block}abc\u{FFFD}").into_bytes()[..TEXT_READ_BLOCK_SIZE + 5].to_vec()),
            ("Windows-1252 after the first block", [ascii_block.as_bytes(), &windows_1252("Grüße")].concat()),
            ("UTF-8, then Windows-1252", [ascii_block.as_bytes(), "Grüße ".as_bytes(), &ascii_block.as_bytes()[..100], &windows_1252("Köln")].concat()),
        ];

        for (description, bytes) in &texts {
            let mut reader = std::io::Cursor::new(bytes.as_slice());
            let detected = match detect_text_encoding(&mut reader) {
                Ok(encoding) => encoding,
                Err(error) => panic!("{description}: the encoding must be detected, but {:?}", error.code),
            };

            assert_eq!(detected.encoding.name(), guess_of_the_detector(bytes).name(), "{description}");
            assert!(!detected.by_byte_order_mark, "{description}");
            assert_eq!(reader.position(), 0, "{description}: the reader must be back at the start");
        }
    }

    fn version_of(path: &str, size: u64) -> TextFileVersion {
        TextFileVersion { path: PathBuf::from(path), size, modified: SystemTime::UNIX_EPOCH }
    }

    fn encoding_named(memory: &mut TextEncodingMemory, version: &TextFileVersion) -> Option<&'static str> {
        memory.recall(version).map(|known| known.encoding.name())
    }

    /// The memory of encodings knows each version of a file apart, keeps the latest version of a
    /// file only, and forgets the file used least recently once it is full.
    #[test]
    fn the_memory_of_encodings_keeps_the_files_used_last() {
        let windows_1252 = TextEncoding { encoding: encoding_rs::WINDOWS_1252, by_byte_order_mark: false };
        let utf_8 = TextEncoding { encoding: UTF_8, by_byte_order_mark: false };
        let mut memory = TextEncodingMemory::default();

        let measurements = version_of("/data/Messwerte ä ß € é ø ş ł ж 日本 한.csv", 1_000);
        memory.remember(measurements.clone(), windows_1252);
        assert_eq!(encoding_named(&mut memory, &measurements), Some("windows-1252"));
        assert_eq!(encoding_named(&mut memory, &version_of("/data/Messwerte ä ß € é ø ş ł ж 日本 한.csv", 1_001)), None, "a changed size makes another version");

        let changed = TextFileVersion { modified: SystemTime::UNIX_EPOCH + std::time::Duration::from_secs(1), ..measurements.clone() };
        assert_eq!(encoding_named(&mut memory, &changed), None, "a changed time makes another version");

        memory.remember(changed.clone(), utf_8);
        assert_eq!(encoding_named(&mut memory, &changed), Some("UTF-8"));
        assert_eq!(encoding_named(&mut memory, &measurements), None, "the older version of the file is forgotten");

        let others: Vec<TextFileVersion> = (1..REMEMBERED_TEXT_ENCODINGS).map(|number| version_of(&format!("/data/{number}.txt"), 1)).collect();
        for other in &others {
            memory.remember(other.clone(), utf_8);
        }

        assert_eq!(encoding_named(&mut memory, &changed), Some("UTF-8"), "the memory holds {REMEMBERED_TEXT_ENCODINGS} files");

        memory.remember(version_of("/data/new.txt", 1), utf_8);
        assert_eq!(encoding_named(&mut memory, &others[0]), None, "the file used least recently goes first");
        assert_eq!(encoding_named(&mut memory, &changed), Some("UTF-8"), "the file just recalled stays");
    }

    /// A text file which changed since its last read is read in its new encoding, also when its
    /// size stayed the same.
    #[tokio::test]
    async fn a_changed_text_file_is_read_in_its_new_encoding() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("Köln.txt");
        let write = |bytes: &[u8], seconds: u64| {
            std::fs::write(&path, bytes).expect("the text file must be writable");
            let file = std::fs::File::options().write(true).open(&path).expect("the text file must open");
            file.set_modified(SystemTime::UNIX_EPOCH + std::time::Duration::from_secs(seconds)).expect("the time of the change must be settable");
        };

        let (windows_1252, _, _) = encoding_rs::WINDOWS_1252.encode("Köln!");
        write(&windows_1252, 1_000_000);

        let read = || async { summary_of(&events_of_part(&path, |query| query.to = unit(1)).await) };
        let remembered = || {
            let file = std::fs::File::open(&path).expect("the text file must open");
            let version = TextFileVersion::of(path.to_str().expect("the path is UTF-8"), &file).expect("the file system tells when the file changed");
            TEXT_ENCODINGS.lock().expect("the memory of encodings must be usable").recall(&version).map(|known| known.encoding.name())
        };

        assert_eq!(read().await[1], "Text 1 Köln!");
        assert_eq!(remembered(), Some("windows-1252"));
        assert_eq!(read().await[1], "Text 1 Köln!", "the encoding remembered reads the same");

        assert_eq!("Köln".len(), windows_1252.len());
        write("Köln".as_bytes(), 1_000_010);
        assert_eq!(remembered(), None, "the changed file is another one");
        assert_eq!(read().await[1], "Text 1 Köln");
        assert_eq!(remembered(), Some("UTF-8"));
    }

    #[tokio::test]
    async fn a_text_file_in_utf_16_with_a_byte_order_mark_is_read() {
        let text = "Grüße\r\naus Köln";
        let mut bytes = vec![0xFF, 0xFE];
        bytes.extend(text.encode_utf16().flat_map(u16::to_le_bytes));

        let extracted = extract_text_file_of_bytes("notes.txt", &bytes).await;
        assert_eq!(extracted.lines, vec!["Grüße", "aus Köln"]);
    }

    #[tokio::test]
    async fn a_text_file_with_binary_data_is_refused() {
        assert_eq!(error_codes_of("notes.txt", b"Header\n\x00\x01\x02 binary").await, vec!["NOT_TEXT_CONTENT"]);
    }
}