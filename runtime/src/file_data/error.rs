//! What the app is told when a file cannot be read, or not as it asked.

use std::fmt;
use file_format::FileFormat;
use serde::Serialize;

/// Classifies why an extraction failed, so the .NET app can tell the user what happened
/// instead of showing an empty document.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize)]
#[serde(rename_all = "SCREAMING_SNAKE_CASE")]
pub enum ExtractionErrorCode {
    /// The request itself was malformed, e.g. a missing query parameter.
    InvalidRequest,

    FileNotFound,
    FileNotReadable,

    /// Another process holds the file open and denies us reading it.
    FileLocked,

    FormatDetectionFailed,
    NotAValidPdf,
    NotAValidSpreadsheet,

    /// The package of a document or presentation is broken, e.g. a damaged ZIP or a missing part.
    /// The counterpart of `NotAValidPdf` and `NotAValidSpreadsheet` for the OOXML and ODF formats.
    NotAValidDocument,

    PdfiumUnavailable,
    PdfEncrypted,
    PageExtractionFailed,
    NoTextExtracted,

    /// The content does not match the file extension. This is a notice, not a failure: we read
    /// the file according to its content and only tell the user about the wrong extension.
    ExtensionMismatch,

    /// The app received as many characters as it asked for, and the file holds more content. This
    /// is a notice, not a failure: what the app received is complete up to its limit, and reading
    /// stopped there, see `CharacterBudget`.
    ContentShortened,

    /// The file was read as text, but its bytes are not text.
    NotTextContent,

    /// The file is a program, an installer, or an app package, no matter what its extension claims.
    ExecutableRejected,

    /// The package of an Office document has too many parts, or would take up too much memory when
    /// unpacked, see `office_package`.
    PackageTooLarge,

    /// The file is too large for a reader which holds it in memory whole, see `MAX_HTML_FILE_SIZE`.
    FileTooLarge,

    /// The app asked for a part of a file which its format cannot answer, e.g. for a range of lines
    /// of a format without lines.
    RangeNotSupported,

    /// The part the app asked for starts behind the end of the file. `Metadata::PartEnd` tells
    /// where the file ends.
    RangeOutOfBounds,

    /// The workbook has no sheet of the name the app asked for. `Metadata::Facts` names its sheets.
    SheetNotFound,

    Unsupported,

    /// Any failure which does not carry a code of its own yet.
    Internal,
}

/// An extraction failure with a machine-readable code. It implements `std::error::Error`,
/// so it travels through the existing boxed error channel and `?` keeps working for the
/// error types of the underlying crates.
#[derive(Debug, Clone)]
pub struct ExtractionError {
    pub code: ExtractionErrorCode,
    pub message: String,
    pub page_number: Option<usize>,

    /// The format we identified by looking at the content, e.g. when it contradicts the file
    /// extension. The app names it so the user learns what the file really is.
    pub detected_format: Option<String>,
}

impl ExtractionError {
    pub fn new(code: ExtractionErrorCode, message: impl Into<String>) -> Self {
        Self { code, message: message.into(), page_number: None, detected_format: None }
    }

    pub fn on_page(code: ExtractionErrorCode, message: impl Into<String>, page_number: usize) -> Self {
        Self { code, message: message.into(), page_number: Some(page_number), detected_format: None }
    }

    /// Creates an error which names the format we identified by looking at the content.
    pub fn with_detected_format(code: ExtractionErrorCode, message: impl Into<String>, detected_format: &FileFormat) -> Self {
        Self { code, message: message.into(), page_number: None, detected_format: Some(detected_format.name().to_string()) }
    }

    /// Recovers the structured error from a boxed error. Errors which do not carry a code
    /// yet are reported as `Internal`, so every failure reaches the .NET app through the
    /// same schema.
    pub(super) fn from_boxed(error: &(dyn std::error::Error + Send + Sync + 'static)) -> Self {
        match error.downcast_ref::<ExtractionError>() {
            Some(extraction_error) => extraction_error.clone(),
            None => Self::new(ExtractionErrorCode::Internal, error.to_string()),
        }
    }
}

impl fmt::Display for ExtractionError {
    fn fmt(&self, formatter: &mut fmt::Formatter) -> fmt::Result {
        match self.page_number {
            Some(page_number) => write!(formatter, "[{:?}] page {page_number}: {}", self.code, self.message),
            None => write!(formatter, "[{:?}] {}", self.code, self.message),
        }
    }
}

impl std::error::Error for ExtractionError {}

/// Detects whether a file system error means that another process holds the file open.
///
/// Windows answers with `ERROR_SHARING_VIOLATION` (32) or `ERROR_LOCK_VIOLATION` (33). This also
/// covers files on a network drive, because the SMB server enforces the lock and the client
/// surfaces the very same codes.
#[cfg(windows)]
fn is_locked_error(error: &std::io::Error) -> bool {
    matches!(error.raw_os_error(), Some(32) | Some(33))
}

/// Detects whether a file system error means that another process holds the file open.
///
/// Unix has no distinct error for this. A lock held through an SMB share surfaces as a permission
/// problem, which we cannot tell apart from an actual permission problem, so we never claim a file
/// is locked here.
#[cfg(not(windows))]
fn is_locked_error(_error: &std::io::Error) -> bool {
    false
}

/// Classifies a file system error, so a file which another program holds open is reported as such
/// instead of collapsing into a generic read failure.
pub(super) fn classify_io_error(error: &std::io::Error) -> ExtractionErrorCode {
    if is_locked_error(error) {
        return ExtractionErrorCode::FileLocked;
    }

    match error.kind() {
        std::io::ErrorKind::NotFound => ExtractionErrorCode::FileNotFound,
        std::io::ErrorKind::InvalidData => ExtractionErrorCode::FormatDetectionFailed,
        _ => ExtractionErrorCode::FileNotReadable,
    }
}

/// The error the app sees when the bytes of a file could not be read.
pub(super) fn unreadable_file_error(error: &std::io::Error) -> ExtractionError {
    ExtractionError::new(classify_io_error(error), format!("The file could not be read: {error}"))
}