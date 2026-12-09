//! Checks the package of an Office document before a reader unpacks it.
//!
//! Word, PowerPoint, Excel, and OpenDocument files are ZIP archives of many parts, which their
//! readers unpack into memory. Reading only the table of contents first bounds what unpacking may
//! take: the `zip` crate stops reading a part as soon as it grows beyond the size stated for it, so
//! the stated sizes are an upper bound.

use std::fs::File;
use std::path::Path;

use log::{debug, warn};
use zip::ZipArchive;

use crate::file_data::{ExtractionError, ExtractionErrorCode};

/// The most parts a package may have. A large presentation has a few thousand of them: every slide,
/// layout, and picture is one.
const MAX_PARTS: usize = 10_000;

/// How much a package may grow when it is unpacked, in bytes: the sum of what each part grows by.
///
/// Text compresses well and counts with all it grows by, while pictures and videos hardly compress
/// and hardly count. A presentation with a large video therefore passes, and so does a document of
/// several hundred megabytes of text.
const MAX_GROWTH_BYTES: u64 = 1024 * 1024 * 1024;

/// The limits of a package. Tests pass small ones.
#[derive(Debug, Clone, Copy)]
pub(crate) struct PackageLimits {
    pub max_parts: usize,
    pub max_growth_bytes: u64,
}

impl PackageLimits {
    pub(crate) const DEFAULT: Self = Self { max_parts: MAX_PARTS, max_growth_bytes: MAX_GROWTH_BYTES };
}

/// Checks the package of an Office document with the default limits, off the worker, see `check`.
pub(crate) async fn check_off_worker(file_path: &str) -> Result<(), ExtractionError> {
    let path = file_path.to_owned();
    match tokio::task::spawn_blocking(move || check(Path::new(&path), PackageLimits::DEFAULT)).await {
        Ok(result) => result,
        Err(error) => Err(ExtractionError::new(ExtractionErrorCode::Internal, format!("The package of the document could not be checked: {error}"))),
    }
}

/// Refuses a package which has too many parts, or which would grow too much when unpacked.
///
/// Only the table of contents is read, and nothing is unpacked. A file which is no ZIP archive, such
/// as a legacy Excel file, passes, and so does one whose table of contents cannot be read: its reader
/// decides about it as before, and names a broken file in its own words.
pub(crate) fn check(path: &Path, limits: PackageLimits) -> Result<(), ExtractionError> {
    let Ok(file) = File::open(path) else {
        return Ok(());
    };

    let archive = match ZipArchive::new(file) {
        Ok(archive) => archive,
        Err(error) => {
            debug!("'{}' is no package whose table of contents can be read, so it is not checked: {error}", path.display());
            return Ok(());
        },
    };

    if archive.len() > limits.max_parts {
        warn!("Refused to read '{}': its package has {} parts, more than {}.", path.display(), archive.len(), limits.max_parts);
        return Err(ExtractionError::new(
            ExtractionErrorCode::PackageTooLarge,
            format!("The document has {} parts, more than the {} which are read.", archive.len(), limits.max_parts),
        ));
    }

    let mut growth: u64 = 0;
    for index in 0..archive.len() {
        let Ok(entry) = archive.by_index_data(index) else {
            continue;
        };

        growth = growth.saturating_add(entry.size().saturating_sub(entry.compressed_size()));
        if growth > limits.max_growth_bytes {
            warn!("Refused to read '{}': its package would grow by more than {} bytes when unpacked.", path.display(), limits.max_growth_bytes);
            return Err(ExtractionError::new(
                ExtractionErrorCode::PackageTooLarge,
                format!("The document would grow by more than {} bytes when unpacked.", limits.max_growth_bytes),
            ));
        }
    }

    Ok(())
}

#[cfg(test)]
pub(crate) mod tests {
    use super::*;
    use std::io::Write;
    use zip::write::SimpleFileOptions;
    use zip::{CompressionMethod, ZipWriter};

    const SMALL_LIMITS: PackageLimits = PackageLimits { max_parts: 10, max_growth_bytes: 1024 * 1024 };

    /// Writes a package of the given parts, each with its name, its content, and how it is stored.
    pub(crate) fn write_package(path: &Path, parts: &[(&str, &[u8], CompressionMethod)]) {
        let mut writer = ZipWriter::new(File::create(path).expect("the package must be writable"));
        for (name, content, method) in parts {
            writer.start_file(*name, SimpleFileOptions::default().compression_method(*method)).expect("a part must be addable");
            writer.write_all(content).expect("a part must be writable");
        }

        writer.finish().expect("the package must be finishable");
    }

    /// Writes a small Word document whose table of contents states the given size for its text,
    /// while the text itself stays small.
    pub(crate) fn write_document_stating_size(path: &Path, stated_size: u32) {
        write_package(path, &[("word/document.xml", b"<w:document/>", CompressionMethod::Stored)]);

        //
        // The table of contents holds one entry per part, which starts with PK\x01\x02 and
        // states the size of the unpacked part 24 bytes after it:
        //
        let mut bytes = std::fs::read(path).expect("the package must be readable");
        let entry = bytes.windows(4).position(|window| window == b"PK\x01\x02").expect("the package must have a table of contents");
        bytes[entry + 24..entry + 28].copy_from_slice(&stated_size.to_le_bytes());
        std::fs::write(path, bytes).expect("the package must be writable");
    }

    fn code_of(result: Result<(), ExtractionError>) -> Option<ExtractionErrorCode> {
        result.err().map(|error| error.code)
    }

    #[test]
    fn an_ordinary_document_passes() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("report.docx");
        write_package(&path, &[
            ("[Content_Types].xml", b"<Types/>", CompressionMethod::Deflated),
            ("word/document.xml", "<w:document>Hello</w:document>".repeat(1_000).as_bytes(), CompressionMethod::Deflated),
        ]);

        assert_eq!(code_of(check(&path, SMALL_LIMITS)), None);
    }

    /// A picture or a video hardly compresses, so a presentation with a large one passes.
    #[test]
    fn a_large_medium_which_hardly_compresses_passes() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("slides.pptx");
        // Bytes without any pattern, as the frames of a video are once they are encoded:
        let mut state = 0x2545_F491_4F6C_DD1D_u64;
        let video: Vec<u8> = (0..4 * 1024 * 1024).map(|_| {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
            (state >> 56) as u8
        }).collect();

        write_package(&path, &[
            ("ppt/presentation.xml", b"<p:presentation/>", CompressionMethod::Deflated),
            ("ppt/media/media1.mp4", &video, CompressionMethod::Deflated),
        ]);

        assert_eq!(code_of(check(&path, SMALL_LIMITS)), None);
    }

    #[test]
    fn a_package_of_too_many_parts_is_refused() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("report.docx");
        let names: Vec<String> = (0..11).map(|index| format!("word/part{index}.xml")).collect();
        let parts: Vec<(&str, &[u8], CompressionMethod)> = names.iter().map(|name| (name.as_str(), b"<x/>".as_slice(), CompressionMethod::Stored)).collect();
        write_package(&path, &parts);

        assert_eq!(code_of(check(&path, SMALL_LIMITS)), Some(ExtractionErrorCode::PackageTooLarge));
    }

    #[test]
    fn a_package_which_grows_too_much_when_unpacked_is_refused() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("report.docx");
        write_package(&path, &[("word/document.xml", &vec![0u8; 2 * 1024 * 1024], CompressionMethod::Deflated)]);

        assert_eq!(code_of(check(&path, SMALL_LIMITS)), Some(ExtractionErrorCode::PackageTooLarge));
    }

    /// What the table of contents states counts, since no part grows beyond it when unpacked.
    #[test]
    fn a_package_which_states_a_huge_part_is_refused_with_the_default_limits() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("report.docx");
        write_document_stating_size(&path, 4_000_000_000);

        assert_eq!(code_of(check(&path, PackageLimits::DEFAULT)), Some(ExtractionErrorCode::PackageTooLarge));
    }

    #[test]
    fn a_file_which_is_no_package_passes() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("budget.xls");
        std::fs::write(&path, b"\xD0\xCF\x11\xE0\xA1\xB1\x1A\xE1 no package").expect("the file must be writable");

        assert_eq!(code_of(check(&path, SMALL_LIMITS)), None);
        assert_eq!(code_of(check(&directory.path().join("missing.docx"), SMALL_LIMITS)), None);
    }
}