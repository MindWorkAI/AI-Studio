//! Finding out how to read a file, from its extension and from its content, and opening its reader.

use std::path::Path;
use crate::office_package;
use crate::file_data::chunk::{Chunk, ChunkStream, ReadUnit, Result};
use crate::file_data::error::{classify_io_error, ExtractionError, ExtractionErrorCode};
use crate::file_data::range::{facts_chunk, ReadRange};
use crate::file_data::readers::document::stream_document;
use crate::file_data::readers::html::{convert_with_pandoc, HTML, MAX_HTML_FILE_SIZE, TO_MARKDOWN};
use crate::file_data::readers::image::chunk_image;
use crate::file_data::readers::onenote::stream_onenote_section;
use crate::file_data::readers::pdf::stream_pdf;
use crate::file_data::readers::presentation::stream_presentation;
use crate::file_data::readers::spreadsheet::stream_spreadsheet_as_csv;
use crate::file_data::readers::text::{stream_text_file, TextFormat};
use async_stream::stream;
use file_format::{FileFormat, Kind};
use futures::StreamExt;
use log::{debug, error, warn};
use pptx_to_md::PresentationFormat;

const DOCX: &str = "docx";
const ODT: &str = "odt";

/// How a file is read.
///
/// Deriving the route from the extension and from the content separately is what lets us notice
/// when the two disagree, instead of trusting a possibly wrong extension blindly.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(super) enum ExtractionRoute {
    Pdf,
    Docx,
    Odt,
    PandocHtml,
    PresentationPptx,
    PresentationOdp,

    /// A section of a OneNote notebook. Its content is never identified, since `file-format` does not
    /// know OneNote, so only the extension leads here.
    OneNote,

    Spreadsheet,
    Csv,
    Text,
    Image,

    /// The file is a program, an installer, or an app package, and is never read.
    Executable,

    /// A format we recognize but have no reader for, e.g. the legacy binary Office formats.
    Unsupported,
}

impl ExtractionRoute {
    /// Whether the reader of the route marks the units of its chunks, so that it can answer a part
    /// of a file, see `ReadRange`. A web page has no units, but a part of it can start behind a
    /// number of characters.
    fn reads_parts(self) -> bool {
        match self {
            ExtractionRoute::Pdf
            | ExtractionRoute::Docx
            | ExtractionRoute::Odt
            | ExtractionRoute::PandocHtml
            | ExtractionRoute::PresentationPptx
            | ExtractionRoute::PresentationOdp
            | ExtractionRoute::OneNote
            | ExtractionRoute::Spreadsheet
            | ExtractionRoute::Csv
            | ExtractionRoute::Text => true,

            ExtractionRoute::Image
            | ExtractionRoute::Executable
            | ExtractionRoute::Unsupported => false,
        }
    }
}

/// Derives the route from the file extension.
fn route_from_extension(ext: &str) -> Option<ExtractionRoute> {
    match ext {
        "pdf" => Some(ExtractionRoute::Pdf),
        DOCX => Some(ExtractionRoute::Docx),
        ODT => Some(ExtractionRoute::Odt),
        HTML | "htm" => Some(ExtractionRoute::PandocHtml),
        "csv" | "tsv" => Some(ExtractionRoute::Csv),
        "pptx" => Some(ExtractionRoute::PresentationPptx),
        "odp" => Some(ExtractionRoute::PresentationOdp),
        "one" => Some(ExtractionRoute::OneNote),
        "xlsx" | "ods" | "xls" | "xlsm" | "xlsb" | "xla" | "xlam" => Some(ExtractionRoute::Spreadsheet),
        "jpg" | "jpeg" | "png" | "gif" | "bmp" | "tiff" | "svg" | "webp" | "heic" => Some(ExtractionRoute::Image),

        //
        // Everything else claims nothing in particular. Text formats end up here on purpose:
        // their content cannot be identified beyond "this is text", so there is nothing to
        // contradict. Every extension which does have a reader must be listed above, otherwise
        // a correctly named file looks like a mismatch.
        //
        _ => None,
    }
}

/// Derives the route from the content we identified.
///
/// `None` means the content does not point at any particular reader. Such a file keeps whatever
/// its extension asks for, and the text reader decides whether the bytes are readable at all.
fn route_from_content(fmt: FileFormat) -> Option<ExtractionRoute> {
    match fmt {
        FileFormat::PortableDocumentFormat => Some(ExtractionRoute::Pdf),
        FileFormat::OfficeOpenXmlDocument => Some(ExtractionRoute::Docx),
        FileFormat::OpendocumentText => Some(ExtractionRoute::Odt),
        FileFormat::HypertextMarkupLanguage => Some(ExtractionRoute::PandocHtml),
        FileFormat::OfficeOpenXmlPresentation => Some(ExtractionRoute::PresentationPptx),
        FileFormat::OpendocumentPresentation => Some(ExtractionRoute::PresentationOdp),

        // Calamine reads the legacy binary spreadsheet format as well:
        FileFormat::OfficeOpenXmlSpreadsheet
        | FileFormat::OpendocumentSpreadsheet
        | FileFormat::MicrosoftExcelSpreadsheet => Some(ExtractionRoute::Spreadsheet),

        FileFormat::PlainText => Some(ExtractionRoute::Text),

        //
        // The legacy binary Word and PowerPoint formats have no reader here: pptx_to_md only
        // handles PPTX and ODP, and docx_to_md only reads the XML-based DOCX and ODT. Saying so
        // is better than handing the file to a reader which is bound to fail.
        //
        FileFormat::MicrosoftWordDocument | FileFormat::MicrosoftPowerpointPresentation => Some(ExtractionRoute::Unsupported),

        _ => match fmt.kind() {
            //
            // An installer or an app package, such as an MSI, a DEB, or an APK, installs a program
            // once it is opened, so it counts as one:
            //
            Kind::Executable | Kind::Package => Some(ExtractionRoute::Executable),
            Kind::Image => Some(ExtractionRoute::Image),
            Kind::Ebook | Kind::Archive | Kind::Compressed => Some(ExtractionRoute::Unsupported),
            _ => None,
        },
    }
}

/// How a file is read, and whether its extension claims another format.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
struct RouteChoice {
    route: ExtractionRoute,

    /// Whether the extension claims another format than the content, which the user then hears of.
    extension_is_wrong: bool,
}

/// Decides how a file is read, from its extension and from the format of its content.
fn choose_route(ext: &str, fmt: FileFormat) -> RouteChoice {
    let extension_route = route_from_extension(ext);
    let content_route = route_from_content(fmt);

    //
    // The content decides whenever it points at a specific reader and contradicts the extension.
    // `Text` is excluded on purpose: it is the least specific answer, and letting it win would
    // cost a `.csv` its CSV fence. When the content says nothing, the extension keeps its say and
    // the text reader decides whether the bytes are readable at all.
    //
    let content_is_specific = matches!(content_route, Some(route) if route != ExtractionRoute::Text);
    let content_contradicts_extension = content_is_specific && content_route != extension_route;

    let route = match (extension_route, content_route) {
        _ if content_contradicts_extension => content_route.unwrap(),
        (Some(from_extension), _) => from_extension,
        (None, Some(from_content)) => from_content,
        (None, None) => ExtractionRoute::Text,
    };

    //
    // A file without an extension claims nothing, so there is nothing to be wrong about. The .NET
    // app saves a document from the web under a name without an extension, for example, and its
    // content alone decides how it is read.
    //
    RouteChoice { route, extension_is_wrong: content_contradicts_extension && !ext.is_empty() }
}

/// Whether the content of a file is a program rather than something to read.
///
/// The extension is not asked: recognizing a program by its content is the whole point, because a
/// program which carries a harmless extension is exactly the case worth stopping. Answering this
/// here keeps one place in charge of what counts as a program — the reader which refuses to read
/// one, and the endpoint which refuses to hand one to the system.
pub(crate) fn is_executable_content(fmt: FileFormat) -> bool {
    matches!(route_from_content(fmt), Some(ExtractionRoute::Executable))
}

/// A file whose format the runtime identified, before it reads the file, see `identify_file`.
pub(super) struct IdentifiedFile {
    pub(super) format: FileFormat,

    /// The extension of the file, in lowercase, or empty.
    pub(super) extension: String,

    pub(super) route: ExtractionRoute,

    /// Whether the extension claims another format than the content, which the user then hears of.
    extension_is_wrong: bool,
}

/// Finds out how to read a file, from its extension and from its content, see `choose_route`.
/// Refuses a file which does not exist, which cannot be read, or which no reader takes. Opens the
/// file to look at its first bytes.
pub(super) fn identify_file(file_path: &str) -> std::result::Result<IdentifiedFile, ExtractionError> {
    if !Path::new(file_path).exists() {
        error!("File does not exist: '{file_path}'");
        return Err(ExtractionError::new(ExtractionErrorCode::FileNotFound, format!("The file does not exist: '{file_path}'.")));
    }

    let fmt = match FileFormat::from_file(file_path) {
        Ok(format) => format,
        Err(error) => {
            //
            // Detecting the format opens the file, so this is the first place a file which another
            // program holds open fails. Reporting that as a format problem would send the user
            // looking in the wrong direction, hence we classify the error instead.
            //
            let code = classify_io_error(&error);
            error!("Failed to read '{file_path}' while determining its file format ({code:?}): {error}");
            return Err(ExtractionError::new(code, format!("The file could not be read: {error}")));
        },
    };

    let ext = Path::new(file_path)
        .extension()
        .and_then(|extension| extension.to_str())
        .map(str::to_ascii_lowercase)
        .unwrap_or_default();

    let RouteChoice { route, extension_is_wrong } = choose_route(ext.as_str(), fmt);
    debug!("Reading '{file_path}' via {route:?} (extension: '{ext}', content: '{name}', extension is wrong: {extension_is_wrong}).", name = fmt.name());

    match route {
        ExtractionRoute::Executable => {
            error!("Refused to read '{file_path}': its content is an executable ({name}).", name = fmt.name());
            Err(ExtractionError::with_detected_format(
                ExtractionErrorCode::ExecutableRejected,
                format!("The file is an executable ({name}), which is never read.", name = fmt.name()),
                &fmt,
            ))
        },

        ExtractionRoute::Unsupported => Err(ExtractionError::with_detected_format(
            ExtractionErrorCode::Unsupported,
            format!("The format '{name}' is not supported.", name = fmt.name()),
            &fmt,
        )),

        _ => Ok(IdentifiedFile { format: fmt, extension: ext, route, extension_is_wrong }),
    }
}

pub(super) async fn stream_data(file_path: &str, extract_images: bool, stream_id: &str, range: &ReadRange) -> Result<ChunkStream> {
    let IdentifiedFile { format: fmt, extension: ext, route, extension_is_wrong } = identify_file(file_path)?;

    // The size is part of the diagnostics: a truncated or not-yet-available file on a network
    // share is what tells a broken extraction apart from a document without text.
    let file_size = tokio::fs::metadata(file_path).await.map(|metadata| metadata.len());
    let file_size_text = match &file_size {
        Ok(size) => format!("{size} bytes"),
        Err(error) => format!("unknown size ({error})"),
    };

    debug!("Extracting data from file: '{file_path}', {file_size_text}, format: '{fmt:?}', extension: '{ext}'");

    match route {
        ExtractionRoute::Image if !extract_images => {
            return Err(ExtractionError::new(ExtractionErrorCode::Unsupported, "Image extraction is disabled.").into());
        },

        //
        // Only a reader which marks the units of its chunks can answer a part. The others would send
        // the whole file, and the app would take it for the part it asked for.
        //
        _ if range.is_part() && !route.reads_parts() => {
            return Err(ExtractionError::with_detected_format(
                ExtractionErrorCode::RangeNotSupported,
                format!("The format '{name}' cannot be read in parts.", name = fmt.name()),
                &fmt,
            ).into());
        },

        _ if range.sheet.is_some() && route != ExtractionRoute::Spreadsheet => {
            return Err(ExtractionError::with_detected_format(
                ExtractionErrorCode::RangeNotSupported,
                format!("The format '{name}' has no sheets.", name = fmt.name()),
                &fmt,
            ).into());
        },

        ExtractionRoute::PandocHtml if range.has_units() => {
            return Err(ExtractionError::with_detected_format(
                ExtractionErrorCode::RangeNotSupported,
                format!("The format '{name}' has no pages or lines. A part of it can only start behind a number of characters.", name = fmt.name()),
                &fmt,
            ).into());
        },

        ExtractionRoute::PandocHtml if file_size.as_ref().is_ok_and(|size| *size > MAX_HTML_FILE_SIZE) => {
            warn!("Refused to read '{file_path}' ({file_size_text}): Pandoc would hold more than {MAX_HTML_FILE_SIZE} bytes of HTML in memory.");
            return Err(ExtractionError::new(
                ExtractionErrorCode::FileTooLarge,
                format!("The HTML file takes {file_size_text}, more than the {MAX_HTML_FILE_SIZE} bytes Pandoc may read at once."),
            ).into());
        },

        _ => {},
    }

    //
    // The readers of these formats unpack the parts of the package into memory, so its table of
    // contents is checked first:
    //
    if matches!(route, ExtractionRoute::Docx | ExtractionRoute::Odt | ExtractionRoute::PresentationPptx | ExtractionRoute::PresentationOdp | ExtractionRoute::Spreadsheet) {
        office_package::check_off_worker(file_path).await?;
    }

    let stream = match route {
        ExtractionRoute::Pdf => stream_pdf(file_path, range).await?,
        ExtractionRoute::Docx => stream_document(file_path, extract_images, stream_id, "docx", range).await?,
        ExtractionRoute::Odt => stream_document(file_path, extract_images, stream_id, "odt", range).await?,
        ExtractionRoute::PandocHtml => {
            let facts = facts_chunk("html", ReadUnit::Character, None);
            Box::pin(stream! { yield Ok(facts); }.chain(convert_with_pandoc(file_path, HTML, TO_MARKDOWN).await?))
        },

        ExtractionRoute::PresentationPptx => stream_presentation(file_path, extract_images, PresentationFormat::Pptx, stream_id, range).await?,
        ExtractionRoute::PresentationOdp => stream_presentation(file_path, extract_images, PresentationFormat::Odp, stream_id, range).await?,
        ExtractionRoute::OneNote => stream_onenote_section(file_path, extract_images, stream_id, range).await?,
        ExtractionRoute::Spreadsheet => stream_spreadsheet_as_csv(file_path, range).await?,
        ExtractionRoute::Csv => stream_text_file(file_path, TextFormat::Csv, range).await?,
        ExtractionRoute::Text => stream_text_file(file_path, TextFormat::Text, range).await?,
        ExtractionRoute::Image => chunk_image(file_path).await?,

        // Refused by `identify_file`, before any reader was chosen:
        ExtractionRoute::Executable | ExtractionRoute::Unsupported => unreachable!(),
    };

    //
    // The file was readable, but not as its extension claims. We prepend a notice so the user
    // learns what the file really is, while the content itself is read correctly.
    //
    if extension_is_wrong {
        warn!("The content of '{file_path}' is '{name}', which does not match its extension '{ext}'.", name = fmt.name());

        let notice = Chunk::from_error(&ExtractionError::with_detected_format(
            ExtractionErrorCode::ExtensionMismatch,
            format!("The content is '{name}', which does not match the file extension '{ext}'.", name = fmt.name()),
            &fmt,
        ));

        let notice_stream = stream! { yield Ok(notice); };
        return Ok(Box::pin(notice_stream.chain(stream)));
    }

    Ok(Box::pin(stream))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::file_data::test_support::{error_codes_of, extracted_events, summary_of, write_open_document_presentation, write_people_workbook, write_presentation, write_presentation_of_shapes, write_word_document, write_word_file};

    /// The content decides how a file is read; the user hears of a wrong extension only when the file
    /// has one at all.
    #[test]
    fn a_file_without_an_extension_is_read_by_its_content_without_a_notice() {
        assert_eq!(choose_route("", FileFormat::PortableDocumentFormat), RouteChoice { route: ExtractionRoute::Pdf, extension_is_wrong: false });
        assert_eq!(choose_route("", FileFormat::OfficeOpenXmlDocument), RouteChoice { route: ExtractionRoute::Docx, extension_is_wrong: false });
        assert_eq!(choose_route("", FileFormat::OfficeOpenXmlSpreadsheet), RouteChoice { route: ExtractionRoute::Spreadsheet, extension_is_wrong: false });
    }

    #[test]
    fn a_file_whose_extension_claims_another_format_is_read_by_its_content_with_a_notice() {
        assert_eq!(choose_route("docx", FileFormat::PortableDocumentFormat), RouteChoice { route: ExtractionRoute::Pdf, extension_is_wrong: true });
    }

    #[test]
    fn a_file_whose_extension_matches_its_content_comes_without_a_notice() {
        assert_eq!(choose_route("pdf", FileFormat::PortableDocumentFormat), RouteChoice { route: ExtractionRoute::Pdf, extension_is_wrong: false });
        assert_eq!(choose_route("csv", FileFormat::PlainText), RouteChoice { route: ExtractionRoute::Csv, extension_is_wrong: false });
    }

    /// The smallest file which `file-format` takes for an MS-DOS program: its signature and a header
    /// long enough to hold the address of a newer header, here none.
    fn ms_dos_program() -> Vec<u8> {
        let mut bytes = b"MZ".to_vec();
        bytes.resize(64, 0);
        bytes
    }

    /// A program is refused by its content, also without an extension, as a document from the web
    /// arrives.
    #[tokio::test]
    async fn a_program_without_an_extension_is_refused() {
        assert_eq!(error_codes_of("guideline", &ms_dos_program()).await, vec!["EXECUTABLE_REJECTED"]);
        assert_eq!(error_codes_of("guideline", b"\x7FELF\x02\x01\x01\x00").await, vec!["EXECUTABLE_REJECTED"]);
    }

    #[test]
    fn installers_and_app_packages_count_as_programs() {
        for format in [FileFormat::MicrosoftSoftwareInstaller, FileFormat::DebianPackage, FileFormat::RedHatPackageManager, FileFormat::AndroidPackage, FileFormat::Appimage, FileFormat::WindowsAppPackage, FileFormat::JavaArchive] {
            assert!(is_executable_content(format), "{format:?} installs or starts a program once it is opened");
        }

        assert!(!is_executable_content(FileFormat::OfficeOpenXmlDocument), "a document is no program");
    }

    #[tokio::test]
    async fn an_installer_is_refused_whatever_its_name() {
        assert_eq!(error_codes_of("guideline", b"!<arch>\ndebian-binary   ").await, vec!["EXECUTABLE_REJECTED"]);
        assert_eq!(error_codes_of("guideline.pdf", b"\xED\xAB\xEE\xDB\x03\x00\x00\x00").await, vec!["EXECUTABLE_REJECTED"]);
    }

    /// A package whose table of contents states a part too large is refused before a reader unpacks it.
    #[tokio::test]
    async fn a_document_whose_package_states_a_huge_part_is_refused() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("report.docx");
        crate::office_package::tests::write_document_stating_size(&path, 4_000_000_000);

        let codes: Vec<String> = extracted_events(&path, false).await.iter()
            .filter_map(|event| event["metadata"].get("Error").map(|error| error["code"].as_str().expect("an error must carry its code").to_string()))
            .collect();

        assert_eq!(codes, vec!["PACKAGE_TOO_LARGE"]);
    }

    #[tokio::test]
    async fn a_program_with_the_extension_of_a_document_is_refused() {
        assert_eq!(error_codes_of("guideline.docx", &ms_dos_program()).await, vec!["EXECUTABLE_REJECTED"]);
    }

    #[test]
    fn a_onenote_section_is_read_by_its_extension() {
        assert_eq!(route_from_extension("one"), Some(ExtractionRoute::OneNote));
    }

    /// Writes an Office file with the given function, cuts its end off, as a stopped download does, and
    /// returns the codes of the errors which reading it reports.
    async fn error_codes_of_cut_file(file_name: &str, write: impl FnOnce(&Path)) -> Vec<String> {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join(file_name);
        write(&path);

        let bytes = std::fs::read(&path).expect("the file must be readable");
        error_codes_of(file_name, &bytes[..bytes.len() / 2]).await
    }

    /// A broken file is a property of the file, so it gets a code of its own instead of the general one
    /// for failures nobody expected.
    #[tokio::test]
    async fn an_office_file_whose_end_is_missing_is_reported_as_invalid() {
        assert_eq!(error_codes_of_cut_file("report.docx", |path| write_word_file(path, "Bericht", &["Ärger ß €"])).await, vec!["NOT_A_VALID_DOCUMENT"]);
        assert_eq!(error_codes_of_cut_file("deck.pptx", |path| write_presentation(path, "Bericht", &["é ø ş ł"])).await, vec!["NOT_A_VALID_DOCUMENT"]);
        assert_eq!(error_codes_of_cut_file("deck.odp", |path| write_open_document_presentation(path, &["ж 日本 한"])).await, vec!["NOT_A_VALID_DOCUMENT"]);
        assert_eq!(error_codes_of_cut_file("people.xlsx", write_people_workbook).await, vec!["NOT_A_VALID_SPREADSHEET"]);
    }

    #[tokio::test]
    async fn a_document_or_a_presentation_with_broken_xml_is_reported_as_invalid() {
        const BROKEN_XML: &str = "<broken><xml></broken>";

        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let document = directory.path().join("report.docx");
        write_word_document(&document, "Bericht", BROKEN_XML);
        assert_eq!(summary_of(&extracted_events(&document, false).await), vec!["Error NOT_A_VALID_DOCUMENT"]);

        let presentation = directory.path().join("deck.pptx");
        write_presentation_of_shapes(&presentation, "Bericht", &[BROKEN_XML.to_string()]);
        assert_eq!(summary_of(&extracted_events(&presentation, false).await), vec!["Error NOT_A_VALID_DOCUMENT"]);
    }

    /// Root reads every file whatever its permissions say, so the test proves nothing for root.
    #[cfg(unix)]
    #[tokio::test]
    async fn a_file_the_user_may_not_read_is_reported_as_not_readable() {
        use std::os::unix::fs::PermissionsExt;

        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("notes.txt");
        std::fs::write(&path, "Ärger ß €").expect("the file must be writable");
        std::fs::set_permissions(&path, std::fs::Permissions::from_mode(0o000)).expect("the permissions must be settable");
        if std::fs::File::open(&path).is_ok() {
            return;
        }

        assert_eq!(summary_of(&extracted_events(&path, false).await), vec!["Error FILE_NOT_READABLE"]);
    }
}