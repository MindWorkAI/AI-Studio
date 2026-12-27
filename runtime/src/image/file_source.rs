//! The file a decoder reads an image from, piece by piece.

use std::io::{BufRead, BufReader, Error, ErrorKind, Read, Result, Seek, SeekFrom};

/// How much of the file is kept in memory. No segment of a JPEG header is larger than that.
const BUFFER_BYTES: usize = 64 * 1024;

/// Reads a file through a buffer, in the way the decoders of images need it.
///
/// A plain [`BufReader`] does not serve them well, `zune-jpeg` above all:
///
/// - `zune-jpeg` goes back a few bytes after nearly every byte 0xFF, and asks for its position
///   again and again. [`BufReader::seek`] throws the buffer away each time, so the same part of the
///   file would be read over and over. Here, a jump within the buffer keeps the buffer.
/// - Some of its reads take fewer bytes than they asked for as the end of the file and go on with
///   zeros. [`BufReader::read`] returns fewer bytes at the end of each buffer, though. Here, a read
///   ends early only at the end of the file.
/// - It also takes a failed read for the end of the file and returns an image whose rest is gray,
///   e.g., once the connection to a network drive is lost. Here, the first failure is kept, see
///   [`FileSource::into_failure`].
pub(super) struct FileSource<R> {
    reader: BufReader<R>,

    /// Where the next read starts, counted from the start of the file.
    position: u64,

    /// The first failed access to the file. No further access is tried after it: on a lost network
    /// drive, each one might wait for its timeout again.
    failure: Option<Error>,
}

impl<R: Read + Seek> FileSource<R> {
    /// Reads the given file from its start.
    pub(super) fn new(mut file: R) -> Result<Self> {
        file.rewind()?;
        Ok(Self {
            reader: BufReader::with_capacity(BUFFER_BYTES, file),
            position: 0,
            failure: None,
        })
    }

    /// How many bytes the file has. The position stays the same.
    pub(super) fn byte_count(&mut self) -> Result<u64> {
        let position = self.position;
        let byte_count = self.seek(SeekFrom::End(0))?;
        self.seek(SeekFrom::Start(position))?;
        Ok(byte_count)
    }

    /// The first failed access to the file, if there was one.
    ///
    /// Whatever a decoder returned after it is worthless, even when it reported a success.
    pub(super) fn into_failure(self) -> Option<Error> {
        self.failure
    }

    /// Keeps the first failure and returns one of the same kind for the decoder.
    fn fail(&mut self, error: Error) -> Error {
        let kind = error.kind();
        self.failure.get_or_insert(error);
        Error::from(kind)
    }

    /// Refuses any further access once one failed.
    fn ensure_intact(&self) -> Result<()> {
        match &self.failure {
            Some(error) => Err(Error::from(error.kind())),
            None => Ok(()),
        }
    }
}

impl<R: Read + Seek> Read for FileSource<R> {
    fn read(&mut self, target: &mut [u8]) -> Result<usize> {
        let mut filled = 0;
        while filled < target.len() {
            let available = self.fill_buf()?;
            if available.is_empty() {
                break;
            }

            let count = available.len().min(target.len() - filled);
            target[filled..filled + count].copy_from_slice(&available[..count]);
            self.consume(count);
            filled += count;
        }

        Ok(filled)
    }
}

impl<R: Read + Seek> BufRead for FileSource<R> {
    fn fill_buf(&mut self) -> Result<&[u8]> {
        self.ensure_intact()?;
        while self.reader.buffer().is_empty() {
            match self.reader.fill_buf() {
                Ok(_) => break,
                Err(error) if error.kind() == ErrorKind::Interrupted => {}
                Err(error) => return Err(self.fail(error)),
            }
        }

        Ok(self.reader.buffer())
    }

    fn consume(&mut self, amount: usize) {
        let amount = amount.min(self.reader.buffer().len());
        self.reader.consume(amount);
        self.position += amount as u64;
    }
}

impl<R: Read + Seek> Seek for FileSource<R> {
    fn seek(&mut self, target: SeekFrom) -> Result<u64> {
        self.ensure_intact()?;
        let position = match target {
            SeekFrom::Start(position) => Some(position),
            SeekFrom::Current(offset) => self.position.checked_add_signed(offset),

            SeekFrom::End(_) => {
                return match self.reader.seek(target) {
                    Ok(position) => {
                        self.position = position;
                        Ok(position)
                    }

                    Err(error) => Err(self.fail(error)),
                };
            }
        };

        let Some(position) = position else {
            return Err(Error::new(ErrorKind::InvalidInput, "The position lies before the start of the file."));
        };

        let Some(offset) = position.checked_signed_diff(self.position) else {
            return Err(Error::new(ErrorKind::InvalidInput, "The position lies too far away."));
        };

        //
        // Unlike seek, seek_relative keeps the buffer when the new position lies within it:
        //
        if let Err(error) = self.reader.seek_relative(offset) {
            return Err(self.fail(error));
        }

        self.position = position;
        Ok(position)
    }

    fn stream_position(&mut self) -> Result<u64> {
        Ok(self.position)
    }
}

#[cfg(test)]
pub(super) mod tests {
    use super::*;
    use std::cell::Cell;
    use std::io::Cursor;
    use std::rc::Rc;

    /// What the decoder and the buffer asked the file for.
    #[derive(Default)]
    pub(in crate::image) struct AccessCounter {
        /// How many reads reached the file.
        pub(in crate::image) reads: Cell<usize>,

        /// How many bytes all of them returned.
        pub(in crate::image) bytes: Cell<u64>,

        /// The most bytes one of them asked for.
        pub(in crate::image) largest_read: Cell<usize>,
    }

    /// A file in memory which counts each access and may break at some position.
    pub(in crate::image) struct CountingFile {
        content: Cursor<Vec<u8>>,
        breaks_at: Option<u64>,
        counter: Rc<AccessCounter>,
    }

    impl CountingFile {
        pub(in crate::image) fn new(content: Vec<u8>) -> Self {
            Self { content: Cursor::new(content), breaks_at: None, counter: Rc::default() }
        }

        /// A file whose reads fail from the given position on, like one on a lost network drive.
        pub(in crate::image) fn breaking_at(content: Vec<u8>, position: u64) -> Self {
            Self { breaks_at: Some(position), ..Self::new(content) }
        }

        pub(in crate::image) fn counter(&self) -> Rc<AccessCounter> {
            Rc::clone(&self.counter)
        }
    }

    impl Read for CountingFile {
        fn read(&mut self, target: &mut [u8]) -> Result<usize> {
            self.counter.reads.set(self.counter.reads.get() + 1);
            self.counter.largest_read.set(self.counter.largest_read.get().max(target.len()));

            let mut allowed = target.len();
            if let Some(end) = self.breaks_at {
                allowed = allowed.min(end.saturating_sub(self.content.position()) as usize);
                if allowed == 0 {
                    return Err(Error::new(ErrorKind::ConnectionAborted, "The drive is gone."));
                }
            }

            let count = self.content.read(&mut target[..allowed])?;
            self.counter.bytes.set(self.counter.bytes.get() + count as u64);
            Ok(count)
        }
    }

    impl Seek for CountingFile {
        fn seek(&mut self, target: SeekFrom) -> Result<u64> {
            self.content.seek(target)
        }
    }

    /// Bytes which look random but are the same on every run.
    fn sample_bytes(length: usize) -> Vec<u8> {
        let mut state: u32 = 0x1234_5678;
        (0..length).map(|_| next_random(&mut state) as u8).collect()
    }

    fn next_random(state: &mut u32) -> u32 {
        *state = state.wrapping_mul(1_664_525).wrapping_add(1_013_904_223);
        *state >> 8
    }

    #[test]
    fn reads_and_jumps_like_a_file_in_memory() {
        let content = sample_bytes(3 * BUFFER_BYTES + 1_234);
        let mut expected = Cursor::new(content.clone());
        let mut source = FileSource::new(CountingFile::new(content.clone())).unwrap();
        let mut state = 42;

        for step in 0..20_000 {
            let amount = next_random(&mut state) as usize;
            let position = expected.position();
            match next_random(&mut state) % 8 {
                0 => {
                    let target = SeekFrom::Start((amount % content.len()) as u64);
                    assert_eq!(source.seek(target).unwrap(), expected.seek(target).unwrap(), "step {step}");
                }

                1 => {
                    let target = SeekFrom::End(-((amount % content.len()) as i64));
                    assert_eq!(source.seek(target).unwrap(), expected.seek(target).unwrap(), "step {step}");
                }

                2 | 3 => {
                    let target = SeekFrom::Current(-((amount as u64 % 7).min(position) as i64));
                    assert_eq!(source.seek(target).unwrap(), expected.seek(target).unwrap(), "step {step}");
                }

                _ => {
                    let length = amount % 9_000;
                    let (mut actual_bytes, mut expected_bytes) = (vec![0; length], vec![0; length]);
                    let actual_count = source.read(&mut actual_bytes).unwrap();
                    assert_eq!(actual_count, expected.read(&mut expected_bytes).unwrap(), "step {step}");
                    assert_eq!(actual_bytes, expected_bytes, "step {step}");
                }
            }

            assert_eq!(source.stream_position().unwrap(), expected.position(), "step {step}");
        }
    }

    #[test]
    fn a_short_jump_back_keeps_the_buffer() {
        let file = CountingFile::new(sample_bytes(BUFFER_BYTES));
        let counter = file.counter();
        let mut source = FileSource::new(file).unwrap();
        let mut bytes = [0; 4];

        for _ in 0..1_000 {
            source.read_exact(&mut bytes).unwrap();
            source.seek(SeekFrom::Current(-4)).unwrap();
            source.stream_position().unwrap();
            source.read_exact(&mut bytes).unwrap();
        }

        assert_eq!(counter.reads.get(), 1);
        assert_eq!(counter.bytes.get(), BUFFER_BYTES as u64);
    }

    #[test]
    fn a_read_ends_early_only_at_the_end_of_the_file() {
        let content = sample_bytes(BUFFER_BYTES + 10);
        let mut source = FileSource::new(CountingFile::new(content.clone())).unwrap();
        source.seek(SeekFrom::Start(BUFFER_BYTES as u64 - 3)).unwrap();

        let mut bytes = [0; 8];
        assert_eq!(source.read(&mut bytes).unwrap(), 8, "The read goes past the end of the first buffer.");
        assert_eq!(bytes, content[BUFFER_BYTES - 3..BUFFER_BYTES + 5]);
        assert_eq!(source.read(&mut bytes).unwrap(), 5, "Only five bytes are left.");
        assert_eq!(source.read(&mut bytes).unwrap(), 0);
        assert!(source.into_failure().is_none(), "The end of a file is no failure.");
    }

    #[test]
    fn counting_the_bytes_keeps_the_position() {
        let mut source = FileSource::new(CountingFile::new(sample_bytes(100))).unwrap();
        source.seek(SeekFrom::Start(40)).unwrap();
        assert_eq!(source.byte_count().unwrap(), 100);
        assert_eq!(source.stream_position().unwrap(), 40);

        let mut rest = Vec::new();
        source.read_to_end(&mut rest).unwrap();
        assert_eq!(rest, sample_bytes(100)[40..]);
    }

    #[test]
    fn a_position_before_the_start_is_refused_but_does_not_break_the_source() {
        let mut source = FileSource::new(CountingFile::new(vec![1, 2, 3])).unwrap();
        assert_eq!(source.seek(SeekFrom::Current(-1)).unwrap_err().kind(), ErrorKind::InvalidInput);

        let mut bytes = Vec::new();
        source.read_to_end(&mut bytes).unwrap();
        assert_eq!(bytes, [1, 2, 3]);
        assert!(source.into_failure().is_none());
    }

    #[test]
    fn the_first_failure_is_kept_and_ends_all_access() {
        let file = CountingFile::breaking_at(sample_bytes(100), 60);
        let counter = file.counter();
        let mut source = FileSource::new(file).unwrap();
        let mut bytes = [0; 60];
        source.read_exact(&mut bytes).unwrap();

        assert_eq!(source.read(&mut bytes).unwrap_err().kind(), ErrorKind::ConnectionAborted);
        let reads = counter.reads.get();
        assert!(source.read(&mut bytes).is_err());
        assert!(source.fill_buf().is_err());
        assert!(source.seek(SeekFrom::Start(0)).is_err());
        assert_eq!(counter.reads.get(), reads, "The file is left alone after the failure.");
        assert_eq!(source.into_failure().unwrap().to_string(), "The drive is gone.");
    }
}